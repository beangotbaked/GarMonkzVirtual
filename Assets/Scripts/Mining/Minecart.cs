namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using GarMonkz.Cosmetics;
    using TMPro;
    using UnityEngine;
    using UnityEngine.InputSystem;

    /// <summary>
    /// Multi-passenger manual minecart. Rides along a <see cref="RailTrack"/>, driven by in-cart hand-pump and brake
    /// levers, with up to 4 seat anchors so friends can ride together. Networking comes from the sibling
    /// <see cref="NetworkedMinecart"/> (optional): if present, the cart reads its authoritative
    /// <c>Distance</c>/<c>Speed</c>/<c>TrackDir</c> every frame so other clients stay smoothly in sync.
    ///
    /// The cart is intentionally built from primitives at Awake — box body, four wheels, hand-pump and brake levers,
    /// seat anchors and a track-switch request lever — so it can be dropped into the scene without authored meshes.
    /// </summary>
    public class Minecart : MonoBehaviour
    {
        [Header("Rails")]
        [Tooltip("Which rail this cart is currently riding on. If left null the system looks up Downbound/Upbound by TrackDir.")]
        [SerializeField] private RailTrack track;
        [SerializeField] private RailDirection trackDir = RailDirection.Downbound;
        [Tooltip("Current distance along the track (0 = first station).")]
        [SerializeField] private float distance = 0f;

        [Header("Physics")]
        [SerializeField] private float pumpAcceleration = 3.5f;
        [SerializeField] private float coastDeceleration = 0.6f;
        [SerializeField] private float brakeDeceleration = 6f;
        [SerializeField] private float maxSpeed = 7.5f;

        [Header("Visuals")]
        [SerializeField] private Color bodyColor = new Color(0.35f, 0.21f, 0.11f);
        [SerializeField] private Color trimColor = new Color(0.72f, 0.56f, 0.18f);
        [SerializeField] private Color wheelColor = new Color(0.22f, 0.22f, 0.25f);

        [Header("Seating")]
        [Tooltip("How far above the floor of the cart the rider's head should sit.")]
        [SerializeField] private float seatHeight = 0.75f;
        [Tooltip("Lateral spread between seat anchors inside the cart.")]
        [SerializeField] private float seatSpread = 0.8f;

        // --- runtime ---
        private readonly List<Transform> seats = new List<Transform>();
        private MinecartLever pumpLever;
        private MinecartLever brakeLever;
        private MinecartLever switchLever;
        private TMP_Text signLabel;
        private NetworkedMinecart netCart;
        private InputAction seatButton;
        private bool localSeated;
        private int localSeatIndex = -1;
        private Vector3 preSitRigPosition;
        private Quaternion preSitRigRotation;
        private bool preSitDisableMovement;
        private float lastBoardPress = float.NegativeInfinity;
        private float pumpCharge;        // builds while player is pulling the pump; drains back toward 0
        private float brakeCharge;       // builds while player is holding the brake
        private bool stoppedAtStation;

        public RailTrack Track => track;
        public RailDirection TrackDir => trackDir;
        public float Distance => distance;
        public float Speed { get; private set; }
        public bool LocalSeated => localSeated;
        public IReadOnlyList<Transform> Seats => seats;

        // -------------------------------------------------------------------- lifecycle
        private void Awake()
        {
            BuildCart();
            seatButton = new InputAction("Minecart Y", InputActionType.Button);
            seatButton.AddBinding("<XRController>{LeftHand}/secondaryButton");
            seatButton.Enable();
            netCart = GetComponent<NetworkedMinecart>();
            if (netCart == null)
            {
                var fcm = GarMonkz.Networking.FusionConnectionManager.Instance;
                if (fcm != null && fcm.NetworkedMinecartPrefab != null)
                {
                    var spawned = fcm.TrySpawnPerInstanceProxy(fcm.NetworkedMinecartPrefab, this,
                        no => { var nm = no.GetComponent<NetworkedMinecart>(); if (nm != null) nm.BindOwner(this); });
                    if (spawned != null) netCart = spawned.GetComponent<NetworkedMinecart>();
                }
            }
            if (MinecartRailSystem.Instance != null) MinecartRailSystem.Instance.RegisterCart(this);
        }

        private void OnDestroy()
        {
            seatButton?.Dispose();
            if (localSeated) UnseatLocal();
            if (MinecartRailSystem.Instance != null) MinecartRailSystem.Instance.UnregisterCart(this);
        }

        private void Start()
        {
            RebindTrack();
            SnapToTrack();
        }

        /// <summary>Called by NetworkedMinecart to install the authoritative distance/speed/track.</summary>
        public void ApplyNetworkedState(float dist, float speed, int trackDirId)
        {
            distance = dist;
            Speed = speed;
            if (trackDirId == 0 || trackDirId == 1)
            {
                var newDir = (RailDirection)trackDirId;
                if (newDir != trackDir)
                {
                    trackDir = newDir;
                    RebindTrack();
                }
            }
            SnapToTrack();
        }

        /// <summary>
        /// Looks the active track up from <see cref="MinecartRailSystem"/> using the current direction, if the track
        /// field wasn't wired explicitly. Keeps the cart riding on the matching line after a direction swap at a turn.
        /// </summary>
        public void RebindTrack()
        {
            if (track != null) return; // explicit scene wiring wins
            var rails = MinecartRailSystem.Instance;
            if (rails == null) return;
            track = trackDir == RailDirection.Downbound ? rails.Downbound : rails.Upbound;
        }

        // -------------------------------------------------------------------- physics
        private void Update()
        {
            if (track == null) RebindTrack();
            // Local authority: only the driver (the Shared-Mode state authority) and the locally seated player
            // drive physics. Others lerp from the networked state.
            bool localAuthority = (netCart == null) || (netCart != null && netCart.HasStateAuthority) || localSeated;
            if (localAuthority)
            {
                // Pump adds forward speed; brake soaks it up. Coast friction prevents infinite rolling.
                Speed += pumpCharge * pumpAcceleration * Time.deltaTime;
                Speed -= brakeCharge * brakeDeceleration * Time.deltaTime;
                Speed -= coastDeceleration * Time.deltaTime * Mathf.Sign(Speed);
                float maxThis = track != null ? Mathf.Min(maxSpeed, track.MaxSpeed) : maxSpeed;
                Speed = Mathf.Clamp(Speed, 0f, maxThis);
                pumpCharge = Mathf.Max(0f, pumpCharge - Time.deltaTime * 1.2f);
                brakeCharge = Mathf.Max(0f, brakeCharge - Time.deltaTime * 0.6f);

                distance += Speed * Time.deltaTime;
                if (track != null)
                {
                    float end = track.TotalLength;
                    if (distance >= end) { distance = end; Speed = 0f; }
                    // Auto-stop at any station marked as "autoStop"
                    int next = track.NextStationIndex(distance);
                    var s = track.GetStation(next);
                    if (s != null && s.autoStop && Mathf.Abs(track.StationDistance(next) - distance) < 0.4f && Speed > 0f)
                    {
                        Speed = 0f;
                        stoppedAtStation = true;
                    }
                }
            }
            SnapToTrack();
            TickSeatButton();
            UpdateSign();
            if (localSeated) HoldLocalSeatedPose();
        }

        private void SnapToTrack()
        {
            if (track == null) return;
            var pos = track.WorldAtDistance(distance);
            var tangent = track.TangentAtDistance(distance);
            // Rotate the cart so forward follows the rail's tangent, pitched toward the slope.
            var flat = tangent; flat.y = 0f;
            Vector3 fwd = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.forward;
            var rot = Quaternion.LookRotation(fwd, Vector3.up);
            // Add a pitch so the cart visibly tilts with the slope.
            float slope = Mathf.Clamp(tangent.y, -0.6f, 0.6f);
            rot *= Quaternion.AngleAxis(Mathf.Rad2Deg * Mathf.Asin(slope), Vector3.right);
            transform.SetPositionAndRotation(pos, rot);
        }

        // -------------------------------------------------------------------- lever callbacks
        /// <summary>Called by the pump lever when a hand pumps it (positive = forward swing).</summary>
        public void OnPumpStroke(float strength)
        {
            pumpCharge = Mathf.Clamp01(pumpCharge + Mathf.Abs(strength) * 0.7f);
            MiningFeedback.Play(MiningSound.Click, pumpLever != null ? pumpLever.transform.position : transform.position, 0.6f, 1.1f);
            MiningFeedback.HapticBoth(0.35f, 0.08f);
        }

        /// <summary>Called by the brake lever while a hand is on it.</summary>
        public void OnBrakeHold()
        {
            brakeCharge = Mathf.Min(1f, brakeCharge + Time.deltaTime * 2.2f);
            // Brake sparks when cart is actually moving.
            if (Speed > 0.2f && Time.frameCount % 6 == 0)
                CaveGlowFX.Sparks(transform.position + Vector3.down * 0.3f, new Color(1f, 0.7f, 0.25f), 4);
        }

        /// <summary>Called by the in-cart Track Switch lever: swaps the cart to the opposite line at the next junction.</summary>
        public void OnSwitchLeverPulled()
        {
            trackDir = trackDir == RailDirection.Downbound ? RailDirection.Upbound : RailDirection.Downbound;
            var rails = MinecartRailSystem.Instance;
            track = rails != null ? (trackDir == RailDirection.Downbound ? rails.Downbound : rails.Upbound) : track;
            distance = 0f;
            Speed = 0f;
            MiningFeedback.Play(MiningSound.Clunk, transform.position, 0.9f);
            MiningFeedback.HapticBoth(0.55f, 0.15f);
            FloatingPopup.Show("<color=#FFE07A>Track: " + trackDir + "</color>", transform.position + Vector3.up * 1.6f,
                new Color(1f, 0.85f, 0.3f), 0.07f, 1.6f);
            if (netCart != null) netCart.PushState(distance, Speed, (int)trackDir);
        }

        /// <summary>
        /// External scene-placed <see cref="TrackSwitchJunction"/> calls this when a rider flips a trackside switch
        /// in time: the cart moves to the junction's target station on the opposite line.
        /// </summary>
        public void ApplyJunctionSwitch(RailDirection newDir, float newDistance)
        {
            trackDir = newDir;
            track = null; // force rebind
            RebindTrack();
            distance = Mathf.Max(0f, newDistance);
            Speed = 0f;
            if (netCart != null) netCart.PushState(distance, Speed, (int)trackDir);
        }

        // -------------------------------------------------------------------- seating
        /// <summary>Tries to seat the local player in the given seat index.</summary>
        public bool SeatLocal(int seatIndex)
        {
            if (seatIndex < 0 || seatIndex >= seats.Count) return false;
            var player = GorillaLocomotion.Player.Instance;
            if (player == null) return false;
            localSeated = true;
            localSeatIndex = seatIndex;
            preSitRigPosition = player.transform.position;
            preSitRigRotation = player.transform.rotation;
            preSitDisableMovement = player.disableMovement;
            player.disableMovement = true;
            HoldLocalSeatedPose();
            if (netCart != null) netCart.RequestInputAuthority();
            MiningFeedback.Play(MiningSound.Chime, transform.position, 0.6f, 1.3f);
            return true;
        }

        public void UnseatLocal()
        {
            var player = GorillaLocomotion.Player.Instance;
            localSeated = false;
            localSeatIndex = -1;
            if (player != null)
            {
                player.disableMovement = preSitDisableMovement;
                var exit = transform.position + transform.right * 1.5f + Vector3.up * 0.2f;
                player.transform.SetPositionAndRotation(exit, preSitRigRotation);
                var body = player.GetComponent<Rigidbody>();
                if (body != null) { body.position = exit; body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
                if (player.leftHandFollower != null) player.leftHandFollower.position = exit + Vector3.up * 0.9f + Vector3.left * 0.2f;
                if (player.rightHandFollower != null) player.rightHandFollower.position = exit + Vector3.up * 0.9f + Vector3.right * 0.2f;
                Physics.SyncTransforms();
                player.InitializeValues();
            }
        }

        private void HoldLocalSeatedPose()
        {
            var player = GorillaLocomotion.Player.Instance;
            if (player == null || localSeatIndex < 0 || localSeatIndex >= seats.Count) return;
            var seat = seats[localSeatIndex];
            var head = player.headCollider != null ? player.headCollider.transform : player.transform;
            float headAboveRig = head.position.y - player.transform.position.y;
            var target = new Vector3(seat.position.x, seat.position.y + seatHeight - headAboveRig, seat.position.z);
            player.transform.position = target;
            player.transform.rotation = transform.rotation;
        }

        /// <summary>Returns true if the local player's head is within boarding range of any seat.</summary>
        public bool InBoardingRange(Vector3 headPos, float radius = 2.2f)
        {
            foreach (var s in seats) if ((s.position - headPos).sqrMagnitude <= radius * radius) return true;
            return false;
        }

        private void TickSeatButton()
        {
            // Don't fight the throne or an open menu: Y is reserved there.
            if (FloatingIslandThrone.Instance != null && FloatingIslandThrone.Instance.IsLocalSeated) return;
            if (RoomSettingsPanel.Instance != null && RoomSettingsPanel.Instance.IsOpen) return;

            if (!seatButton.WasPressedThisFrame()) return;
            if (Time.time - lastBoardPress < 0.25f) return;
            lastBoardPress = Time.time;

            var player = GorillaLocomotion.Player.Instance;
            if (player == null) return;
            if (localSeated) { UnseatLocal(); return; }

            var head = player.headCollider != null ? player.headCollider.transform.position : player.transform.position;
            if (!InBoardingRange(head)) return;
            // Pick the nearest free seat.
            int best = -1;
            float bestD = float.PositiveInfinity;
            for (int i = 0; i < seats.Count; i++)
            {
                float d = (seats[i].position - head).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            if (best >= 0) SeatLocal(best);
        }

        private void UpdateSign()
        {
            if (signLabel == null || track == null) return;
            int next = track.NextStationIndex(distance);
            var s = track.GetStation(next);
            string nextLabel = s != null ? (string.IsNullOrEmpty(s.label) ? ("Zone " + s.zone) : s.label) : "...";
            signLabel.text = (trackDir == RailDirection.Downbound ? "⬇ " : "⬆ ") + nextLabel + "\n<size=55%>" + Speed.ToString("0.0") + " m/s</size>";
        }

        // -------------------------------------------------------------------- construction
        private void BuildCart()
        {
            // Floor
            var floor = MakePrimitive(PrimitiveType.Cube, "Floor", transform,
                new Vector3(0f, 0.1f, 0f), Quaternion.identity,
                new Vector3(1.6f, 0.08f, 2.4f), bodyColor, keepCollider: true);
            floor.layer = 0;
            // Side walls
            MakePrimitive(PrimitiveType.Cube, "SideL", transform,
                new Vector3(-0.78f, 0.6f, 0f), Quaternion.identity,
                new Vector3(0.1f, 1.0f, 2.4f), bodyColor);
            MakePrimitive(PrimitiveType.Cube, "SideR", transform,
                new Vector3(0.78f, 0.6f, 0f), Quaternion.identity,
                new Vector3(0.1f, 1.0f, 2.4f), bodyColor);
            MakePrimitive(PrimitiveType.Cube, "SideF", transform,
                new Vector3(0f, 0.6f, 1.16f), Quaternion.identity,
                new Vector3(1.6f, 1.0f, 0.1f), bodyColor);
            MakePrimitive(PrimitiveType.Cube, "SideB", transform,
                new Vector3(0f, 0.6f, -1.16f), Quaternion.identity,
                new Vector3(1.6f, 1.0f, 0.1f), bodyColor);
            // Metal trim
            MakePrimitive(PrimitiveType.Cube, "TrimTopL", transform,
                new Vector3(-0.78f, 1.1f, 0f), Quaternion.identity, new Vector3(0.14f, 0.06f, 2.46f), trimColor);
            MakePrimitive(PrimitiveType.Cube, "TrimTopR", transform,
                new Vector3(0.78f, 1.1f, 0f), Quaternion.identity, new Vector3(0.14f, 0.06f, 2.46f), trimColor);

            // Wheels (four) — flattened cylinders on each corner.
            for (int i = 0; i < 4; i++)
            {
                float x = ((i & 1) == 0 ? -1f : 1f) * 0.85f;
                float z = ((i & 2) == 0 ? -1f : 1f) * 0.95f;
                MakePrimitive(PrimitiveType.Cylinder, "Wheel" + i, transform,
                    new Vector3(x, 0.0f, z), Quaternion.AngleAxis(90f, Vector3.forward),
                    new Vector3(0.35f, 0.06f, 0.35f), wheelColor);
            }

            // Seats — 4 of them (2x2) along the cart's length.
            for (int s = 0; s < 4; s++)
            {
                float x = ((s & 1) == 0 ? -1f : 1f) * seatSpread * 0.5f;
                float z = ((s & 2) == 0 ? -1f : 1f) * 0.55f;
                var seat = new GameObject("Seat" + s).transform;
                seat.SetParent(transform, false);
                seat.localPosition = new Vector3(x, 0.14f, z);
                seats.Add(seat);
            }

            // Pump lever (front)
            var pumpRoot = new GameObject("PumpLever").transform;
            pumpRoot.SetParent(transform, false);
            pumpRoot.localPosition = new Vector3(0f, 0.5f, 0.85f);
            MakePrimitive(PrimitiveType.Cube, "PumpBase", pumpRoot,
                Vector3.zero, Quaternion.identity, new Vector3(0.14f, 0.2f, 0.14f), trimColor);
            var pumpHandle = MakePrimitive(PrimitiveType.Cube, "PumpHandle", pumpRoot,
                new Vector3(0f, 0.55f, 0f), Quaternion.identity, new Vector3(0.1f, 0.9f, 0.1f), trimColor);
            MakePrimitive(PrimitiveType.Sphere, "PumpKnob", pumpHandle.transform,
                new Vector3(0f, 0.55f, 0f), Quaternion.identity, new Vector3(1.6f, 1.6f, 1.6f), bodyColor);
            // Trigger zone that actually catches the hand swings
            var pumpTrigGo = new GameObject("PumpTrigger");
            pumpTrigGo.transform.SetParent(pumpHandle.transform, false);
            pumpTrigGo.transform.localPosition = new Vector3(0f, 0.3f, 0f);
            var pumpBc = pumpTrigGo.AddComponent<BoxCollider>();
            pumpBc.isTrigger = true;
            pumpBc.size = new Vector3(0.35f, 0.75f, 0.35f);
            pumpLever = pumpTrigGo.AddComponent<MinecartLever>();
            pumpLever.cart = this;
            pumpLever.kind = MinecartLever.Kind.Pump;
            pumpLever.hinge = pumpHandle.transform;
            pumpLever.hingeMin = -22f;
            pumpLever.hingeMax = 22f;

            // Brake lever (back)
            var brakeRoot = new GameObject("BrakeLever").transform;
            brakeRoot.SetParent(transform, false);
            brakeRoot.localPosition = new Vector3(0.45f, 0.5f, -0.8f);
            MakePrimitive(PrimitiveType.Cube, "BrakeBase", brakeRoot,
                Vector3.zero, Quaternion.identity, new Vector3(0.14f, 0.2f, 0.14f), trimColor);
            var brakeHandle = MakePrimitive(PrimitiveType.Cube, "BrakeHandle", brakeRoot,
                new Vector3(0f, 0.4f, 0f), Quaternion.AngleAxis(18f, Vector3.right), new Vector3(0.1f, 0.7f, 0.1f), new Color(0.75f, 0.12f, 0.1f));
            MakePrimitive(PrimitiveType.Sphere, "BrakeKnob", brakeHandle.transform,
                new Vector3(0f, 0.55f, 0f), Quaternion.identity, new Vector3(1.6f, 1.6f, 1.6f), new Color(1f, 0.25f, 0.2f));
            var brakeTrigGo = new GameObject("BrakeTrigger");
            brakeTrigGo.transform.SetParent(brakeHandle.transform, false);
            brakeTrigGo.transform.localPosition = new Vector3(0f, 0.3f, 0f);
            var brakeBc = brakeTrigGo.AddComponent<BoxCollider>();
            brakeBc.isTrigger = true;
            brakeBc.size = new Vector3(0.3f, 0.7f, 0.3f);
            brakeLever = brakeTrigGo.AddComponent<MinecartLever>();
            brakeLever.cart = this;
            brakeLever.kind = MinecartLever.Kind.Brake;
            brakeLever.hinge = brakeHandle.transform;
            brakeLever.hingeMin = 10f;
            brakeLever.hingeMax = 55f;

            // In-cart track-switch lever (toggles which line this cart is riding)
            var switchRoot = new GameObject("SwitchLever").transform;
            switchRoot.SetParent(transform, false);
            switchRoot.localPosition = new Vector3(-0.45f, 0.5f, -0.8f);
            MakePrimitive(PrimitiveType.Cube, "SwitchBase", switchRoot,
                Vector3.zero, Quaternion.identity, new Vector3(0.14f, 0.2f, 0.14f), trimColor);
            var switchHandle = MakePrimitive(PrimitiveType.Cube, "SwitchHandle", switchRoot,
                new Vector3(0f, 0.3f, 0f), Quaternion.identity, new Vector3(0.1f, 0.5f, 0.1f), new Color(0.2f, 0.55f, 0.85f));
            MakePrimitive(PrimitiveType.Sphere, "SwitchKnob", switchHandle.transform,
                new Vector3(0f, 0.55f, 0f), Quaternion.identity, new Vector3(1.6f, 1.6f, 1.6f), new Color(0.3f, 0.8f, 1f));
            var switchTrigGo = new GameObject("SwitchTrigger");
            switchTrigGo.transform.SetParent(switchHandle.transform, false);
            switchTrigGo.transform.localPosition = new Vector3(0f, 0.3f, 0f);
            var switchBc = switchTrigGo.AddComponent<BoxCollider>();
            switchBc.isTrigger = true;
            switchBc.size = new Vector3(0.3f, 0.6f, 0.3f);
            switchLever = switchTrigGo.AddComponent<MinecartLever>();
            switchLever.cart = this;
            switchLever.kind = MinecartLever.Kind.Switch;
            switchLever.hinge = switchHandle.transform;
            switchLever.hingeMin = -32f;
            switchLever.hingeMax = 32f;

            // Direction/station sign floating above the cart
            var signGo = new GameObject("Sign");
            signGo.transform.SetParent(transform, false);
            signGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            signLabel = signGo.AddComponent<TextMeshPro>();
            signLabel.fontSize = 1.1f;
            signLabel.alignment = TextAlignmentOptions.Center;
            signLabel.fontStyle = FontStyles.Bold;
            signLabel.color = new Color(1f, 0.85f, 0.2f);
            signLabel.textWrappingMode = TextWrappingModes.NoWrap;
            signLabel.text = "MINECART";
        }

        private static GameObject MakePrimitive(PrimitiveType type, string name, Transform parent,
            Vector3 localPos, Quaternion localRot, Vector3 localScale, Color color, bool keepCollider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (!keepCollider)
            {
                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                var mat = new Material(r.sharedMaterial != null ? r.sharedMaterial.shader : Shader.Find("Standard"));
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
                mat.color = color;
                r.sharedMaterial = mat;
            }
            return go;
        }
    }
}
