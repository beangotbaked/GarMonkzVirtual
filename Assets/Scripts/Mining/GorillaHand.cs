namespace GarMonkz.Mining
{
    using UnityEngine;
    using UnityEngine.InputSystem;

    /// <summary>
    /// Goes on a Gorilla Locomotion hand follower. Gives the hand a small trigger (for buttons and the sell bin),
    /// grip-to-grab for OreChunks (release to drop / throw with hand velocity) and haptic pulses for that controller.
    /// </summary>
    [RequireComponent(typeof(SphereCollider))]
    [RequireComponent(typeof(Rigidbody))]
    public class GorillaHand : MonoBehaviour
    {
        private const int VelocitySamples = 5;

        [SerializeField] private bool isRightHand;

        [Header("Grab")]
        [Tooltip("World-space radius around the hand that picks up chunks.")]
        [SerializeField] private float grabRadius = 0.12f;
        [SerializeField, Range(0f, 1f)] private float gripPressThreshold = 0.55f;
        [SerializeField, Range(0f, 1f)] private float gripReleaseThreshold = 0.35f;
        [SerializeField] private float throwMultiplier = 1.2f;

        private readonly Collider[] overlapBuffer = new Collider[16];
        private readonly Vector3[] velocityHistory = new Vector3[VelocitySamples];
        private int velocityIndex;
        private Vector3 lastPosition;
        private InputAction gripAction;
        private bool gripping;

        public bool IsRightHand => isRightHand;
        public Transform HoldPoint => transform;

        /// <summary>The tracked controller (hand followers only carry a position, the controller has the wrist rotation).</summary>
        public Transform Controller
        {
            get
            {
                var p = GorillaLocomotion.Player.Instance;
                if (p == null) return null;
                return isRightHand ? p.rightHandTransform : p.leftHandTransform;
            }
        }
        private IHandGrabbable held;

        /// <summary>Whatever this hand is holding (chunk, dynamite, drone core...). Destroyed items count as nothing.</summary>
        public IHandGrabbable Held
        {
            get { if (held is Object o && o == null) held = null; return held; }
            private set => held = value;
        }

        /// <summary>The held item if it's an ore/crystal chunk, otherwise null.</summary>
        public OreChunk HeldChunk => Held as OreChunk;

        private void Reset()
        {
            GetComponent<SphereCollider>().isTrigger = true;
            var rb = GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        private void Awake()
        {
            string hand = isRightHand ? "RightHand" : "LeftHand";
            gripAction = new InputAction(hand + " Grip", InputActionType.Value, expectedControlType: "Axis");
            gripAction.AddBinding("<XRController>{" + hand + "}/grip");
            gripAction.AddBinding("<XRController>{" + hand + "}/gripPressed");
        }

        private void OnEnable()
        {
            gripAction.Enable();
            lastPosition = transform.position;
        }

        private void OnDisable()
        {
            gripAction.Disable();
            // Unity refuses to reparent while this hierarchy is being deactivated (leaving Play mode, unloading the
            // scene) - then only forget the item. A plain component disable still drops it normally.
            if (gameObject.activeInHierarchy) ReleaseHeld();
            else Held = null;
        }

        private void OnDestroy()
        {
            gripAction.Dispose();
        }

        private void Update()
        {
            if (Time.deltaTime > 0f)
            {
                velocityHistory[velocityIndex] = (transform.position - lastPosition) / Time.deltaTime;
                velocityIndex = (velocityIndex + 1) % VelocitySamples;
            }
            lastPosition = transform.position;

            float grip = gripAction.ReadValue<float>();
            if (!gripping && grip >= gripPressThreshold)
            {
                gripping = true;
                // A held tool (pickaxe) stays in the hand between squeezes: the next squeeze drops it.
                if (Held is IStickyGrabbable) ReleaseHeld();
                else GrabNearest();
            }
            else if (gripping && grip <= gripReleaseThreshold)
            {
                gripping = false;
                if (!(Held is IStickyGrabbable)) ReleaseHeld();
            }
        }

        /// <summary>Picks up the closest grabbable item (chunk, dynamite, drone core...) within grab radius. Returns true if one was grabbed.</summary>
        public bool GrabNearest()
        {
            if (Held != null)
            {
                return false;
            }

            int count = Physics.OverlapSphereNonAlloc(transform.position, grabRadius, overlapBuffer, Physics.AllLayers, QueryTriggerInteraction.Collide);
            IHandGrabbable best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var item = overlapBuffer[i].GetComponentInParent<IHandGrabbable>();
                if (item == null || !item.CanGrab)
                {
                    continue;
                }

                float d = (item.transform.position - transform.position).sqrMagnitude;
                if (d < bestDistance)
                {
                    best = item;
                    bestDistance = d;
                }
            }

            if (best == null)
            {
                return false;
            }

            // Record it first: an item may let go of itself inside Grab() (e.g. the drone core boots and is destroyed).
            Held = best;
            best.Grab(this);
            Pulse(0.25f, 0.04f);
            return true;
        }

        public void ReleaseHeld()
        {
            if (Held == null)
            {
                return;
            }

            var item = Held;
            Held = null;
            item.Release(AverageVelocity() * throwMultiplier);
        }

        /// <summary>Hand velocity (smoothed over the last few frames).</summary>
        public Vector3 Velocity => AverageVelocity();

        public void Pulse(float amplitude, float duration)
        {
            MiningFeedback.Haptic(isRightHand, amplitude, duration);
        }

        internal void ForgetHeld(IHandGrabbable item)
        {
            if (Held == item)
            {
                Held = null;
            }
        }

        private Vector3 AverageVelocity()
        {
            var sum = Vector3.zero;
            foreach (var v in velocityHistory) sum += v;
            return sum / VelocitySamples;
        }
    }
}
