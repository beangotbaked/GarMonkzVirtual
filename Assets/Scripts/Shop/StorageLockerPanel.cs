namespace GarMonkz.Shop
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// The Storage Locker's dark-glass VR panel (same look and finger-poke interaction as the Tech Shop panel).
    /// Left: a scrollable list of ONLY what has been deposited (one row per stack, "x3") - tap a row to select it,
    /// drag the list or use the Up/Down pads to scroll. Right: details and a HOLD TO WITHDRAW pad whose translucent
    /// fill bar fills over ~1 s; when full, one of that item drops out of the locker chute.
    /// </summary>
    public class StorageLockerPanel : MonoBehaviour
    {
        private class Row
        {
            public StoredKind kind; public int level;
            public RectTransform rect; public UnityEngine.UI.Image highlight, accent, badge; public TMP_Text badgeLabel, name, stats, price;
        }

        [SerializeField] private StorageLocker locker;

        [Header("List")]
        [SerializeField] private UnityEngine.UI.ScrollRect scrollRect;
        [SerializeField] private RectTransform listViewport;
        [SerializeField] private RectTransform listContent;
        [SerializeField] private RectTransform rowTemplate;
        [SerializeField] private PokeZone listZone;
        [SerializeField] private PokeZone scrollUpPad;
        [SerializeField] private PokeZone scrollDownPad;
        [SerializeField] private UnityEngine.UI.Image scrollUpGlow;
        [SerializeField] private UnityEngine.UI.Image scrollDownGlow;

        [Header("Details")]
        [SerializeField] private UnityEngine.UI.Image detailBadge;
        [SerializeField] private TMP_Text detailBadgeLabel;
        [SerializeField] private TMP_Text detailName;
        [SerializeField] private TMP_Text detailStats;
        [SerializeField] private TMP_Text detailPrice;
        [SerializeField] private TMP_Text detailStatus;
        [SerializeField] private TMP_Text moneyText;

        [Header("Hold to withdraw")]
        [SerializeField] private PokeZone holdPad;
        [SerializeField] private UnityEngine.UI.Image holdBackground;
        [SerializeField] private RectTransform holdFill;
        [SerializeField] private TMP_Text holdLabel;
        [SerializeField] private AudioSource holdAudio;
        [SerializeField] private float holdSeconds = 1.0f;
        [SerializeField] private float drainSeconds = 0.4f;

        [Header("Scrolling")]
        [SerializeField] private float padScrollSpeed = 320f;
        [SerializeField] private float dragThreshold = 15f;

        private static readonly Color Cyan = new Color(0.25f, 0.9f, 1f);
        private static readonly Color Empty = new Color(0.2f, 0.22f, 0.26f);

        private readonly List<Row> rows = new List<Row>();
        private StoredKind selKind; private int selLevel; private bool hasSelection;
        private float holdProgress;
        private bool needRelease;
        private float nextHaptic;
        private float lastDeny = float.NegativeInfinity;
        private float statusFlashUntil;
        private string statusFlash;

        private PokeTip listTip;
        private Vector3 lastTouchWorld;
        private Vector3 touchStartLocal;
        private float touchStartScroll;
        private bool dragging;

        public int RowCount => rows.Count;
        public float HoldProgress => holdProgress;
        public int Withdrawals { get; private set; }
        public float ScrollOffset => listContent != null ? listContent.anchoredPosition.y : 0f;
        public float MaxScroll => Mathf.Max(0f, listContent.rect.height - listViewport.rect.height);

        private void Start()
        {
            if (locker == null) locker = StorageLocker.Instance;
            rowTemplate.gameObject.SetActive(false);
            if (locker != null) locker.Changed += Rebuild;
            Rebuild();
        }

        private void OnDestroy()
        {
            if (locker != null) locker.Changed -= Rebuild;
        }

        // ---------------- list ----------------
        private void Rebuild()
        {
            for (int i = listContent.childCount - 1; i >= 0; i--)
            {
                var c = listContent.GetChild(i);
                if (c != rowTemplate) Destroy(c.gameObject);
            }
            rows.Clear();
            if (locker != null)
                foreach (var e in locker.Entries) AddRow(e);
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(listContent);

            // keep the selection on the same stack; otherwise select the first one
            if (!hasSelection || rows.FindIndex(r => r.kind == selKind && r.level == selLevel) < 0)
            {
                hasSelection = rows.Count > 0;
                if (hasSelection) { selKind = rows[0].kind; selLevel = rows[0].level; }
                holdProgress = 0f;
            }
            SetScroll(ScrollOffset);
            RefreshAll();
        }

        private void AddRow(StoredEntry e)
        {
            var rect = (RectTransform)Instantiate(rowTemplate, listContent);
            rect.gameObject.SetActive(true);
            rect.name = "Row - " + StorageLocker.DisplayName(e);
            var row = new Row
            {
                kind = e.kind, level = e.level, rect = rect,
                highlight = rect.Find("Highlight").GetComponent<UnityEngine.UI.Image>(),
                accent = rect.Find("Accent").GetComponent<UnityEngine.UI.Image>(),
                badge = rect.Find("Badge").GetComponent<UnityEngine.UI.Image>(),
                badgeLabel = rect.Find("Badge/Badge Label").GetComponent<TMP_Text>(),
                name = rect.Find("Name").GetComponent<TMP_Text>(),
                stats = rect.Find("Stats").GetComponent<TMP_Text>(),
                price = rect.Find("Price").GetComponent<TMP_Text>(),
            };
            foreach (var (t, min, max) in new[] { (row.name, 13f, 19f), (row.stats, 10f, 14f) })
            {
                t.enableAutoSizing = true; t.fontSizeMin = min; t.fontSizeMax = max;
                t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Truncate;
            }
            rows.Add(row);
        }

        private StoredEntry Selected()
        {
            if (!hasSelection || locker == null) return null;
            foreach (var e in locker.Entries) if (e.kind == selKind && e.level == selLevel) return e;
            return null;
        }

        // ---------------- per frame ----------------
        private void Update()
        {
            HandleList();
            HandlePads();
            HandleHold();
            if (statusFlashUntil > 0f && Time.time > statusFlashUntil) { statusFlashUntil = 0f; RefreshDetails(); }
        }

        private void HandleList()
        {
            var tip = listZone != null ? listZone.Active : null;
            if (tip != null && listTip == null)
            {
                listTip = tip; dragging = false;
                lastTouchWorld = tip.Position;
                touchStartLocal = listViewport.InverseTransformPoint(tip.Position);
                touchStartScroll = listContent.anchoredPosition.y;
            }
            else if (tip != null && tip == listTip)
            {
                if (!listZone.ContainsPoint(tip.Position)) return;
                lastTouchWorld = tip.Position;
                float dy = listViewport.InverseTransformPoint(tip.Position).y - touchStartLocal.y;
                if (!dragging && Mathf.Abs(dy) > dragThreshold) dragging = true;
                if (dragging) SetScroll(touchStartScroll + dy);
            }
            else if (tip == null && listTip != null)
            {
                if (!dragging) TapAt(lastTouchWorld);
                listTip = null; dragging = false;
            }
        }

        private void HandlePads()
        {
            bool up = scrollUpPad != null && scrollUpPad.IsPoked, down = scrollDownPad != null && scrollDownPad.IsPoked;
            if (up) SetScroll(ScrollOffset - padScrollSpeed * Time.deltaTime);
            if (down) SetScroll(ScrollOffset + padScrollSpeed * Time.deltaTime);
            if (scrollUpGlow != null) scrollUpGlow.color = new Color(Cyan.r, Cyan.g, Cyan.b, up ? 0.6f : 0.15f);
            if (scrollDownGlow != null) scrollDownGlow.color = new Color(Cyan.r, Cyan.g, Cyan.b, down ? 0.6f : 0.15f);
        }

        private void HandleHold()
        {
            var tip = holdPad != null ? holdPad.Active : null;
            if (tip == null) needRelease = false;
            bool canWithdraw = Selected() != null && locker.Chute != null;

            if (tip != null && !needRelease && canWithdraw)
            {
                holdProgress = Mathf.Min(1f, holdProgress + Time.deltaTime / holdSeconds);
                if (holdAudio != null)
                {
                    if (!holdAudio.isPlaying) { holdAudio.clip = MiningFeedback.GetClip(MiningSound.HoldTone); holdAudio.loop = true; holdAudio.Play(); }
                    holdAudio.pitch = Mathf.Lerp(0.8f, 1.9f, holdProgress);
                    holdAudio.volume = Mathf.Lerp(0.25f, 0.6f, holdProgress);
                }
                if (Time.time >= nextHaptic) { nextHaptic = Time.time + 0.06f; tip.Pulse(Mathf.Lerp(0.08f, 0.4f, holdProgress), 0.05f); }
                if (holdProgress >= 1f) { CompleteWithdraw(); holdProgress = 0f; needRelease = true; }
            }
            else
            {
                if (tip != null && !needRelease && !canWithdraw && Time.time - lastDeny > 0.8f)
                {
                    lastDeny = Time.time;
                    MiningFeedback.Play(MiningSound.Deny, holdPad.transform.position, 0.5f);
                    tip.Pulse(0.2f, 0.1f);
                }
                holdProgress = Mathf.Max(0f, holdProgress - Time.deltaTime / drainSeconds);
                if (holdAudio != null && holdAudio.isPlaying && holdProgress <= 0f) holdAudio.Stop();
                if (holdAudio != null && holdAudio.isPlaying) holdAudio.pitch = Mathf.Lerp(0.8f, 1.9f, holdProgress);
            }
            if (holdFill != null) holdFill.anchorMax = new Vector2(holdProgress, 1f);
        }

        // ---------------- actions ----------------
        public void SetScroll(float offset)
        {
            var p = listContent.anchoredPosition;
            p.y = Mathf.Clamp(offset, 0f, MaxScroll);
            listContent.anchoredPosition = p;
            if (scrollRect != null) scrollRect.StopMovement();
        }

        private void TapAt(Vector3 world)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                var local = rows[i].rect.InverseTransformPoint(world);
                if (rows[i].rect.rect.Contains(new Vector2(local.x, local.y)))
                {
                    Select(i);
                    if (listTip != null) listTip.Pulse(0.2f, 0.03f);
                    return;
                }
            }
        }

        public void Select(int index)
        {
            if (index < 0 || index >= rows.Count) return;
            if (!hasSelection || rows[index].kind != selKind || rows[index].level != selLevel) holdProgress = 0f;
            hasSelection = true; selKind = rows[index].kind; selLevel = rows[index].level;
            MiningFeedback.Play(MiningSound.Click, rows[index].rect.position, 0.5f);
            RefreshAll();
        }

        private void CompleteWithdraw()
        {
            var e = Selected();
            if (e == null) return;
            string what = StorageLocker.DisplayName(e);
            if (!locker.TryWithdraw(e.kind, e.level)) { Flash("<color=#FF6A5A>Withdraw failed</color>"); return; }
            Withdrawals++;
            MiningFeedback.Play(MiningSound.Chime, holdPad.transform.position, 0.8f);
            MiningFeedback.Play(MiningSound.Clunk, holdPad.transform.position, 0.6f, 0.8f); // unlatch
            if (holdPad.Active != null) holdPad.Active.Pulse(0.7f, 0.2f);
            Flash("<color=#7CFC00>Withdrew " + what + "!\nCollect it from the locker chute.</color>");
            FloatingPopup.Show("Withdrawn!", holdPad.transform.position + holdPad.transform.forward * -0.05f + Vector3.up * 0.1f, new Color(0.5f, 1f, 0.5f), 0.05f, 1.2f);
        }

        private void Flash(string message)
        {
            statusFlash = message;
            statusFlashUntil = Time.time + 2.5f;
            RefreshDetails();
        }

        // ---------------- view ----------------
        private void RefreshAll()
        {
            if (locker == null) return;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                StoredEntry e = null;
                foreach (var x in locker.Entries) if (x.kind == r.kind && x.level == r.level) { e = x; break; }
                if (e == null) continue;
                bool sel = hasSelection && r.kind == selKind && r.level == selLevel;
                r.highlight.enabled = sel;
                r.accent.color = sel ? Cyan : new Color(Cyan.r, Cyan.g, Cyan.b, 0.15f);
                r.badge.color = StorageLocker.BadgeColor(e);
                r.badgeLabel.text = StorageLocker.BadgeText(e);
                r.badgeLabel.color = Contrast(r.badge.color);
                r.name.text = StorageLocker.DisplayName(e);
                r.stats.text = e.kind == StoredKind.Chunk ? (ChunkInfo.IsRefined((ChunkType)e.level) ? "Refined material" : "Mined material") : "Gear · " + StorageLocker.BadgeText(e);
                r.price.text = "<color=#7FDBFF>x" + e.count + "</color>";
            }
            if (moneyText != null)
            {
                int total = locker.TotalItems;
                moneyText.text = "<color=#7FDBFF>" + total + "</color> <size=70%>item" + (total == 1 ? "" : "s") + " stored · " + rows.Count + " stack" + (rows.Count == 1 ? "" : "s") + "</size>";
            }
            RefreshDetails();
        }

        private void RefreshDetails()
        {
            var e = Selected();
            if (e == null)
            {
                if (detailBadge != null) detailBadge.color = Empty;
                if (detailBadgeLabel != null) { detailBadgeLabel.text = "-"; detailBadgeLabel.color = Color.white; }
                if (detailName != null) detailName.text = "Locker is empty";
                if (detailStats != null) detailStats.text = "Drop a <b>pickaxe</b>, <b>gadget</b> or mined <b>ore / crystal</b>\ninto the glowing <b>DEPOSIT</b> tray below.\nStored items stay safe between sessions.";
                if (detailPrice != null) detailPrice.text = "";
                if (detailStatus != null) detailStatus.text = statusFlashUntil > 0f ? statusFlash : "<color=#9AA0AA>Nothing stored yet</color>";
                if (holdLabel != null) holdLabel.text = "EMPTY";
                if (holdBackground != null) holdBackground.color = new Color(Empty.r, Empty.g, Empty.b, 0.9f);
                return;
            }
            var bc = StorageLocker.BadgeColor(e);
            if (detailBadge != null) detailBadge.color = bc;
            if (detailBadgeLabel != null) { detailBadgeLabel.text = StorageLocker.BadgeText(e); detailBadgeLabel.color = Contrast(bc); }
            if (detailName != null) detailName.text = StorageLocker.DisplayName(e);
            if (detailStats != null) detailStats.text = StorageLocker.Description(e);
            if (detailPrice != null) detailPrice.text = "<color=#7FDBFF>x" + e.count + " stored</color>";
            if (detailStatus != null) detailStatus.text = statusFlashUntil > 0f ? statusFlash : "<color=#7CFC00>Ready to withdraw</color>";
            if (holdLabel != null) holdLabel.text = "HOLD TO WITHDRAW";
            if (holdBackground != null) holdBackground.color = new Color(0.05f, 0.45f, 0.55f, 0.95f);
        }

        private static Color Contrast(Color bg) => (0.299f * bg.r + 0.587f * bg.g + 0.114f * bg.b) > 0.55f ? new Color(0.05f, 0.06f, 0.09f) : Color.white;
    }
}
