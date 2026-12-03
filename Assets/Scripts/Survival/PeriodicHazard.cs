namespace GarMonkz.Survival
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Bubbling magma pool / void spikes: while the local player touches its trigger it deals damage every tick
    /// and knocks the rig back slightly (away from the hazard and a little upward).
    ///
    /// <para>
    /// Embedding: on Start, if <see cref="embedIntoFloor"/> is on, the hazard raycasts down from its own origin
    /// until it meets solid rock and sinks the entire GameObject so the pool / lava rectangle emerges cleanly out
    /// of the floor rather than hovering a few centimetres above it with a visible gap. The ray ignores the
    /// hazard's own colliders and anything on an ignore layer, so it never snaps onto a sibling trap sitting on
    /// the same shelf. A manual <see cref="sinkDepth"/> floor is also applied so authored magma rectangles that
    /// were originally placed flush with the surface still bury their bases in the rock.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class PeriodicHazard : MonoBehaviour
    {
        [SerializeField] private string hazardName = "Magma Pool";
        [SerializeField] private float damagePerTick = 12f;
        [SerializeField] private float tickInterval = 0.5f;
        [Tooltip("Horizontal knockback speed (m/s) away from the hazard. Keep it slight near ledges over lava/void.")]
        [SerializeField] private float knockbackSpeed = 1.2f;
        [SerializeField] private float knockbackUp = 1.6f;

        [Header("Floor embedding")]
        [Tooltip("Sink this hazard into the rock floor on spawn so its base never floats above the surface.")]
        [SerializeField] private bool embedIntoFloor = true;
        [Tooltip("How far below the floor surface the hazard's base is buried. Raised meshes still read as emerging from the rock when they appear thin, so keep this a touch larger than the mesh is thick.")]
        [SerializeField, Range(0f, 2f)] private float sinkDepth = 0.35f;
        [Tooltip("Maximum ray length used to find the floor below the hazard. 0 = never raycast, only apply sinkDepth.")]
        [SerializeField, Range(0f, 20f)] private float floorProbeDistance = 6f;

        private readonly HashSet<Collider> inside = new HashSet<Collider>();
        private readonly List<Collider> stale = new List<Collider>();
        private float nextTick;

        public string HazardName => hazardName;
        public float DamagePerTick => damagePerTick;
        public int Ticks { get; private set; }

        private void Start() { if (embedIntoFloor) EmbedIntoFloor(); }

        /// <summary>
        /// Drops the hazard straight down until it sits with its base buried <see cref="sinkDepth"/> below the
        /// nearest static floor. If no floor is found, falls back to the simple sink offset so authored scenes
        /// still look closed-up (no hollow gap between the magma rectangle and the rock).
        /// </summary>
        private void EmbedIntoFloor()
        {
            var ownColliders = GetComponentsInChildren<Collider>(true);
            Bounds visualBounds = CalculateWorldBounds(ownColliders);
            Vector3 from = new Vector3(transform.position.x, visualBounds.center.y + visualBounds.extents.y + 0.01f, transform.position.z);
            bool hit = false;
            RaycastHit bestHit = default;
            if (floorProbeDistance > 0f)
            {
                // RaycastAll + manual filter: a NonAlloc / single Raycast would snap onto this hazard's own
                // colliders first. We pick the closest hit that is NOT one of ours.
                var hits = Physics.RaycastAll(from, Vector3.down, floorProbeDistance + visualBounds.size.y + 1f, ~0, QueryTriggerInteraction.Ignore);
                float bestDist = float.PositiveInfinity;
                for (int i = 0; i < hits.Length; i++)
                {
                    var h = hits[i];
                    if (IsOwnCollider(h.collider, ownColliders)) continue;
                    if (h.distance < bestDist) { bestDist = h.distance; bestHit = h; hit = true; }
                }
            }
            if (hit)
            {
                float desiredBottomY = bestHit.point.y - sinkDepth;
                float currentBottomY = visualBounds.center.y - visualBounds.extents.y;
                float delta = desiredBottomY - currentBottomY;
                transform.position += new Vector3(0f, delta, 0f);
            }
            else if (sinkDepth > 0f)
            {
                transform.position += new Vector3(0f, -sinkDepth, 0f);
            }
        }

        private static bool IsOwnCollider(Collider c, Collider[] own)
        {
            for (int i = 0; i < own.Length; i++) if (own[i] == c) return true;
            return false;
        }

        private static Bounds CalculateWorldBounds(Collider[] cols)
        {
            if (cols == null || cols.Length == 0) return new Bounds(Vector3.zero, Vector3.one);
            var b = cols[0].bounds;
            for (int i = 1; i < cols.Length; i++) b.Encapsulate(cols[i].bounds);
            return b;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!LocalPlayerUtil.IsLocalPlayer(other)) return;
            if (inside.Count == 0) nextTick = Mathf.Min(nextTick, Time.time); // first contact hurts right away
            inside.Add(other);
        }

        private void OnTriggerExit(Collider other) { inside.Remove(other); }

        private void Update()
        {
            stale.Clear();
            foreach (var c in inside) if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) stale.Add(c);
            foreach (var c in stale) inside.Remove(c);
            if (inside.Count == 0 || Time.time < nextTick) return;

            var health = PlayerHealth.Local;
            if (health == null || health.IsDead) return;
            nextTick = Time.time + tickInterval;
            Ticks++;
            health.TakeDamage(damagePerTick);
            MiningFeedback.Play(MiningSound.Sizzle, transform.position, 0.6f);

            var player = GorillaLocomotion.Player.Instance;
            if (player != null)
            {
                var away = Vector3.ProjectOnPlane(player.headCollider.transform.position - transform.position, Vector3.up);
                if (away.sqrMagnitude < 0.0001f) away = -transform.forward;
                GorillaImpulse.Apply(away.normalized * knockbackSpeed + Vector3.up * knockbackUp, 0.1f);
            }
        }
    }
}
