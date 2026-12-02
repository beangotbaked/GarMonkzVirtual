namespace GarMonkz.Mining
{
    using System;
    using System.Collections.Generic;
    using UnityEngine;
    using UnityEngine.Serialization;

    /// <summary>
    /// A steel-cable zipline lift running through an enclosed dirt shaft, from a start station to an end station.
    /// In GarMonkz each zone has a lift station: the pulley + T-bar handle wait at the zone end (start) and the cable
    /// carries you back up to the Hub's arrival hall (end) - lifts only go back to the Hub.
    /// Gripping the handle attaches the whole Gorilla rig to the pulley (locomotion paused, rig kinematic) and slides
    /// it along the cable with a metallic zip loop and continuous haptics. The rider is released automatically at the
    /// end, or wherever they let go (falling back down the shaft). The empty handle then returns to the start.
    /// Events let the shaft doors (ShaftAutoDoor) close behind riders, open the arrival gate and re-open afterwards.
    /// Optionally locked until the zone is discovered (requireDiscovery).
    /// </summary>
    public class CaveZipline : MonoBehaviour
    {
        private enum State { Idle, Riding, Returning }

        [SerializeField, Range(1, ZoneDiscovery.ZoneCount)] private int zone = 1;
        [SerializeField] private string zoneName = "Zone";

        [Header("Cable")]
        [Tooltip("Cable end where the handle waits and rides start (the zone's lift station).")]
        [FormerlySerializedAs("topAnchor")]
        [SerializeField] private Transform startAnchor;
        [Tooltip("Cable end where riders are released (the Hub arrival hall).")]
        [FormerlySerializedAs("bottomAnchor")]
        [SerializeField] private Transform endAnchor;
        [Tooltip("Pulley that runs along the cable; the handle hangs from it.")]
        [SerializeField] private Transform pulley;
        [SerializeField] private ZiplineHandle handle;
        [Tooltip("Pulley rest position: this far along the cable from the start anchor (m).")]
        [FormerlySerializedAs("topInset")]
        [SerializeField] private float startInset = 0.45f;
        [Tooltip("The ride stops this far before the end anchor (m).")]
        [FormerlySerializedAs("bottomInset")]
        [SerializeField] private float endInset = 0.7f;
        [Tooltip("The Arriving event fires when the rider is this close to the end (m) - opens the arrival gate.")]
        [SerializeField] private float arriveNotifyDistance = 14f;

        [Header("Ride")]
        [SerializeField] private float maxSpeed = 9f;
        [SerializeField] private float acceleration = 5f;
        [SerializeField] private float braking = 7f;
        [SerializeField] private float arriveSpeed = 1.2f;
        [SerializeField] private float returnSpeed = 10f;
        [Tooltip("Minimum height of the rider's head above the landing floor when released (m).")]
        [SerializeField] private float minHeadClearance = 0.5f;
        [Tooltip("Maximum height of the rider's head above the landing floor when released (m).")]
        [SerializeField] private float maxHeadHeight = 2.2f;

        [Header("Lock")]
        [Tooltip("Locked until the zone is discovered on foot. Off for return lifts (you can only reach them on foot anyway).")]
        [SerializeField] private bool requireDiscovery;
        [Tooltip("Red energy barrier + sign shown while the zone hasn't been discovered.")]
        [SerializeField] private GameObject lockedBarrier;
        [Tooltip("Optional 'unlocked' decoration (zone label glow etc.) shown once discovered.")]
        [SerializeField] private GameObject unlockedDecor;

        private static CaveZipline activeRide;

        /// <summary>A rider grabbed the handle and the ride began.</summary>
        public event Action<CaveZipline> RideStarted;
        /// <summary>The ride ended (at the end station, or the rider let go).</summary>
        public event Action<CaveZipline> RideFinished;
        /// <summary>The rider is about to arrive (within arriveNotifyDistance of the end).</summary>
        public event Action<CaveZipline> Arriving;
        private bool arrivingSent;

        private readonly List<GorillaHand> holders = new List<GorillaHand>();
        private State state = State.Idle;
        private float distance, speed, length, nextHaptic;
        private Vector3 dir, rigOffset;
        private bool locked;
        private AudioSource zipAudio;
        private GorillaLocomotion.Player player;
        private Rigidbody body;
        private RigidbodyInterpolation savedInterpolation;

        public int Zone => zone;
        public string ZoneName => zoneName;
        public bool IsLocked => locked;
        public bool IsRiding => state == State.Riding;
        public bool IsIdle => state == State.Idle;
        /// <summary>0 at the top, 1 at the release point.</summary>
        public float Progress => length > 0f ? distance / length : 0f;
        public float Speed => speed;
        public static CaveZipline ActiveRide => activeRide;

        public bool CanGrabHandle =>
            !locked && ((state == State.Idle && activeRide == null) || (state == State.Riding && holders.Count < 2));

        /// <summary>World position of the T-bar grip (centre of the handle's grab collider).</summary>
        private Vector3 GripPoint
        {
            get
            {
                if (gripCollider == null && handle != null) gripCollider = handle.GetComponent<BoxCollider>();
                return gripCollider != null ? handle.transform.TransformPoint(gripCollider.center) : pulley.position;
            }
        }
        private BoxCollider gripCollider;

        private Vector3 StartPoint => startAnchor.position + dir * startInset;
        private Vector3 EndPoint => endAnchor.position - dir * endInset;

        private void Awake()
        {
            // Replaced by the Minecart Rail System — the zipline cable, pulley and handle still exist in the scene
            // as decor but no longer carry riders. ActiveRide stays null so dependent systems (ChasmSafetyNet,
            // OverworldPortal) behave as if nobody is on a zipline.
            if (MinecartRailSystem.AreLegacyLiftsDisabled)
            {
                enabled = false;
                return;
            }
            var full = endAnchor.position - startAnchor.position;
            dir = full.normalized;
            length = Mathf.Max(0.1f, full.magnitude - startInset - endInset);
            zipAudio = pulley.GetComponent<AudioSource>();
            if (zipAudio == null) zipAudio = pulley.gameObject.AddComponent<AudioSource>();
            zipAudio.playOnAwake = false; zipAudio.loop = true; zipAudio.spatialBlend = 1f;
            zipAudio.minDistance = 1.5f; zipAudio.maxDistance = 25f;
            zipAudio.clip = MiningFeedback.GetClip(MiningSound.Zip);
            PlacePulley(0f);
        }

        private void OnEnable()
        {
            ZoneDiscovery.Discovered += OnDiscovered;
            RefreshLock();
        }

        private void OnDisable()
        {
            ZoneDiscovery.Discovered -= OnDiscovered;
            if (state == State.Riding) EndRide(false);
        }

        private void OnDiscovered(int z) { if (z == zone) RefreshLock(); }

        public void RefreshLock()
        {
            locked = requireDiscovery && !ZoneDiscovery.IsDiscovered(zone);
            if (lockedBarrier != null) lockedBarrier.SetActive(locked);
            if (unlockedDecor != null) unlockedDecor.SetActive(!locked);
        }

        // ---------------- handle callbacks ----------------

        public void OnHandleGrabbed(GorillaHand hand)
        {
            if (!holders.Contains(hand)) holders.Add(hand);
            if (state == State.Idle && !locked) BeginRide(hand);
            hand.Pulse(0.5f, 0.08f);
        }

        /// <summary>A hand let go of the handle (GorillaHand clears its Held slot before calling this).</summary>
        public void OnHandleReleased()
        {
            holders.RemoveAll(h => h == null || !ReferenceEquals(h.Held, handle));
            if (state == State.Riding && holders.Count == 0) EndRide(false);
        }

        // ---------------- ride ----------------

        private void BeginRide(GorillaHand hand)
        {
            player = GorillaLocomotion.Player.Instance;
            if (player == null) return;
            body = player.GetComponent<Rigidbody>();

            state = State.Riding;
            activeRide = this;
            distance = 0f; speed = 0f;
            // The gripping hand stays on the T-bar: the rig hangs from the grip at the offset it had when it grabbed.
            rigOffset = player.transform.position - hand.transform.position;

            player.enabled = false;               // pause Gorilla Locomotion: the cable carries the rig now
            savedInterpolation = body.interpolation;
            body.linearVelocity = Vector3.zero;
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.None;

            MiningFeedback.Play(MiningSound.Clunk, pulley.position, 0.8f);
            zipAudio.pitch = 0.7f; zipAudio.volume = 0f; zipAudio.Play();
            arrivingSent = false;
            RideStarted?.Invoke(this);
        }

        private void EndRide(bool reachedEnd)
        {
            if (state != State.Riding) return;
            state = State.Returning;
            if (activeRide == this) activeRide = null;

            foreach (var h in holders) if (h != null) h.ForgetHeld(handle);
            holders.Clear();

            if (player != null && body != null)
            {
                if (reachedEnd) LiftAboveFloor();
                body.isKinematic = false;
                body.interpolation = savedInterpolation;
                player.enabled = true;
                Physics.SyncTransforms();
                player.InitializeValues();
                // Keep momentum if dropping off mid-ride; a gentle forward hop at the landing.
                body.linearVelocity = reachedEnd ? Flat(dir) * arriveSpeed : dir * speed;
            }

            zipAudio.Stop();
            MiningFeedback.Play(MiningSound.Clunk, pulley.position, reachedEnd ? 0.9f : 0.5f);
            RideFinished?.Invoke(this);
            MiningFeedback.HapticBoth(reachedEnd ? 0.5f : 0.3f, 0.12f);
            speed = 0f;
        }

        private void Update()
        {
            if (state == State.Riding) UpdateRide();
            else if (state == State.Returning) UpdateReturn();
            else PlacePulley(0f);
        }

        private void UpdateRide()
        {
            if (player == null || (Survival.PlayerHealth.Local != null && Survival.PlayerHealth.Local.IsDead)) { EndRide(false); return; }

            float dt = Time.deltaTime;
            float remaining = length - distance;
            float brakeSpeed = Mathf.Sqrt(arriveSpeed * arriveSpeed + 2f * braking * Mathf.Max(0f, remaining));
            speed = Mathf.Min(speed + acceleration * dt, maxSpeed, brakeSpeed);
            distance = Mathf.Min(length, distance + speed * dt);
            PlacePulley(distance);

            // Carry the rig: body follows the pulley; the hand followers follow the real controllers.
            var rigPos = GripPoint + rigOffset;
            player.transform.position = rigPos;
            body.position = rigPos;
            FollowController(player.leftHandFollower, player.leftHandTransform, player.leftHandOffset);
            FollowController(player.rightHandFollower, player.rightHandTransform, player.rightHandOffset);

            float k = speed / maxSpeed;
            zipAudio.pitch = Mathf.Lerp(0.7f, 1.5f, k);
            zipAudio.volume = Mathf.Lerp(0.15f, 0.75f, k);
            if (Time.time >= nextHaptic)
            {
                nextHaptic = Time.time + 0.06f;
                foreach (var h in holders) if (h != null) h.Pulse(Mathf.Lerp(0.08f, 0.4f, k), 0.07f);
            }

            if (!arrivingSent && length - distance <= arriveNotifyDistance) { arrivingSent = true; Arriving?.Invoke(this); }
            if (distance >= length - 0.001f) EndRide(true);
        }

        private void UpdateReturn()
        {
            distance = Mathf.Max(0f, distance - returnSpeed * Time.deltaTime);
            PlacePulley(distance);
            if (distance <= 0f) state = State.Idle;
        }

        private void FollowController(Transform follower, Transform controller, Vector3 offset)
        {
            if (follower == null || controller == null) return;
            var head = player.headCollider.transform.position;
            var p = controller.position + controller.rotation * offset;
            var d = p - head;
            if (d.magnitude > player.maxArmLength) p = head + d.normalized * player.maxArmLength;
            follower.position = p;
        }

        private void PlacePulley(float along)
        {
            pulley.position = Vector3.Lerp(StartPoint, EndPoint, length > 0f ? along / length : 0f);
            var flat = Flat(dir);
            pulley.rotation = Quaternion.LookRotation(dir, Vector3.up);
            // The handle hangs straight down from the pulley and trails back a little with speed (air drag).
            if (handle != null)
                handle.transform.rotation = Quaternion.LookRotation(flat, Vector3.up) * Quaternion.Euler(-Mathf.Clamp(speed * 2.2f, 0f, 18f), 0f, 0f);
        }

        /// <summary>
        /// Settles the released rider on the landing: finds the landing floor straight under the grip and puts the head
        /// between minHeadClearance and maxHeadHeight above it (never inside the floor, never up on the ledge's roof).
        /// </summary>
        private void LiftAboveFloor()
        {
            var head = player.headCollider.transform.position;
            if (!Physics.Raycast(GripPoint + Vector3.up * 0.1f, Vector3.down, out var hit, 6f, player.locomotionEnabledLayers.value, QueryTriggerInteraction.Ignore)) return;
            float target = Mathf.Clamp(head.y, hit.point.y + minHeadClearance, hit.point.y + maxHeadHeight);
            float shift = target - head.y;
            if (Mathf.Abs(shift) < 0.001f) return;
            var d = Vector3.up * shift;
            player.transform.position += d;
            body.position = player.transform.position;
            player.leftHandFollower.position += d;
            player.rightHandFollower.position += d;
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

        private void OnDrawGizmos()
        {
            if (startAnchor == null || endAnchor == null) return;
            Gizmos.color = new Color(0.8f, 0.85f, 0.9f);
            Gizmos.DrawLine(startAnchor.position, endAnchor.position);
        }
    }
}
