namespace GarMonkz.Survival
{
    using UnityEngine;

    /// <summary>
    /// Drop one of these on a Transform anywhere in a deep mine zone (Zone 4, 5 or 6) — its serialized
    /// <see cref="bounds"/> describes the cuboid region of the zone the traps should fill, and on Start it uses
    /// <see cref="DeepZoneTrapFactory.ScatterInBounds"/> to procedurally place spinning spike logs, crystal saws
    /// and magma pistons inside that region. The factory ground-snaps every trap via raycast so pistons emerge
    /// straight out of the rock floor (no visible gap) and saws stand on a solid shelf instead of floating.
    ///
    /// Seed and count are inspector-tunable so a scene can lay out several non-overlapping scatters (one per
    /// chamber) without any two of them randomising to the exact same points.
    /// </summary>
    [DisallowMultipleComponent]
    public class DeepZoneTrapScatter : MonoBehaviour
    {
        [Tooltip("World-space size of the cuboid the traps scatter inside. Centered on this transform.")]
        [SerializeField] private Vector3 bounds = new Vector3(30f, 10f, 30f);
        [SerializeField, Range(0, 24)] private int trapCount = 6;
        [SerializeField] private int seed = 1337;
        [SerializeField, Range(1f, 10f)] private float minSpacing = 4f;
        [Tooltip("Delay (seconds) before scattering so the zone's floor meshes have finished spawning. 0 = scatter on Start().")]
        [SerializeField, Range(0f, 5f)] private float startDelay = 0.25f;

        public int SpawnedCount { get; private set; }

        private void Start()
        {
            if (startDelay <= 0f) Scatter();
            else Invoke(nameof(Scatter), startDelay);
        }

        /// <summary>Clears any previously scattered children and builds a fresh set.</summary>
        public void Scatter()
        {
            // Remove any previously scattered children so re-calling in editor / at runtime is idempotent.
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i);
                if (child != null && child.name.StartsWith("DeepZoneTrap_"))
                {
                    if (Application.isPlaying) Destroy(child.gameObject); else DestroyImmediate(child.gameObject);
                }
            }
            var rng = new System.Random(seed);
            SpawnedCount = DeepZoneTrapFactory.ScatterInBounds(transform.position, bounds, trapCount, rng, transform, minSpacing);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.4f, 0.2f, 0.35f);
            Gizmos.DrawWireCube(transform.position, bounds);
        }
    }
}
