namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// Procedurally assembles the Kraken Caves extension behind the KrakenCavesDoor.
    /// Attach to a persistent GameObject in Zone 6 and assign the prefab references.
    ///
    /// Also exposes <see cref="IsInsideKrakenCaves"/> (a static bool set by the trigger
    /// collider on this GameObject) used by NightVisionEffect to keep the cave pitch-black.
    ///
    /// Cave geometry (walls, floor, ceiling) is built from scaled Unity Cube primitives so it
    /// runs without art assets. Replace with authored meshes when available via inspector fields.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class KrakenCavesGenerator : MonoBehaviour
    {
        [Header("Bounds")]
        [Tooltip("Local-space origin of the cave tunnel relative to this GameObject.")]
        [SerializeField] private Vector3 caveLocalOrigin = new Vector3(0f, 0f, 5f);
        [SerializeField] private Vector3 caveDimensions  = new Vector3(14f, 7f, 60f);

        [Header("Ore prefabs")]
        [Tooltip("High-tier node placed throughout the cave (e.g. Void or Prismatic).")]
        [SerializeField] private OreNode krakenNodePrefab;
        [Tooltip("Second node variety (e.g. Rift). Can be the same as krakenNodePrefab.")]
        [SerializeField] private OreNode abyssalNodePrefab;
        [Tooltip("Hazard zone trigger prefab (e.g. DamageZone or PeriodicHazard).")]
        [SerializeField] private GameObject hazardPrefab;

        [Header("Counts")]
        [SerializeField] private int krakenNodeCount  = 8;
        [SerializeField] private int abyssalNodeCount = 4;
        [SerializeField] private int hazardCount      = 3;
        [SerializeField] private int caveSeed         = 42;

        [Header("Geometry")]
        [Tooltip("Enable runtime generation of placeholder geometry.")]
        [SerializeField] private bool buildPlaceholderGeometry = true;
        [SerializeField] private Material caveWallMaterial;

        [Header("Atmosphere")]
        [Tooltip("CaveAtmosphereTrigger placed at the cave entrance to push zone-7 atmosphere.")]
        [SerializeField] private CaveAtmosphereTrigger atmosphereTriggerPrefab;

        // ---- static presence flag ----

        /// <summary>True when the local player is inside the Kraken Caves volume.</summary>
        public static bool IsInsideKrakenCaves { get; private set; }

        private BoxCollider presenceTrigger;

        // ---- Unity lifecycle ----

        private void Awake()
        {
            presenceTrigger           = GetComponent<BoxCollider>();
            presenceTrigger.isTrigger = true;
            presenceTrigger.center    = caveLocalOrigin + new Vector3(0f, caveDimensions.y * 0.5f, caveDimensions.z * 0.5f);
            presenceTrigger.size      = caveDimensions;
        }

        private void Start()
        {
            var rng = new System.Random(caveSeed);
            GenerateCave(rng);
        }

        private void OnDestroy()
        {
            IsInsideKrakenCaves = false;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (LocalPlayerUtil.IsLocalPlayer(other)) IsInsideKrakenCaves = true;
        }

        private void OnTriggerExit(Collider other)
        {
            if (LocalPlayerUtil.IsLocalPlayer(other)) IsInsideKrakenCaves = false;
        }

        // ---- generation ----

        private void GenerateCave(System.Random rng)
        {
            Vector3 worldOrigin = transform.TransformPoint(caveLocalOrigin);

            if (buildPlaceholderGeometry)
                BuildWalls(worldOrigin);

            PlaceAtmosphereTrigger(worldOrigin);
            PlaceNodes(worldOrigin, rng);
            PlaceHazards(worldOrigin, rng);
        }

        private void BuildWalls(Vector3 origin)
        {
            float w = caveDimensions.x, h = caveDimensions.y, d = caveDimensions.z;
            float t = 1f; // wall thickness

            // Floor, ceiling, left, right, back
            CreateWall("Floor",   origin + new Vector3(0f, -t * 0.5f, d * 0.5f), new Vector3(w, t, d));
            CreateWall("Ceiling", origin + new Vector3(0f, h + t * 0.5f, d * 0.5f), new Vector3(w, t, d));
            CreateWall("WallL",   origin + new Vector3(-w * 0.5f - t * 0.5f, h * 0.5f, d * 0.5f), new Vector3(t, h + 2f, d));
            CreateWall("WallR",   origin + new Vector3( w * 0.5f + t * 0.5f, h * 0.5f, d * 0.5f), new Vector3(t, h + 2f, d));
            CreateWall("BackWall",origin + new Vector3(0f, h * 0.5f, d + t * 0.5f), new Vector3(w + 2f, h + 2f, t));
        }

        private void CreateWall(string wallName, Vector3 worldPos, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "KrakenCave_" + wallName;
            go.transform.SetParent(transform);
            go.transform.position = worldPos;
            go.transform.localScale = size;
            if (caveWallMaterial != null)
                go.GetComponent<Renderer>().sharedMaterial = caveWallMaterial;
        }

        private void PlaceAtmosphereTrigger(Vector3 origin)
        {
            if (atmosphereTriggerPrefab == null) return;
            var t = Instantiate(atmosphereTriggerPrefab, origin + new Vector3(0f, 0f, -1f), Quaternion.identity);
            t.transform.SetParent(transform);
        }

        private void PlaceNodes(Vector3 origin, System.Random rng)
        {
            float w = caveDimensions.x, h = caveDimensions.y, d = caveDimensions.z;

            if (krakenNodePrefab != null)
            {
                for (int i = 0; i < krakenNodeCount; i++)
                {
                    var pos = origin + new Vector3(
                        (float)(rng.NextDouble() - 0.5) * (w - 2f),
                        0f,
                        2f + (float)rng.NextDouble() * (d - 4f));
                    var node = Instantiate(krakenNodePrefab, pos, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
                    node.transform.SetParent(transform);
                }
            }

            if (abyssalNodePrefab != null && abyssalNodePrefab != krakenNodePrefab)
            {
                for (int i = 0; i < abyssalNodeCount; i++)
                {
                    var pos = origin + new Vector3(
                        (float)(rng.NextDouble() - 0.5) * (w - 2f),
                        0f,
                        2f + (float)rng.NextDouble() * (d - 4f));
                    var node = Instantiate(abyssalNodePrefab, pos, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
                    node.transform.SetParent(transform);
                }
            }
        }

        private void PlaceHazards(Vector3 origin, System.Random rng)
        {
            if (hazardPrefab == null) return;
            float w = caveDimensions.x, d = caveDimensions.z;
            for (int i = 0; i < hazardCount; i++)
            {
                var pos = origin + new Vector3(
                    (float)(rng.NextDouble() - 0.5) * (w - 3f),
                    0f,
                    5f + (float)rng.NextDouble() * (d - 10f));
                var hz = Instantiate(hazardPrefab, pos, Quaternion.identity);
                hz.transform.SetParent(transform);
            }
        }
    }
}
