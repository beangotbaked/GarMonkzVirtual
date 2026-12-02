namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using GarMonkz.Survival;
    using UnityEngine;

    /// <summary>
    /// Procedurally assembles the massive, sprawling Kraken Caves extension behind the Zone 6
    /// KrakenCavesDoor. Attach to a persistent GameObject in Zone 6 and (optionally) assign the
    /// prefab references for high-tier ore, atmosphere triggers and hazards.
    ///
    /// Also exposes <see cref="IsInsideKrakenCaves"/> (a static bool set by the trigger collider
    /// on this GameObject) which NightVisionEffect and other systems can read to behave
    /// differently in the Kraken Caves.
    ///
    /// Scale
    ///   The caves span four very large multi-tier chambers connected by vertical shafts and
    ///   natural rock bridges — see <see cref="KrakenZone"/> below. Overall length is ~360 units
    ///   straight out from the door, roughly 80 units wide at the biggest cavern and up to 55
    ///   units tall at the vertical climbing shafts.
    ///
    /// Zone atmosphere
    ///   Each chamber auto-spawns a CaveAtmosphereTrigger with the matching zoneNumber (7-10).
    ///   Zones 7-8 are clear-visibility bioluminescent chambers; zones 9-10 return progressively
    ///   to pitch-black fog. CaveAtmosphereController handles the fog/ambient blend.
    ///
    /// Physics / locomotion
    ///   Every wall, floor, bridge, pillar, stalactite/mite, rib, ruined scaffold and bone chunk
    ///   is built from scaled Unity primitives (Cube / Sphere / Capsule / Cylinder) with real
    ///   colliders on the default Gorilla Tag walkable/climbable layer, and a zero-friction
    ///   PhysicsMaterial shared across every piece so locomotion feels smooth and never sticky.
    ///   Ore/crystal nodes are snapped cleanly onto those surfaces via Physics.Raycast.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class KrakenCavesGenerator : MonoBehaviour
    {
        // -------------------------------------------------------------- inspector fields

        [Header("Bounds (overall presence trigger)")]
        [Tooltip("Local-space origin of the cave network relative to this GameObject.")]
        [SerializeField] private Vector3 caveLocalOrigin = new Vector3(0f, 0f, 5f);
        [Tooltip("Total footprint of the Kraken Caves (used for the overall IsInsideKrakenCaves trigger).")]
        [SerializeField] private Vector3 caveDimensions  = new Vector3(90f, 60f, 380f);

        [Header("Ore prefabs")]
        [Tooltip("Primary high-tier node (e.g. Void or Prismatic) — densely placed in all four zones.")]
        [SerializeField] private OreNode krakenNodePrefab;
        [Tooltip("Rare abyssal variety (e.g. Rift) — scarcer, concentrated in the deeper zones.")]
        [SerializeField] private OreNode abyssalNodePrefab;
        [Tooltip("Hazard zone trigger prefab (e.g. DamageZone or PeriodicHazard).")]
        [SerializeField] private GameObject hazardPrefab;

        [Header("Counts (per Kraken zone, inspector-tunable)")]
        [SerializeField] private int krakenNodesPerZone  = 10;
        [SerializeField] private int abyssalNodesPerZone = 4;
        [SerializeField] private int hazardsPerZone      = 2;
        [SerializeField] private int caveSeed            = 42;

        [Header("Decor density (per chamber)")]
        [SerializeField] private int stalactitesPerZone     = 24;
        [SerializeField] private int stalagmitesPerZone     = 18;
        [SerializeField] private int bioCrystalsPerZone     = 16;
        [SerializeField] private int rockBridgesPerZone     = 3;
        [SerializeField] private int petrifiedRibsPerZone   = 6;
        [SerializeField] private int scaffoldsPerZone       = 3;

        [Header("Geometry")]
        [Tooltip("Enable runtime generation of placeholder geometry. Turn off if authored meshes are used.")]
        [SerializeField] private bool buildPlaceholderGeometry = true;
        [Tooltip("Material applied to rough cave walls / floors / ceilings.")]
        [SerializeField] private Material caveWallMaterial;
        [Tooltip("Material applied to petrified Kraken ribs and tentacle rock formations.")]
        [SerializeField] private Material krakenBoneMaterial;
        [Tooltip("Material applied to ruined mining scaffold planks / lantern posts.")]
        [SerializeField] private Material scaffoldMaterial;
        [Tooltip("Emissive material (optional) for bioluminescent crystal clusters.")]
        [SerializeField] private Material bioluminescentCrystalMaterial;

        [Header("Atmosphere")]
        [Tooltip("CaveAtmosphereTrigger prefab spawned once per Kraken zone with zoneNumber 7-10.")]
        [SerializeField] private CaveAtmosphereTrigger atmosphereTriggerPrefab;

        [Header("Grapple Anchor Crystals")]
        [Tooltip("Number of GrappleAnchorCrystals seeded on the ceiling of every Kraken chamber. Zero disables it.")]
        [SerializeField] private int anchorCrystalsPerZone = 8;

        [Header("Kraken Boss Arena (zone 10 / Kraken's Maw)")]
        [Tooltip("If true, overlay the deepest chamber with the Kraken boss arena (climbing pillars, " +
                 "trench ring, Heart altar and the Abyssal Kraken body) via KrakenBossArena.")]
        [SerializeField] private bool spawnBossArena = true;
        [Tooltip("Optional prefab. If null, a procedural arena is built from this component.")]
        [SerializeField] private KrakenBossArena bossArenaPrefab;

        // ---------------------------------------------------------- static presence flag

        /// <summary>True when the local player is inside any part of the Kraken Caves network.</summary>
        public static bool IsInsideKrakenCaves { get; private set; }

        // ---------------------------------------------------------- internal state

        private BoxCollider  presenceTrigger;
        private PhysicsMaterial zeroFriction;
        private Transform    worldRoot;         // shared parent of all generated geometry
        private readonly List<KrakenZone> builtZones = new List<KrakenZone>();

        /// <summary>Per-zone layout computed at generation time. Each zone is a big multi-tier chamber.</summary>
        private struct KrakenZone
        {
            public int    number;        // 7..10 (used by CaveAtmosphereTrigger)
            public string displayName;
            public Vector3 center;        // world-space centre of the chamber floor
            public Vector3 size;          // width, height, depth of the chamber interior
            public int    tierCount;     // vertical multi-tier ledge count
        }

        // ---------------------------------------------------------- Unity lifecycle

        private void Awake()
        {
            presenceTrigger           = GetComponent<BoxCollider>();
            presenceTrigger.isTrigger = true;
            presenceTrigger.center    = caveLocalOrigin + new Vector3(0f, caveDimensions.y * 0.25f, caveDimensions.z * 0.5f);
            presenceTrigger.size      = caveDimensions;

            // Zero-friction physics material shared across every cave collider.
            // Gorilla Tag-style locomotion relies on 0-friction surfaces or it feels sticky.
            zeroFriction = new PhysicsMaterial("KrakenCaves_ZeroFriction")
            {
                dynamicFriction = 0f,
                staticFriction  = 0f,
                bounciness      = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine   = PhysicsMaterialCombine.Minimum,
            };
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

        // ---------------------------------------------------------- top-level generation

        private void GenerateCave(System.Random rng)
        {
            Vector3 worldOrigin = transform.TransformPoint(caveLocalOrigin);

            // Shared parent keeps the hierarchy tidy under this component.
            var rootGo = new GameObject("KrakenCaves_Generated");
            rootGo.transform.SetParent(transform, worldPositionStays: false);
            worldRoot = rootGo.transform;

            LayoutZones(worldOrigin);

            if (buildPlaceholderGeometry)
            {
                foreach (var z in builtZones)
                {
                    BuildChamberShell(z);
                    BuildMultiTierLedges(z, rng);
                    BuildNaturalRockBridges(z, rng);
                    BuildStalactitesAndStalagmites(z, rng);
                    BuildPetrifiedKrakenRibs(z, rng);
                    BuildRuinedScaffolds(z, rng);
                    BuildBioluminescentCrystals(z, rng);
                }

                // Vertical climbing shafts between chambers.
                for (int i = 0; i + 1 < builtZones.Count; i++)
                    BuildVerticalConnector(builtZones[i], builtZones[i + 1], rng);
            }

            foreach (var z in builtZones)
            {
                PlaceAtmosphereTrigger(z);
                PlaceNodes(z, rng);
                PlaceHazards(z, rng);
                PlaceAnchorCrystals(z, rng);
            }

            // The deepest chamber (zoneNumber == 10, "Kraken's Maw") is overlaid with the boss arena.
            if (spawnBossArena)
            {
                foreach (var z in builtZones)
                {
                    if (z.number != 10) continue;
                    BuildBossArenaInZone(z);
                    break;
                }
            }
        }

        private void BuildBossArenaInZone(KrakenZone z)
        {
            KrakenBossArena arena;
            if (bossArenaPrefab != null)
            {
                arena = Instantiate(bossArenaPrefab, z.center, Quaternion.identity);
                arena.transform.SetParent(worldRoot, worldPositionStays: true);
            }
            else
            {
                var go = new GameObject($"KrakenBossArena_{z.displayName}");
                go.transform.SetParent(worldRoot, worldPositionStays: false);
                go.transform.position = z.center;
                arena = go.AddComponent<KrakenBossArena>();
            }
            arena.BuildInZone(z.center, z.size, zeroFriction);
        }

        // ---------------------------------------------------------- zone layout

        private void LayoutZones(Vector3 worldOrigin)
        {
            // Four huge multi-tier chambers placed along +Z from the door.
            // Each entry is: display name, size (w,h,d), tier count. depthStart advances by size.z + gap.
            var defs = new (string name, Vector3 size, int tiers)[]
            {
                ("Kraken Zone 1 — Sunken Trench Entry",         new Vector3(55f, 30f, 70f), 3),
                ("Kraken Zone 2 — Bioluminescent Leviathan",    new Vector3(80f, 42f, 110f), 4),
                ("Kraken Zone 3 — Shattered Coral & Bone",      new Vector3(70f, 38f, 90f), 4),
                ("Kraken Zone 4 — Abyssal Trench / Kraken's Maw", new Vector3(75f, 55f, 95f), 5),
            };

            float gap = 6f;    // connector tunnel length between chambers
            float z   = 0f;

            for (int i = 0; i < defs.Length; i++)
            {
                var (n, sz, t) = defs[i];
                var center = worldOrigin + new Vector3(0f, 0f, z + sz.z * 0.5f);
                builtZones.Add(new KrakenZone
                {
                    number      = 7 + i,
                    displayName = n,
                    center      = center,
                    size        = sz,
                    tierCount   = t,
                });
                z += sz.z + gap;
            }
        }

        // ---------------------------------------------------------- chamber shell

        private void BuildChamberShell(KrakenZone z)
        {
            float w = z.size.x, h = z.size.y, d = z.size.z;
            float t = 1.5f; // wall thickness

            var parent = NewZoneGroup(z, "Shell");

            // Floor + ceiling.
            CreateWall(parent, "Floor",   z.center + new Vector3(0f, -t * 0.5f, 0f), new Vector3(w + 4f, t, d + 4f));
            CreateWall(parent, "Ceiling", z.center + new Vector3(0f, h + t * 0.5f, 0f), new Vector3(w + 4f, t, d + 4f));

            // Jagged side walls: five tall panels per side, each slightly offset so the wall reads as natural rock.
            for (int i = 0; i < 5; i++)
            {
                float zi = z.center.z - d * 0.5f + (i + 0.5f) * (d / 5f);
                float jitter = 1.2f;
                CreateWall(parent, "WallL" + i,
                    new Vector3(z.center.x - w * 0.5f - t * 0.5f - jitter * (i % 2),
                                z.center.y + h * 0.5f,
                                zi),
                    new Vector3(t + jitter * 2f, h + 3f, d / 5f + 1.5f));
                CreateWall(parent, "WallR" + i,
                    new Vector3(z.center.x + w * 0.5f + t * 0.5f + jitter * ((i + 1) % 2),
                                z.center.y + h * 0.5f,
                                zi),
                    new Vector3(t + jitter * 2f, h + 3f, d / 5f + 1.5f));
            }
        }

        // Multi-tiered ledges climb around each chamber's perimeter. Each tier is a ring of rock
        // shelves with climbable gaps so the player can traverse vertically from floor to ceiling.
        private void BuildMultiTierLedges(KrakenZone z, System.Random rng)
        {
            var parent = NewZoneGroup(z, "Ledges");
            float w = z.size.x, h = z.size.y, d = z.size.z;

            for (int tier = 1; tier <= z.tierCount; tier++)
            {
                float y = z.center.y + (h / (z.tierCount + 1)) * tier;
                int shelvesThisTier = 6 + tier;
                for (int s = 0; s < shelvesThisTier; s++)
                {
                    float angle = (s / (float)shelvesThisTier) * Mathf.PI * 2f + (tier * 0.31f);
                    float rx = (w * 0.5f) - 1.5f - (float)rng.NextDouble() * 2f;
                    float rz = (d * 0.5f) - 1.5f - (float)rng.NextDouble() * 2f;
                    var pos = z.center + new Vector3(Mathf.Cos(angle) * rx, y - z.center.y, Mathf.Sin(angle) * rz);
                    var size = new Vector3(3.5f + (float)rng.NextDouble() * 3f,
                                           0.6f + (float)rng.NextDouble() * 0.6f,
                                           3.5f + (float)rng.NextDouble() * 3f);
                    CreateWall(parent, $"Ledge_T{tier}_{s}", pos, size);
                }
            }
        }

        // Natural rock bridges arc from one side of the chamber to the other at mid-height.
        private void BuildNaturalRockBridges(KrakenZone z, System.Random rng)
        {
            var parent = NewZoneGroup(z, "Bridges");
            float w = z.size.x, h = z.size.y, d = z.size.z;

            for (int b = 0; b < rockBridgesPerZone; b++)
            {
                float y = z.center.y + h * (0.35f + (float)rng.NextDouble() * 0.3f);
                float zOff = (float)(rng.NextDouble() - 0.5f) * (d - 15f);
                int segments = 7;
                for (int s = 0; s < segments; s++)
                {
                    float t = s / (float)(segments - 1);              // 0..1 across the span
                    float x = Mathf.Lerp(-w * 0.5f + 2f, w * 0.5f - 2f, t);
                    float arcY = Mathf.Sin(t * Mathf.PI) * 2.5f;       // arching bridge
                    var pos = z.center + new Vector3(x, y - z.center.y + arcY, zOff);
                    var size = new Vector3(w / segments + 0.6f,
                                           0.9f,
                                           3.2f + (float)rng.NextDouble() * 1.2f);
                    CreateWall(parent, $"Bridge{b}_{s}", pos, size);
                }
            }
        }

        private void BuildStalactitesAndStalagmites(KrakenZone z, System.Random rng)
        {
            var parent = NewZoneGroup(z, "Stalactites");
            float w = z.size.x, d = z.size.z, h = z.size.y;

            // Stalactites hang from the ceiling (capsule, pointing down).
            for (int i = 0; i < stalactitesPerZone; i++)
            {
                float x = ((float)rng.NextDouble() - 0.5f) * (w - 3f);
                float zp = ((float)rng.NextDouble() - 0.5f) * (d - 3f);
                float length = 3f + (float)rng.NextDouble() * 6f;
                var pos = z.center + new Vector3(x, h - length * 0.5f, zp);
                CreateJaggedPillar(parent, $"Stalactite{i}", pos, length, 0.6f + (float)rng.NextDouble() * 0.7f);
            }
            // Stalagmites rise from the floor.
            for (int i = 0; i < stalagmitesPerZone; i++)
            {
                float x = ((float)rng.NextDouble() - 0.5f) * (w - 3f);
                float zp = ((float)rng.NextDouble() - 0.5f) * (d - 3f);
                float length = 3f + (float)rng.NextDouble() * 5f;
                var pos = z.center + new Vector3(x, length * 0.5f, zp);
                CreateJaggedPillar(parent, $"Stalagmite{i}", pos, length, 0.7f + (float)rng.NextDouble() * 0.8f);
            }
        }

        // Towering petrified Kraken ribs & tentacle rock formations: curved arcs made of 5 capsules.
        private void BuildPetrifiedKrakenRibs(KrakenZone z, System.Random rng)
        {
            var parent = NewZoneGroup(z, "KrakenRibs");
            float w = z.size.x, d = z.size.z, h = z.size.y;

            for (int r = 0; r < petrifiedRibsPerZone; r++)
            {
                Vector3 anchor = z.center + new Vector3(
                    ((float)rng.NextDouble() - 0.5f) * (w - 6f),
                    0f,
                    ((float)rng.NextDouble() - 0.5f) * (d - 6f));
                float ribHeight = Mathf.Min(h * 0.85f, 14f + (float)rng.NextDouble() * 10f);
                int segments = 5;
                float lean = ((float)rng.NextDouble() - 0.5f) * 6f;
                for (int s = 0; s < segments; s++)
                {
                    float t = s / (float)(segments - 1);
                    float y = ribHeight * t;
                    float curve = Mathf.Sin(t * Mathf.PI * 0.5f) * lean;
                    var pos = anchor + new Vector3(curve, y, curve * 0.5f);
                    var segSize = new Vector3(1.4f - t * 0.4f, 2.8f - t * 0.5f, 1.4f - t * 0.4f);
                    var cube = CreateWall(parent, $"Rib{r}_{s}", pos, segSize);
                    // Tilt the rib segments so they lean outward like real bones.
                    cube.transform.rotation = Quaternion.Euler(lean * t * 3f, (float)rng.NextDouble() * 360f, lean * t * 3f);
                    if (krakenBoneMaterial != null)
                        cube.GetComponent<Renderer>().sharedMaterial = krakenBoneMaterial;
                }
            }
        }

        // Ruined mining scaffolds with lantern posts: a few plank floors + 4 upright legs + a lantern.
        private void BuildRuinedScaffolds(KrakenZone z, System.Random rng)
        {
            var parent = NewZoneGroup(z, "Scaffolds");
            float w = z.size.x, d = z.size.z;

            for (int s = 0; s < scaffoldsPerZone; s++)
            {
                Vector3 anchor = z.center + new Vector3(
                    ((float)rng.NextDouble() - 0.5f) * (w - 10f),
                    0f,
                    ((float)rng.NextDouble() - 0.5f) * (d - 10f));
                float platY = 3f + (float)rng.NextDouble() * 4f;
                var platform = CreateWall(parent, $"Scaffold{s}_Deck", anchor + new Vector3(0f, platY, 0f),
                    new Vector3(4.5f, 0.3f, 4.5f));
                if (scaffoldMaterial != null) platform.GetComponent<Renderer>().sharedMaterial = scaffoldMaterial;

                // Four legs.
                for (int leg = 0; leg < 4; leg++)
                {
                    float lx = (leg % 2 == 0 ? -1 : 1) * 2.1f;
                    float lz = (leg / 2 == 0 ? -1 : 1) * 2.1f;
                    var legGo = CreateWall(parent, $"Scaffold{s}_Leg{leg}",
                        anchor + new Vector3(lx, platY * 0.5f, lz),
                        new Vector3(0.3f, platY, 0.3f));
                    if (scaffoldMaterial != null) legGo.GetComponent<Renderer>().sharedMaterial = scaffoldMaterial;
                }

                // Lantern post + glowing lantern.
                var post = CreateWall(parent, $"Scaffold{s}_LanternPost",
                    anchor + new Vector3(0f, platY + 1.5f, 0f),
                    new Vector3(0.2f, 3f, 0.2f));
                if (scaffoldMaterial != null) post.GetComponent<Renderer>().sharedMaterial = scaffoldMaterial;

                var lantern = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                lantern.name = $"Scaffold{s}_Lantern";
                lantern.transform.SetParent(parent);
                lantern.transform.position = anchor + new Vector3(0f, platY + 3f, 0f);
                lantern.transform.localScale = Vector3.one * 0.5f;
                lantern.GetComponent<Renderer>().sharedMaterial = bioluminescentCrystalMaterial;
                ApplyZeroFriction(lantern);

                var light = lantern.AddComponent<Light>();
                light.type      = LightType.Point;
                light.color     = new Color(0.65f, 0.85f, 1f);
                light.intensity = 1.4f;
                light.range     = 12f;
                light.shadows   = LightShadows.None;   // Quest-friendly
            }
        }

        // Bioluminescent crystal clusters: emissive sphere + point light pierces the fog in later zones.
        private void BuildBioluminescentCrystals(KrakenZone z, System.Random rng)
        {
            var parent = NewZoneGroup(z, "BioCrystals");
            float w = z.size.x, d = z.size.z, h = z.size.y;

            // Deeper zones glow with warmer / more aggressive colours.
            Color tint = z.number switch
            {
                7 => new Color(0.4f, 0.85f, 1f),
                8 => new Color(0.5f, 1f, 0.95f),
                9 => new Color(0.7f, 0.5f, 1f),
                _ => new Color(1f, 0.35f, 0.55f),  // Kraken's Maw
            };

            for (int c = 0; c < bioCrystalsPerZone; c++)
            {
                float x  = ((float)rng.NextDouble() - 0.5f) * (w - 2f);
                float zp = ((float)rng.NextDouble() - 0.5f) * (d - 2f);
                float y  = 0.5f + (float)rng.NextDouble() * (h - 2f);
                var pos  = z.center + new Vector3(x, y, zp);

                // Cluster of 3-5 shards.
                int shards = 3 + rng.Next(3);
                for (int sh = 0; sh < shards; sh++)
                {
                    var shard = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    shard.name = $"BioCrystal{c}_{sh}";
                    shard.transform.SetParent(parent);
                    shard.transform.position = pos + new Vector3(
                        ((float)rng.NextDouble() - 0.5f),
                        ((float)rng.NextDouble() - 0.5f),
                        ((float)rng.NextDouble() - 0.5f));
                    shard.transform.rotation = Quaternion.Euler(
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 360f);
                    shard.transform.localScale = new Vector3(0.4f, 0.8f + (float)rng.NextDouble() * 0.6f, 0.4f);
                    if (bioluminescentCrystalMaterial != null)
                        shard.GetComponent<Renderer>().sharedMaterial = bioluminescentCrystalMaterial;
                    ApplyZeroFriction(shard);
                }

                // One point light per cluster so the fog in zones 9-10 is pierced by crystal glow.
                var lightGo = new GameObject($"BioCrystal{c}_Light");
                lightGo.transform.SetParent(parent);
                lightGo.transform.position = pos;
                var light = lightGo.AddComponent<Light>();
                light.type      = LightType.Point;
                light.color     = tint;
                light.intensity = 1.6f;
                light.range     = 10f;
                light.shadows   = LightShadows.None;
            }
        }

        // Vertical climbing shaft between two chambers: a column of staggered ledges and a central pillar.
        private void BuildVerticalConnector(KrakenZone a, KrakenZone b, System.Random rng)
        {
            var parent = NewZoneGroup(a, $"Shaft_To_Z{b.number}");
            // Shaft sits halfway between the two chamber centres along Z, floor-anchored.
            float zMid = (a.center.z + a.size.z * 0.5f + b.center.z - b.size.z * 0.5f) * 0.5f;
            var basePos = new Vector3(a.center.x, 0f, zMid);
            float shaftH = Mathf.Max(a.size.y, b.size.y);

            // Four climbable corner pillars + staggered ledges spiralling upward.
            for (int leg = 0; leg < 4; leg++)
            {
                float lx = (leg % 2 == 0 ? -1 : 1) * 2.2f;
                float lz = (leg / 2 == 0 ? -1 : 1) * 2.2f;
                CreateWall(parent, $"ShaftPillar{leg}",
                    basePos + new Vector3(lx, shaftH * 0.5f, lz),
                    new Vector3(0.9f, shaftH, 0.9f));
            }
            int ledges = 12;
            for (int i = 0; i < ledges; i++)
            {
                float y = (i + 1) * (shaftH / (ledges + 1));
                float angle = i * 0.6f;
                CreateWall(parent, $"ShaftLedge{i}",
                    basePos + new Vector3(Mathf.Cos(angle) * 2.5f, y, Mathf.Sin(angle) * 2.5f),
                    new Vector3(2.4f, 0.5f, 2.4f));
            }
        }

        // ---------------------------------------------------------- atmosphere / nodes / hazards

        private void PlaceAtmosphereTrigger(KrakenZone z)
        {
            if (atmosphereTriggerPrefab == null) return;
            var trigger = Instantiate(atmosphereTriggerPrefab, z.center + new Vector3(0f, z.size.y * 0.5f, 0f), Quaternion.identity);
            trigger.name = $"{z.displayName} — AtmosphereTrigger";
            trigger.transform.SetParent(worldRoot);

            // Scale the trigger's BoxCollider to cover the chamber interior.
            var box = trigger.GetComponent<BoxCollider>();
            if (box != null) box.size = new Vector3(z.size.x - 1f, z.size.y - 1f, z.size.z - 1f);

            // Apply the zoneNumber (7..10) via SendMessage so we don't force a public setter on
            // CaveAtmosphereTrigger. The serialized field is preserved via reflection on the clone.
            SetTriggerZone(trigger, z.number);
        }

        private static void SetTriggerZone(CaveAtmosphereTrigger trigger, int zoneNumber)
        {
            var field = typeof(CaveAtmosphereTrigger).GetField("zoneNumber",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            field?.SetValue(trigger, zoneNumber);
        }

        private void PlaceNodes(KrakenZone z, System.Random rng)
        {
            // Primary kraken nodes are densely scattered across every zone.
            if (krakenNodePrefab != null)
            {
                for (int i = 0; i < krakenNodesPerZone; i++)
                    SpawnSnappedNode(z, rng, krakenNodePrefab);
            }
            // Abyssal variety concentrates in the deeper (fogged) zones.
            if (abyssalNodePrefab != null && abyssalNodePrefab != krakenNodePrefab)
            {
                int deepBias = z.number >= 9 ? abyssalNodesPerZone + 2 : abyssalNodesPerZone;
                for (int i = 0; i < deepBias; i++)
                    SpawnSnappedNode(z, rng, abyssalNodePrefab);
            }
        }

        // Snap an ore node onto the closest surface (floor, ledge, bridge, rib) via a short downward
        // raycast so nodes never float or clip through the cave shell.
        private void SpawnSnappedNode(KrakenZone z, System.Random rng, OreNode prefab)
        {
            float w = z.size.x, d = z.size.z, h = z.size.y;
            float x  = ((float)rng.NextDouble() - 0.5f) * (w - 4f);
            float zp = ((float)rng.NextDouble() - 0.5f) * (d - 4f);
            float yStart = z.center.y + h - 1f;
            var ray = new Ray(z.center + new Vector3(x, yStart - z.center.y, zp), Vector3.down);
            Vector3 pos;
            if (Physics.Raycast(ray, out var hit, h + 4f))
                pos = hit.point + hit.normal * 0.05f;
            else
                pos = z.center + new Vector3(x, 0f, zp);
            var node = Instantiate(prefab, pos, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
            node.transform.SetParent(worldRoot);
        }

        // Drops <see cref="GrappleAnchorCrystal"/>s onto the ceiling of a chamber so players can
        // tether up the vertical shafts and swing across the massive caverns.
        private void PlaceAnchorCrystals(KrakenZone z, System.Random rng)
        {
            if (anchorCrystalsPerZone <= 0) return;
            float w = z.size.x, d = z.size.z, h = z.size.y;
            var parent = NewZoneGroup(z, "AnchorCrystals");

            // Kraken's Maw (zone 10) gets a denser ring around the trench so grapple play is viable mid-fight.
            int target = z.number == 10 ? anchorCrystalsPerZone + 4 : anchorCrystalsPerZone;
            for (int i = 0; i < target; i++)
            {
                float x  = ((float)rng.NextDouble() - 0.5f) * (w - 4f);
                float zp = ((float)rng.NextDouble() - 0.5f) * (d - 4f);
                float yStart = z.center.y + h - 0.5f;
                var ray = new Ray(z.center + new Vector3(x, yStart - z.center.y, zp), Vector3.up);
                Vector3 pos;
                if (Physics.Raycast(ray, out var hit, h + 4f))
                    pos = hit.point - hit.normal * 0.05f;
                else
                    pos = z.center + new Vector3(x, h - 0.6f, zp);

                var go = new GameObject($"AnchorCrystal_{z.number}_{i}");
                go.transform.SetParent(parent);
                go.transform.position = pos;
                var trigger = go.AddComponent<SphereCollider>();
                trigger.radius = 0.6f;
                trigger.isTrigger = false; // solid so the gauntlet raycast finds it
                go.AddComponent<GrappleAnchorCrystal>();
            }
        }

        private void PlaceHazards(KrakenZone z, System.Random rng)
        {
            float w = z.size.x, d = z.size.z;
            int baseCount = z.number >= 9 ? hazardsPerZone + 1 : hazardsPerZone;

            // Authored hazard prefab (PeriodicHazard / DamageZone) stays in the mix when assigned. Its floor
            // embedding is done by PeriodicHazard itself on Start, so we only have to drop it near the floor.
            if (hazardPrefab != null)
            {
                for (int i = 0; i < baseCount; i++)
                {
                    var pos = z.center + new Vector3(
                        ((float)rng.NextDouble() - 0.5f) * (w - 6f),
                        0f,
                        ((float)rng.NextDouble() - 0.5f) * (d - 6f));
                    var hz = Instantiate(hazardPrefab, pos, Quaternion.identity);
                    hz.transform.SetParent(worldRoot);
                }
            }

            // Animated traps (spike log / crystal saw / magma piston) scatter across each Kraken zone. They self-
            // anchor to the floor via Physics.Raycast inside the factory, so the piston's retracted rest sits
            // under the rock and the spike log hangs just above it — no visible floating gaps.
            int animCount = 4 + (z.number - 7) * 2;      // 4 in zone 7 up to 10 in zone 10
            if (z.number == 10) animCount += 3;           // Kraken's Maw: arena ring of extra pistons
            var trapParent = NewZoneGroup(z, "AnimatedTraps");
            DeepZoneTrapFactory.ScatterInBounds(z.center, z.size, animCount, rng, trapParent);
        }

        // ---------------------------------------------------------- primitive helpers

        private Transform NewZoneGroup(KrakenZone z, string label)
        {
            var go = new GameObject($"Z{z.number}_{label}");
            go.transform.SetParent(worldRoot, worldPositionStays: false);
            return go.transform;
        }

        private GameObject CreateWall(Transform parent, string wallName, Vector3 worldPos, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "KrakenCave_" + wallName;
            go.transform.SetParent(parent != null ? parent : transform);
            go.transform.position = worldPos;
            go.transform.localScale = size;
            if (caveWallMaterial != null)
                go.GetComponent<Renderer>().sharedMaterial = caveWallMaterial;
            ApplyZeroFriction(go);
            return go;
        }

        // Builds a jagged pillar out of 2-3 capsules so stalactites/mites don't read as sausages.
        private void CreateJaggedPillar(Transform parent, string pillarName, Vector3 center, float length, float thickness)
        {
            int segs = 2 + (Mathf.RoundToInt(length) % 2);
            for (int i = 0; i < segs; i++)
            {
                float t = i / (float)Mathf.Max(1, segs - 1);
                float segLen = length / segs;
                var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                go.name = $"{pillarName}_{i}";
                go.transform.SetParent(parent != null ? parent : transform);
                go.transform.position = center + new Vector3(
                    (t - 0.5f) * thickness * 0.5f,
                    (t - 0.5f) * segLen * 0.2f,
                    (t - 0.5f) * thickness * 0.5f);
                go.transform.localScale = new Vector3(thickness, segLen, thickness);
                if (caveWallMaterial != null)
                    go.GetComponent<Renderer>().sharedMaterial = caveWallMaterial;
                ApplyZeroFriction(go);
            }
        }

        private void ApplyZeroFriction(GameObject go)
        {
            if (go == null || zeroFriction == null) return;
            var col = go.GetComponent<Collider>();
            if (col != null) col.sharedMaterial = zeroFriction;
        }
    }
}
