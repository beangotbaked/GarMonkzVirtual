namespace GarMonkz.Mining
{
    using System.Collections;
    using UnityEngine;

    /// <summary>
    /// Heavy guillotine door (timber + iron) for the zipline lift shafts. It slides up into its header to open and
    /// drops shut with a mechanical clunk and a dust puff.
    ///
    /// Entrance (a zone's lift station): open while you approach. Step past the threshold into the shaft
    /// (<see cref="insideZone"/>) and it slides shut behind you. Walk back to the door (<see cref="exitZone"/>) without
    /// riding and it opens to let you out; it also re-opens as soon as the zipline ride finishes.
    ///
    /// ArrivalGate (the Hub end of all the shafts): closed, so nobody can climb down the shafts and skip the cave's
    /// tier gates. It opens when a rider is arriving and closes again once they've stepped clear.
    ///
    /// Anti-pinch: if the player is in the door's path while it's closing, it reverses back up, smoothly glides the
    /// player to <see cref="safePoint"/> (the zipline handle / the hall), then closes again.
    /// </summary>
    public class ShaftAutoDoor : MonoBehaviour
    {
        public enum Mode { Entrance, ArrivalGate }

        [SerializeField] private Mode mode = Mode.Entrance;
        [SerializeField] private CaveZipline[] ziplines;

        [Header("Door")]
        [SerializeField] private Transform leaf;
        [Tooltip("Leaf local offset when fully open (it rises into the header).")]
        [SerializeField] private Vector3 openOffset = new Vector3(0f, 3f, 0f);
        [SerializeField] private float closeSeconds = 1.6f;
        [SerializeField] private float openSeconds = 1.1f;
        [SerializeField] private ParticleSystem dust;

        [Header("Zones (trigger boxes)")]
        [Tooltip("Entrance: deeper inside the shaft - stepping in closes the door. Gate: the shaft side of the gate.")]
        [SerializeField] private BoxCollider insideZone;
        [Tooltip("Entrance: the strip just inside the door - standing here (not riding) opens it to let you out.")]
        [SerializeField] private BoxCollider exitZone;
        [Tooltip("The door's own path - anything here while it's closing makes it reverse.")]
        [SerializeField] private BoxCollider doorwayZone;
        [Tooltip("Where a pinched player is glided to (Entrance: in front of the zipline handle. Gate: into the hall).")]
        [SerializeField] private Transform safePoint;
        [SerializeField] private float glideSeconds = 1.1f;

        private Vector3 closedPos;
        private float open01;          // 0 closed .. 1 open
        private bool wantOpen;
        private bool wasInside;
        private bool pendingGlide;
        private bool gliding;
        private float closedSince = float.NegativeInfinity;
        private float holdOpenUntil;
        private bool moving;

        public bool IsOpen => open01 >= 0.999f;
        public bool IsClosed => open01 <= 0.001f;
        public bool IsClosing => !wantOpen && !IsClosed;
        public bool WantsOpen => wantOpen;
        public int Reversals { get; private set; }
        public int Glides { get; private set; }

        private void Awake()
        {
            closedPos = leaf.localPosition;
            wantOpen = mode == Mode.Entrance;
            open01 = wantOpen ? 1f : 0f;
            Apply();
        }

        private void OnEnable()
        {
            if (ziplines == null) return;
            foreach (var z in ziplines)
            {
                if (z == null) continue;
                z.RideStarted += OnRideStarted; z.RideFinished += OnRideFinished; z.Arriving += OnArriving;
            }
        }

        private void OnDisable()
        {
            if (ziplines == null) return;
            foreach (var z in ziplines)
            {
                if (z == null) continue;
                z.RideStarted -= OnRideStarted; z.RideFinished -= OnRideFinished; z.Arriving -= OnArriving;
            }
        }

        // ---------------- zipline events ----------------

        private void OnRideStarted(CaveZipline z) { if (mode == Mode.Entrance) SetOpen(false); }
        private void OnRideFinished(CaveZipline z)
        {
            if (mode == Mode.Entrance) SetOpen(true);
            else holdOpenUntil = Time.time + 1.2f;
        }
        private void OnArriving(CaveZipline z) { if (mode == Mode.ArrivalGate) { SetOpen(true); holdOpenUntil = Time.time + 3f; } }

        public void SetOpen(bool open)
        {
            if (wantOpen == open) return;
            wantOpen = open;
            MiningFeedback.Play(MiningSound.Rumble, leaf.position, 0.35f, open ? 1.3f : 1.1f);
        }

        // ---------------- per frame ----------------

        private bool AnyRiding()
        {
            if (ziplines == null) return false;
            foreach (var z in ziplines) if (z != null && z.IsRiding) return true;
            return false;
        }

        private static bool Contains(BoxCollider box, Vector3 p)
        {
            if (box == null) return false;
            var local = box.transform.InverseTransformPoint(p) - box.center;
            var h = box.size * 0.5f;
            return Mathf.Abs(local.x) <= h.x && Mathf.Abs(local.y) <= h.y && Mathf.Abs(local.z) <= h.z;
        }

        private bool PlayerIn(BoxCollider box)
        {
            var p = GorillaLocomotion.Player.Instance;
            if (p == null || box == null) return false;
            return Contains(box, p.headCollider.transform.position) || (p.bodyCollider != null && Contains(box, p.bodyCollider.bounds.center));
        }

        private void Update()
        {
            if (!gliding)
            {
                bool riding = AnyRiding();
                bool inside = PlayerIn(insideZone), atExit = PlayerIn(exitZone), inDoorway = PlayerIn(doorwayZone);

                if (mode == Mode.Entrance)
                {
                    if (wantOpen && inside && !wasInside && !pendingGlide) SetOpen(false);           // stepped into the shaft
                    if (!wantOpen && IsClosed && !riding && atExit && Time.time - closedSince > 0.6f) SetOpen(true); // walking back out
                }
                else
                {
                    if (wantOpen && !riding && Time.time > holdOpenUntil && !inside && !inDoorway) SetOpen(false);
                }

                // Anti-pinch: reverse, glide the player clear, then close again.
                if (IsClosing && inDoorway && !riding)
                {
                    Reversals++;
                    pendingGlide = true;
                    SetOpen(true);
                }
                if (pendingGlide && IsOpen) StartCoroutine(GlidePlayerAndClose());
                wasInside = inside;
            }

            float before = open01;
            open01 = Mathf.MoveTowards(open01, wantOpen ? 1f : 0f, Time.deltaTime / (wantOpen ? openSeconds : closeSeconds));
            if (!Mathf.Approximately(before, open01)) { Apply(); moving = true; }
            else if (moving)
            {
                moving = false;
                if (IsClosed) Slam();
                else MiningFeedback.Play(MiningSound.Clunk, leaf.position, 0.5f, 1.25f);
            }
        }

        private void Apply()
        {
            float k = open01 * open01 * (3f - 2f * open01); // smoothstep: heavy start/stop
            leaf.localPosition = closedPos + openOffset * k;
        }

        private void Slam()
        {
            closedSince = Time.time;
            MiningFeedback.Play(MiningSound.Clunk, leaf.position, 1f, 0.6f);
            MiningFeedback.Play(MiningSound.Crack, leaf.position, 0.35f, 0.7f);
            if (dust != null) dust.Emit(40);
            var p = GorillaLocomotion.Player.Instance;
            if (p != null && Vector3.Distance(p.headCollider.transform.position, leaf.position) < 4f) MiningFeedback.HapticBoth(0.35f, 0.1f);
        }

        /// <summary>Smoothly moves the Gorilla rig so its head ends above the safe point, then closes the door.</summary>
        private IEnumerator GlidePlayerAndClose()
        {
            pendingGlide = false;
            var player = GorillaLocomotion.Player.Instance;
            if (player == null || safePoint == null) { SetOpen(false); yield break; }
            gliding = true;
            Glides++;
            var body = player.GetComponent<Rigidbody>();
            player.enabled = false;
            body.isKinematic = true;
            var head = player.headCollider.transform.position;
            var delta = new Vector3(safePoint.position.x - head.x, 0f, safePoint.position.z - head.z);
            var rigStart = player.transform.position;
            var lStart = player.leftHandFollower.position; var rStart = player.rightHandFollower.position;
            for (float t = 0f; t < 1f; t += Time.deltaTime / glideSeconds)
            {
                float k = Mathf.SmoothStep(0f, 1f, t);
                var d = delta * k;
                player.transform.position = rigStart + d; body.position = rigStart + d;
                player.leftHandFollower.position = lStart + d; player.rightHandFollower.position = rStart + d;
                yield return null;
            }
            player.transform.position = rigStart + delta; body.position = rigStart + delta;
            player.leftHandFollower.position = lStart + delta; player.rightHandFollower.position = rStart + delta;
            body.isKinematic = false;
            body.linearVelocity = Vector3.zero;
            player.enabled = true;
            Physics.SyncTransforms();
            player.InitializeValues();
            gliding = false;
            wasInside = PlayerIn(insideZone);
            SetOpen(false);
        }
    }
}
