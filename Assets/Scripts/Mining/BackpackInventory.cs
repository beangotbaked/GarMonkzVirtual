namespace GarMonkz.Mining
{
    using System.Collections;
    using System.Collections.Generic;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// The local player's back socket. A backpack bought at the Tech Shop drops out of the dispenser and is put on by
    /// bringing it over the shoulder (see GarMonkz.Shop.BackpackItem); until then there is no bag and nothing can be
    /// stored. With a bag on, ore/crystal chunks brought or dropped into this zone are stored up to the worn bag's
    /// strict cap (Lv1 10 / Lv2 20 / Lv3 35 / Lv4 50), with a floating "X / MAX" counter and a "BAG FULL!" alert.
    /// Loading: bring a held chunk near the bag's opening (bag not full) and the hinged lid swings open while the chunk
    /// shrinks the closer it gets. Let go near the opening and it's sucked inside with a pop + haptic pulse, the counter
    /// goes up and the lid closes. Pull it away instead and it grows back and the lid closes. Thrown / dropped chunks
    /// that land in the bag zone are sucked in too.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class BackpackInventory : MonoBehaviour
    {
        /// <summary>The local player's back socket.</summary>
        public static BackpackInventory Local { get; private set; }

        [Tooltip("Visible backpack model, shown while a backpack is worn.")]
        [SerializeField] private GameObject backpackMesh;

        [Tooltip("Floating counter text, e.g. \"7 / 10\".")]
        [SerializeField] private TMP_Text counterText;

        [Tooltip("Counter root that turns to face the player's head.")]
        [SerializeField] private Transform counterRoot;

        [SerializeField] private Color normalColor = new Color(1f, 0.92f, 0.6f);
        [SerializeField] private Color fullColor = new Color(1f, 0.35f, 0.3f);
        [SerializeField] private float fullFlashSeconds = 1.6f;

        [Header("Lid + loading")]
        [Tooltip("Hinge of the lid (rotates about its local X to open).")]
        [SerializeField] private Transform lidHinge;
        [SerializeField] private float lidOpenAngle = 115f;
        [SerializeField] private float lidOpenSeconds = 0.22f;
        [Tooltip("Centre of the bag's opening, in this object's local space.")]
        [SerializeField] private Vector3 mouthLocal = new Vector3(0f, 0.17f, -0.02f);
        [Tooltip("A held chunk this close to the opening opens the lid and starts shrinking.")]
        [SerializeField] private float openRange = 0.42f;
        [Tooltip("Fully shrunk this close to the opening.")]
        [SerializeField] private float shrinkFullRange = 0.12f;
        [SerializeField, Range(0.1f, 1f)] private float shrinkScale = 0.4f;
        [Tooltip("Letting go closer than this to the opening stores the chunk.")]
        [SerializeField] private float storeRange = 0.3f;
        [SerializeField] private float suckSeconds = 0.18f;

        private PlayerEconomyManager economy;
        private Transform viewer;
        private float flashUntil;
        private float lastDenyTime = float.NegativeInfinity;
        private float lastPopupTime = float.NegativeInfinity;
        private int shownLevel = -1;

        private class Loading { public Vector3 originalScale; public GorillaHand holder; public float factor = 1f; }
        private readonly Dictionary<OreChunk, Loading> loading = new Dictionary<OreChunk, Loading>();
        private readonly List<OreChunk> scratch = new List<OreChunk>();
        private GorillaHand[] hands;
        private Quaternion lidClosed;
        private float lid01, lidVel;
        private int sucking;
        private bool lidWasOpen;

        /// <summary>World position of the bag's opening.</summary>
        public Vector3 MouthPosition => transform.TransformPoint(mouthLocal);
        /// <summary>A backpack is worn and has room.</summary>
        public bool CanLoad => economy != null && economy.HasBackpack && economy.BagCount + sucking < economy.BagCapacity; // chunks on their way in hold a slot
        public float LidOpen01 => lid01;
        public bool IsLoading(OreChunk chunk) => chunk != null && loading.ContainsKey(chunk);

        private void Awake()
        {
            Local = this;
            if (lidHinge != null) lidClosed = lidHinge.localRotation;
        }

        private void Start()
        {
            economy = PlayerEconomyManager.Instance;
            var player = GorillaLocomotion.Player.Instance != null ? GorillaLocomotion.Player.Instance : FindFirstObjectByType<GorillaLocomotion.Player>();
            viewer = player != null ? player.headCollider.transform : null;

            if (economy == null)
            {
                Debug.LogWarning("[BackpackInventory] No PlayerEconomyManager in the scene.", this);
                return;
            }

            economy.Changed += Refresh;
            Refresh();
        }

        private void OnDestroy()
        {
            if (economy != null) economy.Changed -= Refresh;
            if (Local == this) Local = null;
        }

        private void LateUpdate()
        {
            if (counterRoot != null && viewer != null)
            {
                var toCounter = counterRoot.position - viewer.position;
                if (toCounter.sqrMagnitude > 0.0001f) counterRoot.rotation = Quaternion.LookRotation(toCounter, Vector3.up);
            }

            if (flashUntil > 0f && Time.time > flashUntil)
            {
                flashUntil = 0f;
                Refresh();
            }

            UpdateLoading();
        }

        // ------------------------------------------------------------------ lid + loading
        private void UpdateLoading()
        {
            if (hands == null || hands.Length == 0) hands = FindObjectsByType<GorillaHand>(FindObjectsSortMode.None);
            var mouth = MouthPosition;
            bool canLoad = CanLoad;
            var drone = Shop.CompanionDrone.Instance;

            // held chunks entering the bag's reach
            if (canLoad)
                foreach (var h in hands)
                {
                    var chunk = h != null ? h.HeldChunk : null;
                    if (chunk == null || chunk.IsConsumed || loading.ContainsKey(chunk)) continue;
                    float d = Vector3.Distance(chunk.transform.position, mouth);
                    if (d > openRange) continue;
                    // the drone takes it instead if the chunk is nearer to the drone
                    if (drone != null && (drone.IsShrinking(chunk) || (drone.IsCollecting && Vector3.Distance(chunk.transform.position, drone.transform.position) < d))) continue;
                    loading[chunk] = new Loading { originalScale = chunk.BaseWorldScale, holder = h };
                }

            bool anyNear = false;
            scratch.Clear(); scratch.AddRange(loading.Keys);
            foreach (var chunk in scratch)
            {
                var l = loading[chunk];
                if (chunk == null || chunk.IsConsumed) { loading.Remove(chunk); continue; }
                float d = Vector3.Distance(chunk.transform.position, mouth);
                if (chunk.IsHeld)
                {
                    l.holder = chunk.Holder;
                    bool near = canLoad && d < openRange;
                    float target = near ? Mathf.Lerp(1f, shrinkScale, Mathf.InverseLerp(openRange, shrinkFullRange, d)) : 1f;
                    l.factor = Mathf.MoveTowards(l.factor, target, 4f * Time.deltaTime);
                    SetWorldScale(chunk.transform, l.originalScale * l.factor);
                    anyNear |= near;
                    if (!near && l.factor >= 0.999f) loading.Remove(chunk); // pulled away: back to full size
                }
                else
                {
                    loading.Remove(chunk);
                    if (canLoad && d < storeRange) StartCoroutine(SuckIn(chunk, l.holder));
                    else SetWorldScale(chunk.transform, l.originalScale); // let go away from the bag
                }
            }

            // lid: open while a chunk is near or going in, then swing shut
            float lidTarget = (anyNear && canLoad) || sucking > 0 ? 1f : 0f;
            lid01 = Mathf.SmoothDamp(lid01, lidTarget, ref lidVel, lidOpenSeconds * 0.5f);
            if (lidHinge != null) lidHinge.localRotation = lidClosed * Quaternion.Euler(lidOpenAngle * lid01, 0f, 0f);
            bool open = lidTarget > 0.5f;
            if (open != lidWasOpen)
            {
                lidWasOpen = open;
                MiningFeedback.Play(MiningSound.Click, mouth, open ? 0.25f : 0.35f, open ? 1.35f : 0.85f);
            }
        }

        /// <summary>Sucks a chunk into the bag: it zips into the opening shrinking to nothing, then is stored with a pop.</summary>
        private IEnumerator SuckIn(OreChunk chunk, GorillaHand holder)
        {
            sucking++;
            chunk.BeginAbsorb();
            var start = chunk.transform.position;
            var startScale = chunk.transform.localScale;
            for (float t = 0f; t < suckSeconds && chunk != null; t += Time.deltaTime)
            {
                float k = t / suckSeconds;
                chunk.transform.position = Vector3.Lerp(start, MouthPosition, k * k);
                chunk.transform.localScale = startScale * (1f - k * 0.9f);
                yield return null;
            }
            yield return null; // let the lid reach the top before it swings shut
            sucking--;
            if (chunk == null) yield break;
            if (economy != null && economy.TryStoreFromZone(chunk.Type, chunk.HarvestZone))
            {
                chunk.Consume();
                MiningFeedback.Play(MiningSound.Pop, MouthPosition, 0.75f, 1.15f);
                if (holder != null) holder.Pulse(0.5f, 0.06f);
                else MiningFeedback.HapticBoth(0.3f, 0.05f);
                if (economy.IsBagFull) ShowFull(null, false); // that was the last slot
            }
            else
            {
                ShowFull(holder, true); // filled up in the meantime: drop it back out
                chunk.transform.localScale = startScale;
                chunk.CancelAbsorb();
            }
        }

        private static void SetWorldScale(Transform t, Vector3 world)
        {
            var parent = t.parent != null ? t.parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(world.x / parent.x, world.y / parent.y, world.z / parent.z);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (economy == null) return;
            var chunk = other.GetComponentInParent<OreChunk>();
            if (chunk == null || chunk.IsConsumed) return;

            var holder = chunk.Holder;
            if (!economy.HasBackpack)
            {
                Deny(holder);
                if (Time.time - lastPopupTime > 2f)
                {
                    lastPopupTime = Time.time;
                    FloatingPopup.Show("No backpack!\n<size=70%>Buy one at the Tech Shop</size>", CounterPosition(), fullColor, 0.05f, 1.6f);
                }
                return;
            }

            if (economy.IsBagFull) { ShowFull(holder, true); return; }
            // held chunks open the lid and go in when they're let go (UpdateLoading); thrown / dropped ones are sucked in now
            if (chunk.IsHeld || chunk.IsAbsorbing || loading.ContainsKey(chunk)) return;
            StartCoroutine(SuckIn(chunk, null));
        }

        /// <summary>"BAG FULL!" alert: red flashing counter + popup (+ deny buzz when an item was refused).</summary>
        private void ShowFull(GorillaHand holder, bool refused)
        {
            flashUntil = Time.time + fullFlashSeconds;
            Refresh();
            if (refused) Deny(holder);
            if (Time.time - lastPopupTime > 1f)
            {
                lastPopupTime = Time.time;
                FloatingPopup.Show("BAG FULL!", CounterPosition(), fullColor, 0.06f, 1.4f);
                MiningFeedback.Play(MiningSound.Siren, transform.position, 0.25f, 1.6f);
            }
        }

        private void Deny(GorillaHand holder)
        {
            if (Time.time - lastDenyTime <= 0.5f) return;
            lastDenyTime = Time.time;
            MiningFeedback.Play(MiningSound.Deny, transform.position, 0.5f);
            if (holder != null) holder.Pulse(0.15f, 0.12f);
        }

        private Vector3 CounterPosition() => (counterRoot != null ? counterRoot.position : transform.position) + Vector3.up * 0.08f;

        /// <summary>Snap / jingle / rumble when a backpack is put on (called by the backpack item).</summary>
        public void PlayWornFeedback(int level)
        {
            MiningFeedback.Play(MiningSound.Upgrade, transform.position, 0.8f);
            MiningFeedback.Play(MiningSound.Clunk, transform.position, 0.5f);
            MiningFeedback.HapticBoth(0.4f, 0.15f);
            int cap = economy != null ? economy.BackpackCapacityAtLevel(level) : 0;
            var at = viewer != null ? viewer.position + viewer.forward * 0.6f + Vector3.up * 0.05f : CounterPosition();
            FloatingPopup.Show("Backpack Lv" + level + " equipped!\n<size=70%>" + cap + " item slots</size>", at, new Color(0.6f, 1f, 0.6f), 0.05f, 1.8f);
        }

        private void Refresh()
        {
            if (economy == null) return;
            bool worn = economy.HasBackpack;

            if (backpackMesh != null && backpackMesh.activeSelf != worn) backpackMesh.SetActive(worn);
            if (backpackMesh != null && worn && shownLevel != economy.BackpackLevel)
            {
                BackpackTint.Apply(backpackMesh.transform, economy.BackpackLevel);
                shownLevel = economy.BackpackLevel;
            }
            if (counterRoot != null && counterRoot.gameObject.activeSelf != worn) counterRoot.gameObject.SetActive(worn);

            if (counterText != null)
            {
                bool flashing = flashUntil > 0f;
                string count = economy.BagCount + " / " + economy.BagCapacity;
                counterText.text = flashing || economy.IsBagFull ? "<b>BAG FULL!</b>\n" + count : count;
                counterText.color = flashing || economy.IsBagFull ? fullColor : normalColor;
            }
        }
    }
}
