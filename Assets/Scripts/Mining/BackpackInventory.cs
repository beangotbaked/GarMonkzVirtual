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
    ///
    /// <para>
    /// New in this revision — the worn backpack is also <b>removable</b>: squeeze the grip on the bag with either
    /// hand to pop it off your back and hold it in front of you (set it down anywhere to inspect it), and release
    /// it near the back socket to snap it back on. A deliberately <b>generous shoulder-reach zone</b> sits around
    /// the upper back + shoulders so a casual reach lets go of a chunk into the bag — no painful spine-twist
    /// required — but accidental swings don't trigger it. While a chunk is held AND the holding hand sits inside
    /// the reach zone, the chunk is <b>auto-transferred</b> straight into the bag without the player needing to
    /// release the grip. The lid animates like a treasure chest: it pops open fast, pauses briefly while the
    /// chunk zips inside, and snaps shut. Over-network observers see the lid open and close too via
    /// <see cref="GarMonkz.Networking.NetworkPlayerGear.BagLidOpen"/>.
    /// </para>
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
        [Tooltip("Seconds the lid takes to pop fully open.")]
        [SerializeField, Range(0.05f, 1f)] private float lidOpenSeconds = 0.12f;
        [Tooltip("Seconds the lid holds fully open while the chunk zips inside (treasure-chest beat).")]
        [SerializeField, Range(0.05f, 1f)] private float lidHoldSeconds = 0.25f;
        [Tooltip("Seconds the lid takes to snap shut after the hold.")]
        [SerializeField, Range(0.05f, 1f)] private float lidCloseSeconds = 0.18f;
        [Tooltip("Centre of the bag's opening, in the backpack mesh's local space.")]
        [SerializeField] private Vector3 mouthLocal = new Vector3(0f, 0.17f, -0.02f);
        [Tooltip("A held chunk this close to the opening opens the lid and starts shrinking.")]
        [SerializeField] private float openRange = 0.42f;
        [Tooltip("Fully shrunk this close to the opening.")]
        [SerializeField] private float shrinkFullRange = 0.12f;
        [SerializeField, Range(0.1f, 1f)] private float shrinkScale = 0.4f;
        [Tooltip("Letting go closer than this to the opening stores the chunk.")]
        [SerializeField] private float storeRange = 0.3f;
        [SerializeField] private float suckSeconds = 0.18f;

        [Header("Hands-free auto-deposit (over-the-shoulder reach)")]
        [Tooltip("Radius of the forgiving over-the-shoulder reach zone that triggers hands-free deposit while the bag is WORN.")]
        [SerializeField, Range(0.2f, 1.5f)] private float shoulderReachRadius = 0.55f;
        [Tooltip("Centre of the shoulder reach zone, relative to the player's head yaw (-Z = behind, +Y = up). Generous enough to catch a reach near either shoulder.")]
        [SerializeField] private Vector3 shoulderReachLocalOffset = new Vector3(0f, -0.08f, -0.22f);
        [Tooltip("Radius of the deposit zone when the bag is held in-hand.")]
        [SerializeField, Range(0.1f, 1f)] private float heldReachRadius = 0.38f;
        [Tooltip("Seconds the holding hand must sit inside the reach zone before the chunk is auto-deposited. Small but non-zero so accidental swings don't trigger it.")]
        [SerializeField, Range(0f, 1.5f)] private float autoDepositDwellSeconds = 0.18f;
        [Tooltip("Hand must also be moving slower than this (m/s) to count as 'deliberately reaching', so a fast swing past the shoulder doesn't trigger a deposit.")]
        [SerializeField, Range(0.5f, 10f)] private float autoDepositMaxHandSpeed = 2.4f;

        [Header("Removable backpack")]
        [Tooltip("Snap the bag back to the back socket when released within this distance.")]
        [SerializeField, Range(0.1f, 1.2f)] private float snapBackDistance = 0.45f;
        [Tooltip("Optional explicit back-socket transform. If null, the socket is inferred from the bag mesh's parent at Awake (the point the mesh lives on when worn).")]
        [SerializeField] private Transform backSocket;

        private PlayerEconomyManager economy;
        private Transform viewer;
        private float flashUntil;
        private float lastDenyTime = float.NegativeInfinity;
        private float lastPopupTime = float.NegativeInfinity;
        private int shownLevel = -1;

        private class Loading { public Vector3 originalScale; public GorillaHand holder; public float factor = 1f; public float dwellStart = -1f; }
        private readonly Dictionary<OreChunk, Loading> loading = new Dictionary<OreChunk, Loading>();
        private readonly List<OreChunk> scratch = new List<OreChunk>();
        private GorillaHand[] hands;
        private Quaternion lidClosed;
        private float lid01;
        private int sucking;
        private Coroutine lidRoutine;

        // Removable-bag state.
        private Vector3 meshOriginalLocalPos;
        private Quaternion meshOriginalLocalRot;
        private Transform meshOriginalParent;
        private GorillaHand heldByHand;
        private BackpackGrabHandle grabHandle;

        /// <summary>World position of the bag's opening — follows the mesh when the bag is held in-hand.</summary>
        public Vector3 MouthPosition
        {
            get
            {
                var t = backpackMesh != null ? backpackMesh.transform : transform;
                return t.TransformPoint(mouthLocal);
            }
        }

        /// <summary>Centre of the hands-free reach zone (around the upper-back shoulders when worn, at the bag mouth when held).</summary>
        public Vector3 DepositZoneCenter
        {
            get
            {
                if (IsHeldInHand) return MouthPosition;
                if (viewer == null) return MouthPosition;
                var yaw = Quaternion.Euler(0f, viewer.eulerAngles.y, 0f);
                return viewer.position + yaw * shoulderReachLocalOffset;
            }
        }

        /// <summary>Radius of the reach zone (generous while worn, tighter while held so you can point-deposit).</summary>
        public float DepositZoneRadius => IsHeldInHand ? heldReachRadius : shoulderReachRadius;

        /// <summary>A backpack is worn and has room.</summary>
        public bool CanLoad => economy != null && economy.HasBackpack && economy.BagCount + sucking < economy.BagCapacity; // chunks on their way in hold a slot
        public float LidOpen01 => lid01;
        public bool IsLoading(OreChunk chunk) => chunk != null && loading.ContainsKey(chunk);
        public bool IsHeldInHand => heldByHand != null;
        public bool IsLidOpen => lidRoutine != null;

        private void Awake()
        {
            Local = this;
            if (lidHinge != null) lidClosed = lidHinge.localRotation;
            if (backpackMesh != null)
            {
                meshOriginalParent = backpackMesh.transform.parent;
                meshOriginalLocalPos = backpackMesh.transform.localPosition;
                meshOriginalLocalRot = backpackMesh.transform.localRotation;
                grabHandle = backpackMesh.GetComponent<BackpackGrabHandle>();
                if (grabHandle == null) grabHandle = backpackMesh.AddComponent<BackpackGrabHandle>();
                grabHandle.Owner = this;
            }
            if (backSocket == null && backpackMesh != null) backSocket = meshOriginalParent != null ? meshOriginalParent : transform;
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
            ApplyLidAngle();
        }

        // ------------------------------------------------------------------ removable bag
        /// <summary>Called by <see cref="BackpackGrabHandle"/> when a hand grips the worn bag off the back.</summary>
        internal void OnBagGrabbed(GorillaHand hand)
        {
            if (hand == null || backpackMesh == null) return;
            // Only the worn bag can be grabbed. No bag worn = nothing to grab.
            if (economy != null && !economy.HasBackpack) return;
            heldByHand = hand;
            backpackMesh.transform.SetParent(hand.HoldPoint, worldPositionStays: true);
            MiningFeedback.Play(MiningSound.Click, backpackMesh.transform.position, 0.45f, 1.2f);
            hand.Pulse(0.35f, 0.06f);
        }

        /// <summary>Called by <see cref="BackpackGrabHandle"/> when the hand lets go.</summary>
        internal void OnBagReleased(GorillaHand hand)
        {
            if (heldByHand != hand) return;
            heldByHand = null;
            if (backpackMesh == null) return;
            // Near enough to the back socket to re-dock? Snap back on.
            var socketWorld = backSocket != null ? backSocket.position : transform.position;
            float d = (backpackMesh.transform.position - socketWorld).magnitude;
            if (d <= snapBackDistance)
            {
                SnapToBack();
            }
            else
            {
                // Dropped away from the back: let it hang in place so the player can walk up to it and
                // inspect / manage. The mesh stays parented to its original back-socket parent (so the
                // GameObject travels with the player's rig) but holds its released local offset; the
                // player just has to reach the bag or bring it back to their shoulder to re-dock.
                backpackMesh.transform.SetParent(meshOriginalParent, worldPositionStays: true);
            }
        }

        /// <summary>Re-docks the mesh at the original back-socket local transform, with a satisfying clunk.</summary>
        public void SnapToBack()
        {
            if (backpackMesh == null) return;
            backpackMesh.transform.SetParent(meshOriginalParent, worldPositionStays: false);
            backpackMesh.transform.localPosition = meshOriginalLocalPos;
            backpackMesh.transform.localRotation = meshOriginalLocalRot;
            MiningFeedback.Play(MiningSound.Clunk, backpackMesh.transform.position, 0.6f, 0.95f);
            MiningFeedback.HapticBoth(0.35f, 0.08f);
        }

        /// <summary>True if the local player is currently able to grab the worn bag (a bag is on and nobody else is holding it).</summary>
        public bool CanGrabBag => economy != null && economy.HasBackpack && heldByHand == null;

        // ------------------------------------------------------------------ lid + loading
        private void UpdateLoading()
        {
            if (hands == null || hands.Length == 0) hands = FindObjectsByType<GorillaHand>(FindObjectsSortMode.None);
            var zoneCenter = DepositZoneCenter;
            float zoneRadius = DepositZoneRadius;
            bool canLoad = CanLoad;
            var drone = Shop.CompanionDrone.Instance;

            // Any held chunk whose hand is inside the reach zone starts a "loading" tracker. The tracker counts
            // dwell time; once it clears autoDepositDwellSeconds AND the hand isn't swinging, the chunk is sucked
            // in without the player having to release the grip.
            if (canLoad)
                foreach (var h in hands)
                {
                    var chunk = h != null ? h.HeldChunk : null;
                    if (chunk == null || chunk.IsConsumed || loading.ContainsKey(chunk)) continue;
                    float dHand = Vector3.Distance(h.transform.position, zoneCenter);
                    float dChunk = Vector3.Distance(chunk.transform.position, zoneCenter);
                    if (dHand > zoneRadius && dChunk > openRange) continue;
                    // The drone takes it instead if the chunk is nearer to the drone than to us.
                    if (drone != null && (drone.IsShrinking(chunk) || (drone.IsCollecting && Vector3.Distance(chunk.transform.position, drone.transform.position) < Mathf.Min(dHand, dChunk)))) continue;
                    loading[chunk] = new Loading { originalScale = chunk.BaseWorldScale, holder = h, dwellStart = Time.time };
                }

            bool anyNear = false;
            scratch.Clear(); scratch.AddRange(loading.Keys);
            foreach (var chunk in scratch)
            {
                var l = loading[chunk];
                if (chunk == null || chunk.IsConsumed) { loading.Remove(chunk); continue; }
                float dChunk = Vector3.Distance(chunk.transform.position, zoneCenter);
                float dHand = l.holder != null ? Vector3.Distance(l.holder.transform.position, zoneCenter) : dChunk;
                bool handInZone = dHand <= zoneRadius;

                if (chunk.IsHeld)
                {
                    l.holder = chunk.Holder;
                    // Visual shrink as the chunk nears the bag opening (keeps the existing feel when the player
                    // points the chunk directly at the mouth).
                    bool nearMouth = canLoad && dChunk < openRange;
                    float target = nearMouth ? Mathf.Lerp(1f, shrinkScale, Mathf.InverseLerp(openRange, shrinkFullRange, dChunk)) : 1f;
                    l.factor = Mathf.MoveTowards(l.factor, target, 4f * Time.deltaTime);
                    SetWorldScale(chunk.transform, l.originalScale * l.factor);
                    anyNear |= nearMouth || handInZone;

                    // Auto-deposit: the holding hand has stayed in the reach zone long enough and isn't
                    // swinging. Trigger the suck-in; BeginAbsorb() inside unparents the chunk from the hand.
                    if (canLoad && handInZone && l.holder != null)
                    {
                        if (l.dwellStart < 0f) l.dwellStart = Time.time;
                        bool dwellOk = (Time.time - l.dwellStart) >= autoDepositDwellSeconds;
                        bool slowEnough = l.holder.Velocity.magnitude <= autoDepositMaxHandSpeed;
                        if (dwellOk && slowEnough)
                        {
                            loading.Remove(chunk);
                            StartCoroutine(SuckIn(chunk, l.holder));
                            continue;
                        }
                    }
                    else if (l.dwellStart > 0f)
                    {
                        l.dwellStart = -1f; // hand left the zone or the chunk changed hands
                    }

                    // Classic release-into-mouth deposit still works: dropped near the opening while the hand
                    // is near the mouth is sucked in.
                    if (!nearMouth && !handInZone && l.factor >= 0.999f) loading.Remove(chunk);
                }
                else
                {
                    loading.Remove(chunk);
                    if (canLoad && dChunk < storeRange) StartCoroutine(SuckIn(chunk, l.holder));
                    else SetWorldScale(chunk.transform, l.originalScale); // let go away from the bag
                }
            }

            // Lid: open while a chunk is near or going in, then swing shut (chest-style, driven by coroutine).
            bool shouldBeOpen = (anyNear && canLoad) || sucking > 0;
            if (shouldBeOpen && lidRoutine == null) lidRoutine = StartCoroutine(ChestLidRoutine());
        }

        /// <summary>
        /// Treasure-chest lid beat: pop open fast, hold while the chunk zips in, then snap shut. Running as a
        /// coroutine means the lid completes its beat even after the chunk is already stored (no mid-animation
        /// cut-off), and the start/close moments play distinct SFX + haptics.
        /// </summary>
        private IEnumerator ChestLidRoutine()
        {
            // Pop open.
            MiningFeedback.Play(MiningSound.Click, MouthPosition, 0.45f, 1.5f);
            MiningFeedback.HapticBoth(0.25f, 0.04f);
            for (float t = 0f; t < lidOpenSeconds; t += Time.deltaTime)
            {
                lid01 = Mathf.SmoothStep(lid01, 1f, (t + Time.deltaTime) / lidOpenSeconds);
                yield return null;
            }
            lid01 = 1f;

            // Hold open while the chunk is sucked / mouth is occupied. Wait at least lidHoldSeconds then
            // keep waiting as long as there's still a chunk in transit so the player sees it land inside.
            float holdUntil = Time.time + lidHoldSeconds;
            while (Time.time < holdUntil || sucking > 0) yield return null;

            // Snap shut.
            float start = lid01;
            for (float t = 0f; t < lidCloseSeconds; t += Time.deltaTime)
            {
                lid01 = Mathf.Lerp(start, 0f, t / lidCloseSeconds);
                yield return null;
            }
            lid01 = 0f;
            MiningFeedback.Play(MiningSound.Clunk, MouthPosition, 0.55f, 0.95f);
            MiningFeedback.HapticBoth(0.15f, 0.04f);
            lidRoutine = null;
        }

        private void ApplyLidAngle()
        {
            if (lidHinge != null) lidHinge.localRotation = lidClosed * Quaternion.Euler(lidOpenAngle * lid01, 0f, 0f);
        }

        /// <summary>Sucks a chunk into the bag: it zips into the opening shrinking to nothing, then is stored with a pop.</summary>
        private IEnumerator SuckIn(OreChunk chunk, GorillaHand holder)
        {
            sucking++;
            // Make sure the lid is on its chest beat for this chunk.
            if (lidRoutine == null) lidRoutine = StartCoroutine(ChestLidRoutine());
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
            // Any time a new bag is put on, re-dock the mesh on the socket so it isn't left floating in-hand.
            if (IsHeldInHand && heldByHand != null) OnBagReleased(heldByHand);
            SnapToBack();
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
