namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// A physical Ore / Glowing Crystal chunk dropped by an OreNode. Can be held by a GorillaHand (grip),
    /// thrown, stored in the backpack, or sold at the sell bin.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class OreChunk : MonoBehaviour, IHandGrabbable
    {
        [SerializeField] private ChunkType type = ChunkType.Ore;

        [Tooltip("Seconds an untouched chunk stays in the world before despawning (0 = never).")]
        [SerializeField] private float despawnSeconds = 90f;

        private Rigidbody body;
        private Collider[] colliders;
        private float idleSince;

        public ChunkType Type => type;
        public GorillaHand Holder { get; private set; }
        public bool IsHeld => Holder != null;
        public bool IsConsumed { get; private set; }
        /// <summary>True while something (e.g. the companion drone) is pulling it in; it can't be grabbed then.</summary>
        public bool IsAbsorbing { get; private set; }
        public bool CanGrab => !IsConsumed && !IsAbsorbing;

        /// <summary>Freezes the chunk (kinematic, no colliders) so it can be animated into a container before Consume().</summary>
        public void BeginAbsorb()
        {
            if (Holder != null) { Holder.ForgetHeld(this); Holder = null; transform.SetParent(null, true); }
            IsAbsorbing = true;
            body.isKinematic = true;
            foreach (var c in colliders) c.enabled = false;
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            colliders = GetComponentsInChildren<Collider>();
            idleSince = Time.time;
            IgnoreLocalPlayerBody();
        }

        private void Update()
        {
            bool expired = !IsHeld && despawnSeconds > 0f && Time.time - idleSince > despawnSeconds;
            if (expired || transform.position.y < -200f)
            {
                Destroy(gameObject);
            }
        }

        public void Grab(GorillaHand hand)
        {
            if (IsConsumed)
            {
                return;
            }

            if (Holder != null && Holder != hand)
            {
                Holder.ForgetHeld(this);
            }

            Holder = hand;
            body.interpolation = RigidbodyInterpolation.None;
            body.isKinematic = true;
            transform.SetParent(hand.HoldPoint, true);
        }

        public void Release(Vector3 velocity)
        {
            if (!IsHeld)
            {
                return;
            }

            Holder = null;
            transform.SetParent(null, true);
            body.isKinematic = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.linearVelocity = velocity;
            idleSince = Time.time;
        }

        /// <summary>Removes the chunk after it was stored or sold.</summary>
        public void Consume()
        {
            if (IsConsumed)
            {
                return;
            }

            IsConsumed = true;
            if (Holder != null)
            {
                Holder.ForgetHeld(this);
                Holder = null;
            }

            foreach (var c in colliders)
            {
                c.enabled = false;
            }
            Destroy(gameObject);
        }

        // Thrown or held chunks must never shove the Gorilla rig's own head/body colliders.
        private void IgnoreLocalPlayerBody()
        {
            var player = GorillaLocomotion.Player.Instance != null
                ? GorillaLocomotion.Player.Instance
                : FindFirstObjectByType<GorillaLocomotion.Player>();
            if (player == null)
            {
                return;
            }

            foreach (var c in colliders)
            {
                if (player.headCollider != null) Physics.IgnoreCollision(c, player.headCollider);
                if (player.bodyCollider != null) Physics.IgnoreCollision(c, player.bodyCollider);
            }
        }
    }
}
