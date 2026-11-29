namespace GarMonkz.Shop
{
    using GarMonkz.Mining;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// OMNI-TECH WRIST STATION - the endgame holographic wrist watch (saved in PlayerPrefs via <see cref="OmniWatchSave"/>).
    /// Lives on the local Gorilla rig. Once worn, a glowing watch sits on the left wrist; tapping its face with the right
    /// index fingertip unfolds a translucent dark-cyan holographic Tech Panel above the wrist (scanline sweep, glowing
    /// borders, tech chimes) with 4 icons:
    ///  SHOP - the full Tech Shop catalog with hold-to-buy; purchases materialize in a holographic drop portal beside you,
    ///  DISPENSER - the drop portal itself (+ recall anything waiting in the Hub's catch trays into it),
    ///  SELL BIN - a holographic deposit orb: ores/crystals brought to it (or your backpack) sell on the spot,
    ///  GEODE CRUSHER - a holographic slot that refines raw ore/crystals into x2.5 value ingots/gems.
    /// Each icon enlarges its sub-panel (Back returns to the icons, Close folds the hologram back into the watch).
    /// </summary>
    public class OmniWatchStation : MonoBehaviour
    {
        public enum Mode { Closed = -1, Home = 0, Shop = 1, Dispenser = 2, Sell = 3, Crusher = 4 }

        public static OmniWatchStation Local { get; private set; }

        [Header("Wrist watch")]
        [SerializeField] private Transform watch;
        [SerializeField] private PokeZone faceZone;
        [SerializeField] private Renderer[] watchGlow;
        [Tooltip("Watch position in the left controller's frame (back of the wrist, behind the hand).")]
        [SerializeField] private Vector3 wristOffset = new Vector3(0f, 0.025f, -0.085f);

        [Header("Hologram")]
        [SerializeField] private Transform hologram;
        [SerializeField] private float hologramHeight = 0.2f;
        [SerializeField] private float hologramTowardHead = 0.06f;
        [SerializeField] private float openSeconds = 0.55f;
        [Tooltip("Home, Shop, Dispenser, Sell, Crusher.")]
        [SerializeField] private GameObject[] modeRoots = new GameObject[5];
        [SerializeField] private CanvasGroup[] modeGroups = new CanvasGroup[5];
        [SerializeField] private GameObject topBar;
        [Tooltip("Shop, Dispenser, Sell, Crusher icon tiles.")]
        [SerializeField] private PokeZone[] iconZones = new PokeZone[4];
        [SerializeField] private RectTransform[] iconTiles = new RectTransform[4];
        [SerializeField] private PokeZone backZone;
        [SerializeField] private PokeZone closeZone;
        [SerializeField] private PokeZone recallZone;
        [SerializeField] private RectTransform scanline;
        [SerializeField] private float scanlineHalfHeight = 200f;
        [SerializeField] private UnityEngine.UI.Graphic[] borderGlows;
        [SerializeField] private TMP_Text homeStatus, dispenserStatus, sellStatus, crusherStatus;

        [Header("Stations")]
        [SerializeField] private ShopDispenser portal;
        [SerializeField] private Transform portalVisual;
        [SerializeField] private HoloSellOrb sellOrb;
        [SerializeField] private HoloCrusherSlot crusherSlot;
        [SerializeField] private AudioSource sfx;

        private Vector3[] groupBaseScale;   // each sub-panel's own scale (the shop clone's canvas is tiny)
        private Mode mode = Mode.Closed;
        private float open;              // 0 folded into the watch .. 1 fully unfolded
        private float modeT = 1f;        // sub-panel enlarge animation
        private float scan = 1f;         // scanline sweep 0..1
        private float glowFlash;
        private float portalScale, portalUntil;
        private bool faceWas, backWas, closeWas, recallWas;
        private readonly bool[] iconWas = new bool[4];
        private float nextStatus;
        private GorillaLocomotion.Player player;
        private Transform head;
        private MaterialPropertyBlock block;
        private static AudioClip openClip, closeClip, tapClip, modeClip;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        public Mode CurrentMode => mode;
        public bool IsOpen => mode != Mode.Closed;
        public float OpenAmount => open;
        public bool IsWorn => OmniWatchSave.Worn;
        public int Recalled { get; private set; }
        public ShopDispenser Portal => portal;
        public HoloSellOrb SellOrb => sellOrb;
        public HoloCrusherSlot CrusherSlot => crusherSlot;
        public Transform Hologram => hologram;

        public Vector3 WristPosition
        {
            get
            {
                if (player == null) player = GorillaLocomotion.Player.Instance;
                if (player == null) return transform.position;
                var ctrl = player.leftHandTransform;
                return player.leftHandFollower.position + (ctrl != null ? ctrl.rotation * wristOffset : Vector3.zero);
            }
        }

        private void Awake()
        {
            Local = this;
            block = new MaterialPropertyBlock();
            BuildClips();
            groupBaseScale = new Vector3[modeGroups.Length];
            for (int i = 0; i < modeGroups.Length; i++) groupBaseScale[i] = modeGroups[i] != null ? modeGroups[i].transform.localScale : Vector3.one;
            if (hologram != null) hologram.gameObject.SetActive(false);
            for (int i = 0; i < modeRoots.Length; i++) if (modeRoots[i] != null) modeRoots[i].SetActive(false);
            if (portalVisual != null) portalVisual.gameObject.SetActive(false);
        }

        private void OnDestroy() { if (Local == this) Local = null; }

        /// <summary>The watch item was brought to the left wrist.</summary>
        public void PutOn()
        {
            OmniWatchSave.SetWorn(true);
            Play(openClip, 0.7f);
            MiningFeedback.Play(MiningSound.Upgrade, WristPosition, 0.8f);
            MiningFeedback.HapticBoth(0.5f, 0.2f);
            FloatingPopup.Show("OMNI-TECH STATION ONLINE\n<size=70%>Tap the watch face with your right finger</size>", WristPosition + Vector3.up * 0.25f, new Color(0.4f, 0.95f, 1f), 0.05f, 2.5f);
        }

        // ---------------- open / close / modes ----------------
        public void Open()
        {
            if (!IsWorn || mode != Mode.Closed) return;
            Play(openClip, 0.8f);
            MiningFeedback.Play(MiningSound.Scan, WristPosition, 0.35f, 1.4f);
            scan = 0f; glowFlash = 1f;
            ShowOnly(Mode.Home);
            mode = Mode.Home;
            modeT = 1f;
        }

        public void Close()
        {
            if (mode == Mode.Closed) return;
            Play(closeClip, 0.7f);
            mode = Mode.Closed;
        }

        public void SetMode(Mode m)
        {
            if (mode == Mode.Closed || m == Mode.Closed || m == mode) return;
            Play(m == Mode.Home ? tapClip : modeClip, 0.7f);
            ShowOnly(m);
            mode = m;
            modeT = 0f; scan = 0f; glowFlash = 0.6f;
        }

        private void ShowOnly(Mode m)
        {
            for (int i = 0; i < modeRoots.Length; i++) if (modeRoots[i] != null) modeRoots[i].SetActive(i == (int)m);
            if (topBar != null) topBar.SetActive(m != Mode.Home);
        }

        /// <summary>Pulls items waiting in the Hub's catch trays (shop chute, locker chute) into the drop portal.</summary>
        public int RecallTrayItems()
        {
            if (portal == null || portal.SpawnPoint == null) return 0;
            int n = 0;
            var dispensers = FindObjectsByType<ShopDispenser>(FindObjectsSortMode.None);
            foreach (var item in FindObjectsByType<DispensedItem>(FindObjectsSortMode.None))
            {
                var g = item.GetComponent<HandGrabbable>();
                if (g != null && g.IsHeld) continue;
                bool inTray = false;
                foreach (var d in dispensers)
                    if (d != portal && d.TrayPoint != null && (d.TrayPoint.position - item.transform.position).sqrMagnitude < 0.8f * 0.8f) inTray = true;
                if (!inTray) continue;
                var p = portal.SpawnPoint.position + portal.SpawnPoint.right * ((n % 3) - 1) * 0.16f + Vector3.up * (n / 3) * 0.14f;
                item.transform.position = p;
                var rb = item.GetComponent<Rigidbody>();
                if (rb != null) { rb.position = p; if (!rb.isKinematic) rb.linearVelocity = Vector3.zero; }
                PortalHover.Add(item.gameObject, 30f);
                n++;
                if (n >= 9) break;
            }
            Recalled += n;
            portalUntil = Time.time + 8f;
            Play(n > 0 ? modeClip : tapClip, 0.7f);
            if (n > 0) MiningFeedback.Play(MiningSound.Whoosh, portal.SpawnPoint.position, 0.6f);
            return n;
        }

        // ---------------- per frame ----------------
        private void LateUpdate()
        {
            if (player == null) { player = GorillaLocomotion.Player.Instance; if (player == null) return; head = player.headCollider.transform; }
            bool worn = IsWorn;
            if (watch != null && watch.gameObject.activeSelf != worn) watch.gameObject.SetActive(worn);
            if (!worn) { if (hologram != null && hologram.gameObject.activeSelf) hologram.gameObject.SetActive(false); mode = Mode.Closed; open = 0f; return; }

            // watch on the back of the left wrist
            var ctrl = player.leftHandTransform;
            var wristRot = ctrl != null ? ctrl.rotation : Quaternion.identity;
            var wrist = WristPosition;
            watch.SetPositionAndRotation(wrist, wristRot);
            GlowWatch();

            // right index fingertip taps
            if (Tapped(faceZone, ref faceWas)) { if (IsOpen) Close(); else Open(); }
            if (IsOpen && open > 0.9f)
            {
                if (mode == Mode.Home)
                    for (int i = 0; i < iconZones.Length; i++)
                        if (Tapped(iconZones[i], ref iconWas[i])) SetMode((Mode)(i + 1));
                if (Tapped(closeZone, ref closeWas)) Close();
                if (mode != Mode.Home && Tapped(backZone, ref backWas)) SetMode(Mode.Home);
                if (mode == Mode.Dispenser && Tapped(recallZone, ref recallWas)) RecallTrayItems();
            }

            AnimateHologram(wrist);
            UpdatePortal();
            UpdateStations();
            if (Time.time >= nextStatus) { nextStatus = Time.time + 0.25f; UpdateStatus(); }
        }

        private bool Tapped(PokeZone zone, ref bool was)
        {
            bool now = false;
            if (zone != null && zone.isActiveAndEnabled)
            {
                var tip = zone.Active;
                now = tip != null && tip.Hand != null && tip.Hand.IsRightHand;
            }
            bool tapped = now && !was;
            was = now;
            if (tapped && zone != null && zone.Active != null) zone.Active.Pulse(0.25f, 0.04f);
            return tapped;
        }

        private void AnimateHologram(Vector3 wrist)
        {
            open = Mathf.MoveTowards(open, IsOpen ? 1f : 0f, Time.deltaTime / openSeconds);
            bool visible = open > 0.001f;
            if (hologram.gameObject.activeSelf != visible) hologram.gameObject.SetActive(visible);
            if (!visible) { for (int i = 0; i < modeRoots.Length; i++) if (modeRoots[i] != null && modeRoots[i].activeSelf) modeRoots[i].SetActive(false); return; }

            // float above the wrist, facing the player's eyes
            var toHead = head.position - wrist; toHead.y = 0f;
            var pos = wrist + Vector3.up * hologramHeight + (toHead.sqrMagnitude > 0.0001f ? toHead.normalized * hologramTowardHead : Vector3.zero);
            var look = pos - head.position;
            hologram.SetPositionAndRotation(pos, Quaternion.LookRotation(look.sqrMagnitude > 0.0001f ? look : Vector3.forward, Vector3.up));

            // unfold: stretch out sideways first, then drop open vertically (springy)
            const float split = 0.42f;
            float sx = Mathf.SmoothStep(0.02f, 1f, Mathf.Clamp01(open / split));
            float ty = Mathf.Clamp01((open - split) / (1f - split));
            float sy = open < split ? 0.03f : Mathf.LerpUnclamped(0.03f, 1f, EaseOutBack(ty));
            hologram.localScale = new Vector3(sx, sy, 1f);

            // sub-panel enlarge + fade
            modeT = Mathf.MoveTowards(modeT, 1f, Time.deltaTime / 0.28f);
            int idx = (int)mode;
            if (idx >= 0 && idx < modeGroups.Length && modeGroups[idx] != null)
            {
                modeGroups[idx].alpha = Mathf.SmoothStep(0f, 1f, modeT);
                modeGroups[idx].transform.localScale = groupBaseScale[idx] * Mathf.LerpUnclamped(0.82f, 1f, EaseOutBack(modeT));
            }

            // scanline sweep + glowing borders
            scan = Mathf.MoveTowards(scan, 1f, Time.deltaTime / 0.45f);
            if (scanline != null)
            {
                scanline.gameObject.SetActive(scan < 1f && open > split);
                scanline.anchoredPosition = new Vector2(0f, Mathf.Lerp(scanlineHalfHeight, -scanlineHalfHeight, scan));
            }
            glowFlash = Mathf.MoveTowards(glowFlash, 0f, Time.deltaTime * 1.5f);
            if (borderGlows != null)
                foreach (var g in borderGlows)
                {
                    if (g == null) continue;
                    var c = g.color; c.a = Mathf.Clamp01(0.55f + 0.2f * Mathf.Sin(Time.time * 2.5f) + 0.45f * glowFlash); g.color = c;
                }
            for (int i = 0; i < iconTiles.Length; i++)
                if (iconTiles[i] != null)
                {
                    bool hover = iconZones[i] != null && iconZones[i].IsPoked;
                    iconTiles[i].localScale = Vector3.Lerp(iconTiles[i].localScale, Vector3.one * (hover ? 1.08f : 1f), Time.deltaTime * 12f);
                }
        }

        private static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
        }

        private void GlowWatch()
        {
            if (watchGlow == null) return;
            float k = IsOpen ? 2.2f : 1.1f + 0.35f * Mathf.Sin(Time.time * 2f);
            foreach (var r in watchGlow)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block); block.SetColor(EmissionId, new Color(0.25f, 0.95f, 1f) * k); r.SetPropertyBlock(block);
            }
        }

        private void UpdatePortal()
        {
            if (portal == null || portalVisual == null) return;
            if (portal.Queued > 0) portalUntil = Time.time + 6f;
            bool want = (IsOpen && (mode == Mode.Shop || mode == Mode.Dispenser)) || Time.time < portalUntil;
            portalScale = Mathf.MoveTowards(portalScale, want ? 1f : 0f, Time.deltaTime * 3f);
            bool vis = portalScale > 0.001f;
            if (portalVisual.gameObject.activeSelf != vis) portalVisual.gameObject.SetActive(vis);
            if (!vis) return;
            // beside the player at chest height (pulled in if a wall is in the way)
            var fwd = head.forward; fwd.y = 0f; fwd = fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
            var right = Vector3.Cross(Vector3.up, fwd);
            var target = head.position + fwd * 0.5f + right * 0.3f - Vector3.up * 0.3f;
            var dir = target - head.position;
            if (Physics.Raycast(head.position, dir.normalized, out var hit, dir.magnitude + 0.15f, 1, QueryTriggerInteraction.Ignore))
                target = hit.point - dir.normalized * 0.18f;
            if (portal.Queued == 0) portalVisual.SetPositionAndRotation(Vector3.Lerp(portalVisual.position, target, Time.deltaTime * 6f), Quaternion.LookRotation(-fwd));
            portalVisual.localScale = Vector3.one * EaseOutBack(portalScale);
            portalVisual.Rotate(0f, 0f, 0f);
        }

        private void UpdateStations()
        {
            bool full = IsOpen && open > 0.95f;
            if (sellOrb != null && sellOrb.gameObject.activeSelf != (full && mode == Mode.Sell)) sellOrb.gameObject.SetActive(full && mode == Mode.Sell);
            if (crusherSlot != null && crusherSlot.gameObject.activeSelf != (full && mode == Mode.Crusher)) crusherSlot.gameObject.SetActive(full && mode == Mode.Crusher);
        }

        private void UpdateStatus()
        {
            var e = PlayerEconomyManager.Instance;
            if (homeStatus != null && e != null) homeStatus.text = "<color=#7CFC00>$" + e.Money.ToString("N0") + "</color>  <size=80%>" + (e.HasBackpack ? "Bag " + e.BagCount + "/" + e.BagCapacity : "No bag") + "</size>";
            if (dispenserStatus != null && portal != null)
            {
                int waiting = 0;
                foreach (var h in FindObjectsByType<PortalHover>(FindObjectsSortMode.None)) waiting++;
                dispenserStatus.text = (portal.Queued > 0 ? "<color=#FFE07A>Materializing " + portal.Queued + " item(s)...</color>" : "<color=#7CFC00>Drop portal ready beside you</color>")
                    + "\n<size=80%>" + waiting + " item(s) floating in portals · " + Recalled + " recalled</size>";
            }
            if (sellStatus != null && e != null)
            {
                int bagValue = 0;
                foreach (ChunkType t in System.Enum.GetValues(typeof(ChunkType))) bagValue += e.StoredCount(t) * e.PriceOf(t);
                sellStatus.text = "Backpack: " + (e.HasBackpack ? e.BagCount + "/" + e.BagCapacity + " · worth <color=#FFE07A>$" + bagValue.ToString("N0") + "</color>" : "none")
                    + "\n<size=80%>Sold here: <color=#7CFC00>$" + (sellOrb != null ? sellOrb.TotalSold : 0).ToString("N0") + "</color> (" + (sellOrb != null ? sellOrb.ItemsSold : 0) + " items)</size>";
            }
            if (crusherStatus != null && crusherSlot != null)
                crusherStatus.text = (crusherSlot.IsBusy ? "<color=#FFB347>CRUSHING...</color> " + crusherSlot.Queued + " queued" : "<color=#7CFC00>READY</color>")
                    + "\n<size=80%>Refined here: " + crusherSlot.TotalRefined + (crusherSlot.LastRefined.Length > 0 ? " · last: " + crusherSlot.LastRefined : "") + "</size>";
        }

        // ---------------- sound ----------------
        private void Play(AudioClip clip, float volume)
        {
            if (clip == null) return;
            if (sfx != null) { sfx.transform.position = WristPosition; sfx.PlayOneShot(clip, volume); }
            else AudioSource.PlayClipAtPoint(clip, WristPosition, volume);
        }

        private static void BuildClips()
        {
            if (openClip != null) return;
            openClip = Tones("Holo Open", new[] { 880f, 1174.7f, 1568f, 2093f }, 0.075f, true);
            closeClip = Tones("Holo Close", new[] { 1568f, 1174.7f, 880f }, 0.07f, false);
            tapClip = Tones("Holo Tap", new[] { 1318.5f }, 0.06f, false);
            modeClip = Tones("Holo Mode", new[] { 987.8f, 1480f }, 0.065f, true);
        }

        /// <summary>Futuristic chime: short sine blips with a shimmering overtone and a soft digital zip.</summary>
        private static AudioClip Tones(string name, float[] freqs, float noteSeconds, bool sparkle)
        {
            const int rate = 22050;
            int per = (int)(rate * noteSeconds), tail = (int)(rate * 0.18f), n = per * freqs.Length + tail;
            var data = new float[n];
            for (int k = 0; k < freqs.Length; k++)
                for (int i = 0; i < per + tail && k * per + i < n; i++)
                {
                    float t = i / (float)rate;
                    float env = Mathf.Min(1f, i / (rate * 0.004f)) * Mathf.Exp(-t * 14f);
                    float s = Mathf.Sin(2f * Mathf.PI * freqs[k] * t) * 0.55f + Mathf.Sin(2f * Mathf.PI * freqs[k] * 2.01f * t) * 0.18f;
                    if (sparkle) s += Mathf.Sin(2f * Mathf.PI * (freqs[k] * 3f + 40f * Mathf.Sin(t * 60f)) * t) * 0.07f;
                    data[k * per + i] += s * env * 0.5f;
                }
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
