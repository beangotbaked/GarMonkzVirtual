namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// Builds the Kraken's Maw boss arena procedurally inside the deepest Kraken Caves chamber.
    /// Overlays the base cavern with a multi-tiered climbing-pillar layout, radial rock bridges,
    /// an abyssal trench ring (the Kraken rises out of it) and clusters of abyssal crystal nodes,
    /// then drops a <see cref="HeartOfTheKraken"/> altar in the dead centre and spawns an
    /// <see cref="AbyssalKrakenBoss"/> root hidden under the trench.
    ///
    /// KrakenCavesGenerator calls <see cref="BuildInZone"/> once it has finished generating the
    /// four kraken chambers so the arena sits on top of the authored Kraken's Maw layout rather
    /// than replacing it.
    /// </summary>
    public class KrakenBossArena : MonoBehaviour
    {
        [Header("Arena geometry")]
        [Tooltip("Number of vertical climbing pillars arranged around the arena.")]
        [SerializeField] private int climbingPillarCount = 8;
        [Tooltip("Height of each climbing pillar (metres).")]
        [SerializeField] private float pillarHeight = 22f;
        [Tooltip("Radius of the ring of climbing pillars from the arena centre.")]
        [SerializeField] private float pillarRingRadius = 22f;

        [Tooltip("Radial rock-bridge count (criss-cross span across the arena at mid-height).")]
        [SerializeField] private int rockBridgeCount = 5;
        [Tooltip("Rock-bridge width (metres).")]
        [SerializeField] private float rockBridgeWidth = 2.4f;

        [Tooltip("Width of the abyssal trench ring the Kraken rises out of.")]
        [SerializeField] private float trenchRingWidth = 4f;
        [Tooltip("Depth of the abyssal trench below the arena floor.")]
        [SerializeField] private float trenchDepth = 14f;

        [Tooltip("Abyssal crystal node clusters placed on ledges around the arena.")]
        [SerializeField] private int abyssalNodeClusters = 6;

        [Header("Materials (optional)")]
        [SerializeField] private Material arenaStoneMaterial;
        [SerializeField] private Material abyssalCrystalMaterial;

        [Header("Heart altar")]
        [Tooltip("The Heart of the Kraken altar prefab. If null, one is built procedurally.")]
        [SerializeField] private HeartOfTheKraken heartPrefab;

        [Header("Ore / crystal node prefab")]
        [Tooltip("Ore node spawned on the abyssal crystal clusters (ideally a Prismatic or Void variety).")]
        [SerializeField] private OreNode abyssalNodePrefab;

        private PhysicsMaterial zeroFriction;
        private Transform arenaRoot;
        private HeartOfTheKraken heart;
        private AbyssalKrakenBoss boss;

        public Vector3 ArenaCentre { get; private set; }
        public float ArenaRadius { get; private set; } = 30f;
        public HeartOfTheKraken Heart => heart;
        public AbyssalKrakenBoss Boss => boss;

        /// <summary>Called by KrakenCavesGenerator once the base chamber is built.</summary>
        public void BuildInZone(Vector3 centre, Vector3 size, PhysicsMaterial sharedZeroFriction)
        {
            ArenaCentre = centre;
            ArenaRadius = Mathf.Min(size.x, size.z) * 0.5f - 4f;
            zeroFriction = sharedZeroFriction;

            arenaRoot = new GameObject("KrakenBossArena").transform;
            arenaRoot.SetParent(transform, worldPositionStays: false);
            arenaRoot.position = centre;

            BuildAbyssalTrenchRing();
            BuildClimbingPillars();
            BuildRockBridges();
            BuildAbyssalCrystalClusters();
            BuildHeartAltar();
            SpawnBossRoot();
        }

        // --------------------------------------------------------- trench ring

        private void BuildAbyssalTrenchRing()
        {
            // 24 narrow trench segments arranged in a ring — walls around the trench, with the floor
            // dropped by trenchDepth. This creates a visible abyss the Kraken tentacles emerge from.
            int segments = 24;
            float outerR = ArenaRadius;
            float innerR = outerR - trenchRingWidth;
            if (innerR < 4f) innerR = outerR - 2f;

            for (int i = 0; i < segments; i++)
            {
                float a0 = (i      / (float)segments) * Mathf.PI * 2f;
                float a1 = ((i + 1)/ (float)segments) * Mathf.PI * 2f;
                float midA = (a0 + a1) * 0.5f;
                float segLen = Vector3.Distance(
                    new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * outerR,
                    new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * outerR);
                var pos = ArenaCentre + new Vector3(Mathf.Cos(midA) * innerR, -trenchDepth * 0.5f, Mathf.Sin(midA) * innerR);
                var wall = CreateCube($"TrenchWall{i}", pos, new Vector3(0.8f, trenchDepth + 2f, segLen + 0.6f));
                wall.transform.rotation = Quaternion.Euler(0f, -Mathf.Rad2Deg * midA, 0f);
            }

            // Outer rim catwalk — a thin ring players can walk/climb around while fighting the boss.
            for (int i = 0; i < segments; i++)
            {
                float midA = ((i + 0.5f) / segments) * Mathf.PI * 2f;
                float segLen = (Mathf.PI * 2f * outerR) / segments;
                var pos = ArenaCentre + new Vector3(Mathf.Cos(midA), 0.1f, Mathf.Sin(midA)) * outerR;
                var rim = CreateCube($"RimCatwalk{i}", pos, new Vector3(1.6f, 0.4f, segLen + 0.3f));
                rim.transform.rotation = Quaternion.Euler(0f, -Mathf.Rad2Deg * midA, 0f);
            }
        }

        // --------------------------------------------------------- climbing pillars

        private void BuildClimbingPillars()
        {
            for (int i = 0; i < climbingPillarCount; i++)
            {
                float a = (i / (float)climbingPillarCount) * Mathf.PI * 2f;
                var basePos = ArenaCentre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * pillarRingRadius;

                // Trunk — 3 stacked cubes with a slight taper so the pillar reads as organic rock.
                for (int s = 0; s < 3; s++)
                {
                    float t = s / 3f;
                    float y = basePos.y + pillarHeight * (t + 0.5f / 3f);
                    float thickness = Mathf.Lerp(2.4f, 1.1f, t);
                    CreateCube($"Pillar{i}_Seg{s}", new Vector3(basePos.x, y, basePos.z),
                        new Vector3(thickness, pillarHeight / 3f + 0.4f, thickness));
                }

                // Three climb-grip ledges per pillar — players can wall-fling / vertical-run them.
                for (int g = 1; g <= 3; g++)
                {
                    float gy = basePos.y + pillarHeight * (g / 4f);
                    float ga = a + 0.35f * g;
                    var gpos = new Vector3(
                        basePos.x + Mathf.Cos(ga) * 1.6f,
                        gy,
                        basePos.z + Mathf.Sin(ga) * 1.6f);
                    CreateCube($"Pillar{i}_Grip{g}", gpos, new Vector3(2.2f, 0.4f, 1.4f));
                }
            }
        }

        // --------------------------------------------------------- radial rock bridges

        private void BuildRockBridges()
        {
            float midY = pillarHeight * 0.5f;
            for (int b = 0; b < rockBridgeCount; b++)
            {
                float a = (b / (float)rockBridgeCount) * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                int segments = 6;
                for (int s = 0; s < segments; s++)
                {
                    float t = s / (float)(segments - 1);
                    float rad = Mathf.Lerp(-ArenaRadius + 2f, ArenaRadius - 2f, t);
                    float arcY = Mathf.Sin(t * Mathf.PI) * 2.5f;
                    var pos = ArenaCentre + dir * rad + Vector3.up * (midY + arcY);
                    var seg = CreateCube($"Bridge{b}_{s}", pos,
                        new Vector3(rockBridgeWidth, 0.6f, ArenaRadius * 2f / segments + 0.4f));
                    seg.transform.rotation = Quaternion.Euler(0f, -Mathf.Rad2Deg * a, 0f);
                }
            }
        }

        // --------------------------------------------------------- abyssal crystal clusters

        private void BuildAbyssalCrystalClusters()
        {
            var rng = new System.Random(917);
            for (int c = 0; c < abyssalNodeClusters; c++)
            {
                float a = (c / (float)abyssalNodeClusters) * Mathf.PI * 2f + 0.13f * c;
                float r = pillarRingRadius * (0.45f + (float)rng.NextDouble() * 0.5f);
                float y = 2f + (float)rng.NextDouble() * (pillarHeight * 0.7f);
                var pos = ArenaCentre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r + Vector3.up * y;

                // Emissive capsule cluster — purely decorative light source.
                int shards = 3 + rng.Next(3);
                var clusterRoot = new GameObject($"AbyssalCluster{c}").transform;
                clusterRoot.SetParent(arenaRoot);
                clusterRoot.position = pos;

                for (int sh = 0; sh < shards; sh++)
                {
                    var shard = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    shard.name = $"AbyssalShard{sh}";
                    shard.transform.SetParent(clusterRoot);
                    shard.transform.localPosition = new Vector3(
                        ((float)rng.NextDouble() - 0.5f) * 1.2f,
                        ((float)rng.NextDouble() - 0.5f) * 0.6f,
                        ((float)rng.NextDouble() - 0.5f) * 1.2f);
                    shard.transform.localRotation = Quaternion.Euler(
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 360f);
                    shard.transform.localScale = new Vector3(0.45f, 1.0f + (float)rng.NextDouble() * 0.6f, 0.45f);
                    if (abyssalCrystalMaterial != null)
                        shard.GetComponent<Renderer>().sharedMaterial = abyssalCrystalMaterial;
                    ApplyZeroFriction(shard);
                }

                var lightGo = new GameObject("ClusterLight");
                lightGo.transform.SetParent(clusterRoot, false);
                var light = lightGo.AddComponent<Light>();
                light.type      = LightType.Point;
                light.color     = new Color(0.9f, 0.3f, 0.8f);
                light.intensity = 2.2f;
                light.range     = 14f;
                light.shadows   = LightShadows.None;

                // Mineable ore node attached to the cluster so fighters can harvest between phases.
                if (abyssalNodePrefab != null)
                {
                    var node = Instantiate(abyssalNodePrefab, pos, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
                    node.transform.SetParent(arenaRoot);
                }
            }
        }

        // --------------------------------------------------------- Heart altar

        private void BuildHeartAltar()
        {
            if (heartPrefab != null)
            {
                heart = Instantiate(heartPrefab, ArenaCentre, Quaternion.identity);
                heart.transform.SetParent(arenaRoot, worldPositionStays: true);
            }
            else
            {
                var go = new GameObject("HeartOfTheKraken");
                go.transform.SetParent(arenaRoot, worldPositionStays: false);
                go.transform.localPosition = Vector3.zero;
                heart = go.AddComponent<HeartOfTheKraken>();
                heart.BuildProceduralVisual(abyssalCrystalMaterial);
            }

            heart.SetArena(this);
        }

        // --------------------------------------------------------- boss root

        private void SpawnBossRoot()
        {
            var bossGo = new GameObject("AbyssalKrakenBoss");
            bossGo.transform.SetParent(arenaRoot, worldPositionStays: false);
            bossGo.transform.localPosition = new Vector3(0f, -trenchDepth * 0.7f, 0f);
            boss = bossGo.AddComponent<AbyssalKrakenBoss>();
            boss.Initialize(this, arenaStoneMaterial, abyssalCrystalMaterial);
            boss.SetSlumbering(true);
        }

        // --------------------------------------------------------- helpers

        private GameObject CreateCube(string n, Vector3 pos, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = n;
            go.transform.SetParent(arenaRoot);
            go.transform.position = pos;
            go.transform.localScale = size;
            if (arenaStoneMaterial != null) go.GetComponent<Renderer>().sharedMaterial = arenaStoneMaterial;
            ApplyZeroFriction(go);
            return go;
        }

        private void ApplyZeroFriction(GameObject go)
        {
            if (zeroFriction == null) return;
            var col = go.GetComponent<Collider>();
            if (col != null) col.sharedMaterial = zeroFriction;
        }

        /// <summary>Called by the boss on victory — showers the arena in high-tier chunks.</summary>
        public IEnumerable<Vector3> GetLootSpawnPoints(int count)
        {
            var rng = new System.Random(2601);
            var list = new List<Vector3>(count);
            for (int i = 0; i < count; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float r = (float)rng.NextDouble() * (ArenaRadius - 3f);
                list.Add(ArenaCentre + new Vector3(Mathf.Cos(a) * r, 2.5f + (float)rng.NextDouble() * 4f, Mathf.Sin(a) * r));
            }
            return list;
        }
    }
}
