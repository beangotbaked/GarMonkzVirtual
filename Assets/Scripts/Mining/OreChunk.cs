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
        private int[] heldLayers;
        private float idleSince;

        public ChunkType Type => type;
        /// <summary>Cave zone (1-6) this chunk was harvested in. 0 = harvested outside the six mine zones.
        /// Set by the mining node that spawned the chunk; drives the sold-ore quota for the Kraken Key.</summary>
        public int HarvestZone { get; private set; }

        /// <summary>Called by OreNode (or any other harvester) right after spawning the chunk.</summary>
        public void SetHarvestZone(int zone) => HarvestZone = Mathf.Clamp(zone, 0, 6);

        public GorillaHand Holder { get; private set; }
        public bool IsHeld => Holder != null;
        public bool IsConsumed { get; private set; }
        /// <summary>True while something (e.g. the companion drone) is pulling it in; it can't be grabbed then.</summary>
        public bool IsAbsorbing { get; private set; }
        public bool CanGrab => !IsConsumed && !IsAbsorbing;
        /// <summary>The chunk's true world size (captured at spawn). Shrink effects (backpack, drone) scale relative to this.</summary>
        public Vector3 BaseWorldScale { get; private set; } = Vector3.one;

        /// <summary>Freezes the chunk (kinematic, no colliders) so it can be animated into a container before Consume().</summary>
        public void BeginAbsorb()
        {
            if (Holder != null) { Holder.ForgetHeld(this); Holder = null; transform.SetParent(null, true); }
            HeldItemLayers.Restore(colliders, ref heldLayers);
            IsAbsorbing = true;
            body.isKinematic = true;
            foreach (var c in colliders) c.enabled = false;
        }

        /// <summary>Undoes <see cref="BeginAbsorb"/> (the container turned out to be full): the chunk drops again.</summary>
        public void CancelAbsorb()
        {
            if (!IsAbsorbing || IsConsumed) return;
            IsAbsorbing = false;
            foreach (var c in colliders) if (c != null) c.enabled = true;
            body.isKinematic = false;
            idleSince = Time.time;
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            colliders = GetComponentsInChildren<Collider>();
            idleSince = Time.time;
            BaseWorldScale = transform.lossyScale;
            IgnoreLocalPlayerBody();
        }

        private void Update()
        {
            bool expired = !IsHeld && despawnSeconds > 0f && Time.time - idleSince > despawnSeconds;
            float y = transform.position.y;
            // fell below the mines, or off an outdoor area into the empty void between the worlds
            if (expired || y < WorldLayout.MinesOffsetY - 200f || WorldLayout.InVoid(y, -200f))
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
            HeldItemLayers.Hold(colliders, ref heldLayers);
        }

        public void Release(Vector3 velocity)
        {
            if (!IsHeld)
            {
                return;
            }

            Holder = null;
            transform.SetParent(null, true);
            HeldItemLayers.Restore(colliders, ref heldLayers);
            body.isKinematic = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.linearVelocity = velocity;
            idleSince = Time.time;
        }

        /// <summary>Removes the chunk after it was stored or sold.</summary>
        /// <summary>Never despawn this chunk (e.g. it was taken back out of the Storage Locker).</summary>
        public void KeepForever() => despawnSeconds = 0f;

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
