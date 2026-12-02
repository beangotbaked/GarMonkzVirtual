namespace GarMonkz.Mining
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// The cave lift: one cage car running through a single enclosed, hand-dug shaft that links every station in
    /// order - Hub (top) - Zone 1 - Zone 2 - ... - Zone 6 (bottom). Riders only ever go UP, back towards the Hub.
    ///
    /// Calls are queued in the order buttons are pressed. If the car is free it comes straight down to the caller's
    /// level (empty - it never carries anyone down). The caller steps in, the landing door + car gate close behind them
    /// and the car heads back up. On the way up it stops at every floor whose button was pressed before the car got
    /// there, picks those players up too, and finishes at the Hub, where the arrival gate opens.
    ///
    /// Anti-pinch: if a player is in a doorway while its door is closing, the door goes back up, the player is
    /// smoothly glided into the car (or out into the Hub hall at the top), then the door closes again.
    /// </summary>
    public class ShaftElevator : MonoBehaviour
    {
        [Serializable]
        public class Floor
        {
            public string name;
            [Tooltip("Distance of this floor's stop along the path (0 = Hub).")]
            public float distance;
            public Transform landingLeaf;
            public Vector3 leafOpenOffset;
            public BoxCollider doorway;
            public PhysicalButton callButton;
            public TMP_Text display;
            [Tooltip("Which car gate faces this landing (index into carGates).")]
            public int carGate;
            [Tooltip("Where a pinched player is glided to.")]
            public Transform glideTarget;
            [NonSerialized] public Vector3 leafClosed;
            [NonSerialized] public float open01;
        }

        [Header("Route")]
        [Tooltip("Car-centre points of the shaft, starting at the Hub stop.")]
        [SerializeField] private Vector3[] path;
        [Tooltip("Index 0 = Hub (top), then Zone 1 .. Zone 6.")]
        [SerializeField] private Floor[] floors;

        [Header("Car")]
        [SerializeField] private Transform car;
        [SerializeField] private Transform[] carGates;
        [SerializeField] private Vector3 carGateOpenOffset = new Vector3(0f, 2.1f, 0f);
        [SerializeField] private BoxCollider carInterior;
        [SerializeField] private AudioSource carAudio;
        [SerializeField] private Light carLamp;

        [Header("Tuning")]
        [SerializeField] private float speed = 5f;
        [SerializeField] private float acceleration = 2.5f;
        [SerializeField] private float doorSeconds = 1.3f;
        [SerializeField] private float boardTimeout = 10f;
        [SerializeField] private float glideSeconds = 1.1f;

        private readonly List<int> calls = new List<int>();
        private float[] cum;
        private float s;                    // car distance along the path
        private float vel;
        private int atFloor;
        private Vector3[] gateClosed;
        private float[] gateOpen01;
        private bool riderAttached;
        private Vector3 riderOffset;
        private GorillaLocomotion.Player player;
        private Rigidbody body;

        public int AtFloor => atFloor;
        /// <summary>Car distance along <see cref="PathPoints"/> (0 = Hub stop).</summary>
        public float CarDistance => s;
        /// <summary>Car-centre route points (world space), starting at the Hub stop.</summary>
        public Vector3[] PathPoints => path;
        public Transform Car => car;
        public bool Moving { get; private set; }
        public bool GoingUp { get; private set; }
        public bool RiderAttached => riderAttached;
        public IReadOnlyList<int> Calls => calls;
        public int Stops { get; private set; }
        public int PinchGlides { get; private set; }
        public float Distance => s;
        public string Status { get; private set; } = "Idle at the Hub";

        private void Awake()
        {
            // Replaced by the Minecart Rail System — the cage, shaft and buttons stay as scenery but the lift logic
            // runs no coroutines, queues no calls and drags no rider.
            if (MinecartRailSystem.AreLegacyLiftsDisabled)
            {
                enabled = false;
                return;
            }
            cum = new float[path.Length];
            for (int i = 1; i < path.Length; i++) cum[i] = cum[i - 1] + Vector3.Distance(path[i - 1], path[i]);
            foreach (var f in floors) if (f.landingLeaf != null) f.leafClosed = f.landingLeaf.localPosition;
            gateClosed = new Vector3[carGates.Length]; gateOpen01 = new float[carGates.Length];
            for (int i = 0; i < carGates.Length; i++) gateClosed[i] = carGates[i].localPosition;
            for (int k = 1; k < floors.Length; k++)
            {
                int floor = k;
                if (floors[k].callButton != null) floors[k].callButton.onPressed.AddListener(() => Call(floor));
            }
            if (carAudio != null) { carAudio.clip = MiningFeedback.GetClip(MiningSound.Furnace); carAudio.loop = true; carAudio.playOnAwake = false; }
            s = floors[0].distance; atFloor = 0;
            car.position = PositionAt(s);
        }

        private void Start()
        {
            player = GorillaLocomotion.Player.Instance;
            if (player != null) body = player.GetComponent<Rigidbody>();
            StartCoroutine(Run());
        }

        // ---------------- public API ----------------

        /// <summary>Call button pressed on a floor (1..6). The Hub has no call button: the lift only goes up.</summary>
        public void Call(int floor)
        {
            if (floor <= 0 || floor >= floors.Length || calls.Contains(floor)) return;
            calls.Add(floor);
            MiningFeedback.Play(MiningSound.Click, floors[floor].callButton != null ? floors[floor].callButton.transform.position : car.position, 0.6f);
        }

        public Vector3 PositionAt(float d)
        {
            if (d <= 0f) return path[0];
            for (int i = 1; i < path.Length; i++)
                if (d <= cum[i]) return Vector3.Lerp(path[i - 1], path[i], Mathf.InverseLerp(cum[i - 1], cum[i], d));
            return path[path.Length - 1];
        }

        // ---------------- main loop ----------------

        private IEnumerator Run()
        {
            while (true)
            {
                if (calls.Count == 0) { yield return null; continue; }
                int target = calls[0];
                if (target == atFloor) { calls.RemoveAt(0); yield return Board(atFloor); yield return RideUp(); continue; }
                if (PlayerInCar()) { Status = "Waiting for the car to be empty"; yield return null; continue; }  // never carry anyone down

                Status = "Coming down to " + floors[target].name;
                GoingUp = false;
                yield return MoveTo(floors[target].distance, false);
                calls.Remove(target); atFloor = target;
                yield return Board(target);
                yield return RideUp();
            }
        }

        /// <summary>Heads up to the Hub, stopping at every floor called before the car gets there.</summary>
        private IEnumerator RideUp()
        {
            while (atFloor > 0)
            {
                GoingUp = true;
                Status = riderAttached ? "Going up to the Hub" : "Returning to the Hub";
                yield return MoveTo(floors[0].distance, true);   // MoveTo may stop early at a called floor (sets atFloor)
                if (atFloor == 0) { yield return ArriveHub(); break; }
                yield return Board(atFloor);
            }
        }

        private IEnumerator MoveTo(float target, bool pickUp)
        {
            Moving = true;
            if (carAudio != null) { carAudio.volume = 0f; carAudio.pitch = 0.55f; carAudio.Play(); }
            int stopFloor = -1;
            while (true)
            {
                // Going up: stop at the next called floor between us and the target (if we can still brake for it).
                if (pickUp && stopFloor < 0)
                {
                    float brake = vel * vel / (2f * acceleration) + 0.05f;
                    for (int k = floors.Length - 1; k >= 1; k--)
                    {
                        float d = floors[k].distance;
                        if (calls.Contains(k) && d < s - brake && d > target) { if (stopFloor < 0 || d > floors[stopFloor].distance) stopFloor = k; }
                    }
                    if (stopFloor >= 0) target = floors[stopFloor].distance;
                }

                float remaining = Mathf.Abs(target - s);
                if (remaining < 0.005f) break;
                float maxV = Mathf.Min(speed, Mathf.Sqrt(2f * acceleration * remaining));
                vel = Mathf.Min(maxV, vel + acceleration * Time.deltaTime);
                s = Mathf.MoveTowards(s, target, vel * Time.deltaTime);
                car.position = PositionAt(s);
                if (riderAttached) CarryRider();
                if (carAudio != null) { carAudio.volume = Mathf.Lerp(0.1f, 0.5f, vel / speed); carAudio.pitch = Mathf.Lerp(0.5f, 0.8f, vel / speed); }
                if (riderAttached && Time.frameCount % 6 == 0) MiningFeedback.HapticBoth(0.05f + 0.1f * vel / speed, 0.06f);
                UpdateDisplays();
                yield return null;
            }
            vel = 0f; s = target; car.position = PositionAt(s);
            if (riderAttached) CarryRider();
            if (carAudio != null) carAudio.Stop();
            Moving = false;
            Stops++;
            for (int k = 0; k < floors.Length; k++) if (Mathf.Abs(floors[k].distance - s) < 0.01f) { atFloor = k; break; }
            calls.Remove(atFloor);
            MiningFeedback.Play(MiningSound.Chime, car.position, 0.5f);
            MiningFeedback.Play(MiningSound.Clunk, car.position, 0.7f, 0.7f);
            UpdateDisplays();
        }

        /// <summary>Opens a landing, lets players in (or just stops for a rider), then closes and attaches whoever is inside.</summary>
        private IEnumerator Board(int k)
        {
            Status = "Boarding at " + floors[k].name;
            yield return Doors(k, true);
            float t0 = Time.time, inside = 0f;
            while (Time.time - t0 < boardTimeout)
            {
                if (riderAttached) break;                              // already carrying someone: short stop for the pickup
                inside = PlayerInCar() ? inside + Time.deltaTime : 0f;
                if (inside > 1.2f) break;
                yield return null;
            }
            if (riderAttached) yield return new WaitForSeconds(2.5f);
            yield return CloseWithPinchGuard(k, true);
            if (!riderAttached && PlayerInCar()) AttachRider();
        }

        private IEnumerator ArriveHub()
        {
            Status = "Arrived at the Hub";
            yield return Doors(0, true);
            if (riderAttached) DetachRider();
            float t0 = Time.time, outside = 0f;
            while (Time.time - t0 < 15f)
            {
                outside = !PlayerInCar() && !PlayerIn(floors[0].doorway) ? outside + Time.deltaTime : 0f;
                if (outside > 1.5f) break;
                yield return null;
            }
            yield return CloseWithPinchGuard(0, false);
            Status = "Idle at the Hub";
            UpdateDisplays();
        }

        private IEnumerator CloseWithPinchGuard(int k, bool glideIntoCar)
        {
            while (true)
            {
                bool pinched = false;
                var f = floors[k];
                while (f.open01 > 0f)
                {
                    if (PlayerIn(f.doorway) && !riderAttached) { pinched = true; break; }
                    StepDoors(k, false);
                    yield return null;
                }
                if (!pinched) { Slam(k); yield break; }
                // Pinch: back up, move the player clear, close again.
                yield return Doors(k, true);
                PinchGlides++;
                var target = glideIntoCar ? car.position : (f.glideTarget != null ? f.glideTarget.position : car.position);
                if (f.glideTarget != null && glideIntoCar) target = f.glideTarget.position;
                yield return Glide(target);
            }
        }

        // ---------------- doors ----------------

        private IEnumerator Doors(int k, bool open)
        {
            MiningFeedback.Play(MiningSound.Rumble, floors[k].landingLeaf != null ? floors[k].landingLeaf.position : car.position, 0.3f, open ? 1.3f : 1.1f);
            while (open ? floors[k].open01 < 1f : floors[k].open01 > 0f) { StepDoors(k, open); yield return null; }
            if (!open) Slam(k);
        }

        private void StepDoors(int k, bool open)
        {
            var f = floors[k];
            f.open01 = Mathf.MoveTowards(f.open01, open ? 1f : 0f, Time.deltaTime / doorSeconds);
            float e = f.open01 * f.open01 * (3f - 2f * f.open01);
            if (f.landingLeaf != null) f.landingLeaf.localPosition = f.leafClosed + f.leafOpenOffset * e;
            int g = f.carGate;
            if (g >= 0 && g < carGates.Length) { gateOpen01[g] = f.open01; carGates[g].localPosition = gateClosed[g] + carGateOpenOffset * e; }
        }

        private void Slam(int k)
        {
            var p = floors[k].landingLeaf != null ? floors[k].landingLeaf.position : car.position;
            MiningFeedback.Play(MiningSound.Clunk, p, 1f, 0.6f);
            MiningFeedback.Play(MiningSound.Crack, p, 0.3f, 0.7f);
        }

        // ---------------- player ----------------

        private static bool Contains(BoxCollider box, Vector3 p)
        {
            if (box == null) return false;
            var l = box.transform.InverseTransformPoint(p) - box.center; var h = box.size * 0.5f;
            return Mathf.Abs(l.x) <= h.x && Mathf.Abs(l.y) <= h.y && Mathf.Abs(l.z) <= h.z;
        }

        private bool PlayerIn(BoxCollider box)
        {
            if (player == null || box == null) return false;
            return Contains(box, player.headCollider.transform.position) || (player.bodyCollider != null && Contains(box, player.bodyCollider.bounds.center));
        }

        public bool PlayerInCar() => PlayerIn(carInterior);

        private void AttachRider()
        {
            if (player == null) return;
            riderAttached = true;
            riderOffset = player.transform.position - car.position;
            player.enabled = false;
            body.linearVelocity = Vector3.zero; body.isKinematic = true;
            MiningFeedback.HapticBoth(0.3f, 0.1f);
        }

        private void DetachRider()
        {
            riderAttached = false;
            body.isKinematic = false; body.linearVelocity = Vector3.zero;
            player.enabled = true;
            Physics.SyncTransforms();
            player.InitializeValues();
        }

        private void CarryRider()
        {
            var p = car.position + riderOffset;
            player.transform.position = p; body.position = p;
            Follow(player.leftHandFollower, player.leftHandTransform, player.leftHandOffset);
            Follow(player.rightHandFollower, player.rightHandTransform, player.rightHandOffset);
        }

        private void Follow(Transform follower, Transform controller, Vector3 offset)
        {
            if (follower == null || controller == null) return;
            var head = player.headCollider.transform.position;
            var p = controller.position + controller.rotation * offset;
            var d = p - head;
            if (d.magnitude > player.maxArmLength) p = head + d.normalized * player.maxArmLength;
            follower.position = p;
        }

        /// <summary>Smoothly moves the rig so the head ends above a point (horizontal glide).</summary>
        private IEnumerator Glide(Vector3 target)
        {
            if (player == null) yield break;
            player.enabled = false; body.isKinematic = true;
            var head = player.headCollider.transform.position;
            var delta = new Vector3(target.x - head.x, 0f, target.z - head.z);
            var r0 = player.transform.position; var l0 = player.leftHandFollower.position; var q0 = player.rightHandFollower.position;
            for (float t = 0f; t < 1f; t += Time.deltaTime / glideSeconds)
            {
                var d = delta * Mathf.SmoothStep(0f, 1f, t);
                player.transform.position = r0 + d; body.position = r0 + d;
                player.leftHandFollower.position = l0 + d; player.rightHandFollower.position = q0 + d;
                yield return null;
            }
            player.transform.position = r0 + delta; body.position = r0 + delta;
            player.leftHandFollower.position = l0 + delta; player.rightHandFollower.position = q0 + delta;
            body.isKinematic = false; body.linearVelocity = Vector3.zero; player.enabled = true;
            Physics.SyncTransforms(); player.InitializeValues();
        }

        // ---------------- displays / lamps ----------------

        private void Update()
        {
            for (int k = 1; k < floors.Length; k++)
                if (floors[k].callButton != null)
                    floors[k].callButton.SetColor(calls.Contains(k) ? new Color(1f, 0.75f, 0.1f) : new Color(0.25f, 0.2f, 0.15f));
            if (carLamp != null) carLamp.intensity = Moving ? 1.4f + 0.2f * Mathf.Sin(Time.time * 8f) : 1.1f;
            if (Time.frameCount % 15 == 0) UpdateDisplays();
        }

        private void UpdateDisplays()
        {
            string where = Moving ? (GoingUp ? "▲ " : "▼ ") + NearestFloorName() : floors[atFloor].name;
            foreach (var f in floors)
            {
                if (f.display == null) continue;
                int k = Array.IndexOf(floors, f);
                string queued = calls.Contains(k) ? "\n<color=#FFC34D>CALLED · #" + (calls.IndexOf(k) + 1) + " in queue</color>" : "";
                f.display.text = "LIFT: " + where + queued;
            }
        }

        private string NearestFloorName()
        {
            int best = 0; float bd = float.MaxValue;
            for (int k = 0; k < floors.Length; k++) { float d = Mathf.Abs(floors[k].distance - s); if (d < bd) { bd = d; best = k; } }
            return floors[best].name;
        }
    }
}
