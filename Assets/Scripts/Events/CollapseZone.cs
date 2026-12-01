namespace GarMonkz.Events
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// Marker placed on a BoxCollider volume (a tunnel pocket or cavern) that can collapse during
    /// a Cave-In event. The CaveCollapseEventManager finds all registered zones at Start and picks
    /// one at random for a Localized collapse (or all of them for a Full-Cave collapse).
    ///
    /// Each zone can optionally expose:
    ///   - Boulder spawn points (where falling debris originates, usually at the ceiling).
    ///   - Reward spawn points (where the bonus exposed high-tier ore appears after the dust).
    ///   - Safe alcove markers (visualised in-editor; no runtime effect, just for designers).
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class CollapseZone : MonoBehaviour
    {
        private static readonly List<CollapseZone> all = new List<CollapseZone>();
        public static IReadOnlyList<CollapseZone> All => all;

        [Tooltip("Human-readable name used in event announcements (\"Zone 4 · Deep Pocket\" etc.).")]
        [SerializeField] private string zoneName = "Deep Tunnel";

        [Tooltip("Zone number (1-6, or 7 for Kraken Caves). Rarer events weight toward deeper zones.")]
        [SerializeField, Range(1, 7)] private int depthTier = 4;

        [Tooltip("Whether this zone belongs to the Kraken Caves (never affected by shallow collapses).")]
        [SerializeField] private bool isKrakenCaves;

        [Header("Spawns")]
        [Tooltip("Points above the zone where boulders spawn and fall. If empty, boulders rain from the collider's top face.")]
        [SerializeField] private Transform[] boulderSpawns;

        [Tooltip("Where bonus high-tier chunks appear after the dust settles. If empty, they appear in the zone's horizontal centre on the floor.")]
        [SerializeField] private Transform[] rewardSpawns;

        [Header("Weighting")]
        [Tooltip("Relative chance this zone is picked for a Localized collapse (higher = more frequent).")]
        [SerializeField, Min(0f)] private float selectionWeight = 1f;

        public string ZoneName => zoneName;
        public int DepthTier => depthTier;
        public bool IsKrakenCaves => isKrakenCaves;
        public float SelectionWeight => selectionWeight;
        public Transform[] BoulderSpawns => boulderSpawns;
        public Transform[] RewardSpawns => rewardSpawns;

        private BoxCollider box;
        public Bounds WorldBounds
        {
            get
            {
                if (box == null) box = GetComponent<BoxCollider>();
                var worldCenter = box.transform.TransformPoint(box.center);
                var worldSize = Vector3.Scale(box.size, box.transform.lossyScale);
                return new Bounds(worldCenter, worldSize);
            }
        }

        private void Awake()
        {
            box = GetComponent<BoxCollider>();
            box.isTrigger = true;
        }

        private void OnEnable()
        {
            if (!all.Contains(this)) all.Add(this);
        }

        private void OnDisable()
        {
            all.Remove(this);
        }

        public Vector3 RandomCeilingPoint(System.Random rng)
        {
            if (boulderSpawns != null && boulderSpawns.Length > 0)
            {
                var t = boulderSpawns[rng.Next(boulderSpawns.Length)];
                if (t != null) return t.position;
            }
            var b = WorldBounds;
            return new Vector3(
                b.min.x + (float)rng.NextDouble() * b.size.x,
                b.max.y,
                b.min.z + (float)rng.NextDouble() * b.size.z);
        }

        public Vector3 RandomFloorPoint(System.Random rng)
        {
            if (rewardSpawns != null && rewardSpawns.Length > 0)
            {
                var t = rewardSpawns[rng.Next(rewardSpawns.Length)];
                if (t != null) return t.position;
            }
            var b = WorldBounds;
            return new Vector3(
                b.min.x + (float)rng.NextDouble() * b.size.x,
                b.min.y + 0.1f,
                b.min.z + (float)rng.NextDouble() * b.size.z);
        }

        public bool Contains(Vector3 worldPoint) => WorldBounds.Contains(worldPoint);

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            var b = GetComponent<BoxCollider>();
            if (b == null) return;
            Gizmos.color = isKrakenCaves ? new Color(1f, 0.3f, 0.1f, 0.3f) : new Color(1f, 0.7f, 0.2f, 0.3f);
            Gizmos.matrix = b.transform.localToWorldMatrix;
            Gizmos.DrawCube(b.center, b.size);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(b.center, b.size);
        }
#endif
    }
}
