namespace GarMonkz.KingOfTheHill
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Procedurally-built Gorilla-Tag-style King of the Hill arena. A central glowing summit column (the Hill)
    /// is surrounded by climbable stone pillars of varying heights, launch ramps and bridge platforms. Every
    /// surface gets a zero-friction <see cref="PhysicsMaterial"/> so Gorilla locomotion stays silky-smooth.
    ///
    /// The arena also hosts the Host Settings Board, the waiting-area spawn pad, the return-to-Overworld
    /// portal and the scoring trigger used by <see cref="KothDirector"/>. It is spawned by
    /// <see cref="KingOfTheHillSystem"/> at runtime so a scene that was never re-authored still gets it.
    /// </summary>
    public class KingOfTheHillArena : MonoBehaviour
    {
        public static KingOfTheHillArena Instance { get; private set; }

        private static readonly Color ArenaStone     = new Color(0.32f, 0.33f, 0.40f);
        private static readonly Color ArenaStoneDark = new Color(0.20f, 0.21f, 0.26f);
        private static readonly Color RampWood       = new Color(0.55f, 0.35f, 0.18f);
        private static readonly Color BridgeWood     = new Color(0.65f, 0.48f, 0.22f);
        private static readonly Color HillGold       = new Color(1.00f, 0.80f, 0.20f);
        private static readonly Color HillPurple     = new Color(0.75f, 0.35f, 1.00f);
        private static readonly Color SignPlate      = new Color(0.08f, 0.10f, 0.14f);

        private const float ArenaRadius = 22f;
        private const float HillRadius  = 1.6f;
        private const float HillHeight  = 2.8f;

        public Transform SpawnPad   { get; private set; }
        public Transform HillCenter { get; private set; }
        /// <summary>World-space trigger collider that defines the hill capture zone.</summary>
        public SphereCollider HillZone { get; private set; }
        public Renderer HillCrownRenderer { get; private set; }
        public Transform ReturnPortalAnchor { get; private set; }
        public Transform SettingsBoardAnchor { get; private set; }

        /// <summary>Shared frictionless material used by every arena collider so pushes glide.</summary>
        public PhysicsMaterial GlideMaterial { get; private set; }

        private readonly List<Renderer> hillPulseRenderers = new List<Renderer>();
        private readonly List<Light> hillLights = new List<Light>();
        private float pulsePhase;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            GlideMaterial = BuildGlideMaterial();
            Build();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            pulsePhase += Time.deltaTime;
            float t = 0.5f + 0.5f * Mathf.Sin(pulsePhase * 2.6f);
            var color = Color.Lerp(HillGold, HillPurple, t);
            for (int i = 0; i < hillPulseRenderers.Count; i++)
            {
                var r = hillPulseRenderers[i];
                if (r == null || r.sharedMaterial == null) continue;
                var m = r.sharedMaterial;
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", color * 2.4f);
                if (m.HasProperty("_BaseColor"))     m.SetColor("_BaseColor",      color);
                if (m.HasProperty("_Color"))         m.SetColor("_Color",          color);
            }
            for (int i = 0; i < hillLights.Count; i++)
            {
                if (hillLights[i] == null) continue;
                hillLights[i].color = color;
                hillLights[i].intensity = 1.6f + 1.0f * t;
            }
        }

        // ------------------------------------------------------------------ build
        private void Build()
        {
            // Big flat floor disc so you never fall into void from the arena.
            var floor = MakePrimitive(PrimitiveType.Cylinder, "Floor", transform,
                new Vector3(0f, -0.5f, 0f), Quaternion.identity,
                new Vector3(ArenaRadius * 2f, 0.5f, ArenaRadius * 2f), ArenaStoneDark, keepCollider: true);
            ApplyGlide(floor);

            // Outer ring wall so players can't trivially fall off the arena.
            const int wallSegments = 24;
            for (int i = 0; i < wallSegments; i++)
            {
                float a = (i / (float)wallSegments) * Mathf.PI * 2f;
                var pos = new Vector3(Mathf.Cos(a) * ArenaRadius, 0.6f, Mathf.Sin(a) * ArenaRadius);
                var rot = Quaternion.LookRotation(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
                var seg = MakePrimitive(PrimitiveType.Cube, "WallSeg", transform, pos, rot,
                    new Vector3(ArenaRadius * 0.28f, 1.2f, 0.4f), ArenaStone, keepCollider: true);
                ApplyGlide(seg);
            }

            // Central Hill: a stacked glowing cylinder rising from the floor.
            var hillRoot = new GameObject("Hill");
            hillRoot.transform.SetParent(transform, false);
            hillRoot.transform.localPosition = Vector3.zero;
            HillCenter = hillRoot.transform;

            // Base pedestal (climbable stone)
            var pedestal = MakePrimitive(PrimitiveType.Cylinder, "HillPedestal", hillRoot.transform,
                new Vector3(0f, HillHeight * 0.5f, 0f), Quaternion.identity,
                new Vector3(HillRadius * 2f, HillHeight * 0.5f, HillRadius * 2f), ArenaStone, keepCollider: true);
            ApplyGlide(pedestal);

            // Top crown — emissive, pulses between gold and purple.
            var crown = MakePrimitive(PrimitiveType.Cylinder, "HillCrown", hillRoot.transform,
                new Vector3(0f, HillHeight + 0.12f, 0f), Quaternion.identity,
                new Vector3(HillRadius * 1.6f, 0.12f, HillRadius * 1.6f), HillGold, keepCollider: true);
            ApplyGlide(crown);
            MakeEmissive(crown, HillGold, 2.4f);
            HillCrownRenderer = crown.GetComponent<Renderer>();
            hillPulseRenderers.Add(HillCrownRenderer);

            // Light ring on top — one point light at summit + four ground spots pointing in.
            var topLightGo = new GameObject("HillLight");
            topLightGo.transform.SetParent(hillRoot.transform, false);
            topLightGo.transform.localPosition = new Vector3(0f, HillHeight + 0.6f, 0f);
            var topLight = topLightGo.AddComponent<Light>();
            topLight.type = LightType.Point;
            topLight.color = HillGold;
            topLight.range = 18f;
            topLight.intensity = 2.4f;
            hillLights.Add(topLight);

            // Hill scoring trigger — sits around the crown. Non-blocking.
            var zoneGo = new GameObject("HillZone");
            zoneGo.transform.SetParent(hillRoot.transform, false);
            zoneGo.transform.localPosition = new Vector3(0f, HillHeight + 0.5f, 0f);
            var zone = zoneGo.AddComponent<SphereCollider>();
            zone.isTrigger = true;
            zone.radius = HillRadius * 1.9f;
            HillZone = zone;

            // Climbing pillars arranged in two concentric rings of varying height.
            // Inner ring: 6 tall pillars close to the hill (short jump to summit).
            // Outer ring: 8 shorter pillars at the arena edge (launch platforms).
            BuildPillarRing(ringRadius: 5.5f, pillarCount: 6, pillarMinHeight: 1.6f, pillarMaxHeight: 2.4f, pillarRadius: 0.35f, seed: 5101);
            BuildPillarRing(ringRadius: 9.5f, pillarCount: 8, pillarMinHeight: 2.2f, pillarMaxHeight: 3.6f, pillarRadius: 0.5f,  seed: 5102);
            BuildPillarRing(ringRadius: 14.0f, pillarCount: 10, pillarMinHeight: 1.0f, pillarMaxHeight: 1.8f, pillarRadius: 0.4f, seed: 5103);

            // Four launch ramps pointing from the arena edge toward the Hill — perfect for a running fling.
            for (int i = 0; i < 4; i++)
            {
                float a = (i / 4f) * Mathf.PI * 2f + Mathf.PI / 8f;
                var basePos = new Vector3(Mathf.Cos(a) * (ArenaRadius - 2.5f), 0f, Mathf.Sin(a) * (ArenaRadius - 2.5f));
                var toCenter = (-basePos).normalized;
                var ramp = MakePrimitive(PrimitiveType.Cube, "LaunchRamp", transform,
                    basePos + Vector3.up * 1.2f,
                    Quaternion.LookRotation(toCenter) * Quaternion.Euler(-22f, 0f, 0f),
                    new Vector3(2.4f, 0.3f, 4.5f), RampWood, keepCollider: true);
                ApplyGlide(ramp);
            }

            // Three bridge platforms spanning parts of the arena at mid-height.
            BuildBridge(new Vector3(-9f, 3.0f, 0f), new Vector3( 9f, 3.0f, 0f));
            BuildBridge(new Vector3( 0f, 4.2f,-9f), new Vector3( 0f, 4.2f, 9f));
            BuildBridge(new Vector3(-7f, 5.5f, 7f), new Vector3( 7f, 5.5f,-7f));

            // Waiting area spawn pad — a glowing disc inside the outer wall, opposite the main portal arc.
            var padGo = MakePrimitive(PrimitiveType.Cylinder, "SpawnPad", transform,
                new Vector3(0f, 0.02f, -ArenaRadius * 0.72f), Quaternion.identity,
                new Vector3(4.5f, 0.05f, 4.5f), new Color(0.15f, 0.75f, 1.0f), keepCollider: true);
            ApplyGlide(padGo);
            MakeEmissive(padGo, new Color(0.15f, 0.75f, 1.0f), 1.6f);
            SpawnPad = padGo.transform;

            // Settings Board anchor — a lectern just in front of the spawn pad.
            var boardGo = new GameObject("SettingsBoardAnchor");
            boardGo.transform.SetParent(transform, false);
            boardGo.transform.localPosition = new Vector3(0f, 1.3f, -ArenaRadius * 0.55f);
            boardGo.transform.localRotation = Quaternion.LookRotation(Vector3.forward);
            SettingsBoardAnchor = boardGo.transform;

            // Return portal anchor — same side as the spawn pad so you always know how to leave.
            var returnGo = new GameObject("ReturnPortalAnchor");
            returnGo.transform.SetParent(transform, false);
            returnGo.transform.localPosition = new Vector3(3.5f, 1.3f, -ArenaRadius * 0.88f);
            ReturnPortalAnchor = returnGo.transform;

            // Big KING OF THE HILL sign above the spawn pad.
            var signRoot = new GameObject("ArenaSign");
            signRoot.transform.SetParent(transform, false);
            signRoot.transform.localPosition = new Vector3(0f, 6.5f, -ArenaRadius * 0.72f);
            var signPlate = MakePrimitive(PrimitiveType.Cube, "SignPlate", signRoot.transform,
                Vector3.zero, Quaternion.identity, new Vector3(9f, 1.6f, 0.2f), SignPlate);
            MakeEmissive(signPlate, HillGold, 0.8f);

            // Floating TextMesh above the sign plate for the title.
            var titleGo = new GameObject("SignTitle");
            titleGo.transform.SetParent(signRoot.transform, false);
            titleGo.transform.localPosition = new Vector3(0f, 0f, -0.15f);
            var tm = titleGo.AddComponent<TextMesh>();
            tm.text = "KING OF THE HILL";
            tm.characterSize = 0.18f;
            tm.fontSize = 72;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = HillGold;
            titleGo.transform.localScale = Vector3.one * 1.2f;

            // Arena lighting + sky dome so the arena is never pitch black no matter where it
            // sits in the Overworld airspace: a directional sun, a generous ambient fill point
            // light, and an inside-out sphere skydome tinted to a bright day sky.
            BuildArenaLighting();
            BuildSkyDome();

            Debug.Log("[KingOfTheHillArena] Arena built at " + transform.position + " (radius " + ArenaRadius + ")");
        }

        /// <summary>A bright directional sun + wide ambient fill so the arena reads clearly even when
        /// placed far away from the Overworld's main lighting rig.</summary>
        private void BuildArenaLighting()
        {
            var sunGo = new GameObject("ArenaSun");
            sunGo.transform.SetParent(transform, false);
            sunGo.transform.localPosition = new Vector3(0f, 20f, 0f);
            sunGo.transform.localRotation = Quaternion.Euler(50f, 35f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.97f, 0.9f);
            sun.intensity = 1.4f;
            sun.shadows = LightShadows.Soft;

            var fillGo = new GameObject("ArenaAmbientFill");
            fillGo.transform.SetParent(transform, false);
            fillGo.transform.localPosition = new Vector3(0f, 10f, 0f);
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.color = new Color(0.78f, 0.86f, 1f);
            fill.range = ArenaRadius * 3f;
            fill.intensity = 1.6f;
            fill.shadows = LightShadows.None;
        }

        /// <summary>Inside-out sphere dome tinted bright sky-blue, so looking up from the arena never
        /// shows a black void regardless of the scene's global skybox or render-settings state.</summary>
        private void BuildSkyDome()
        {
            var dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dome.name = "ArenaSkyDome";
            var col = dome.GetComponent<Collider>(); if (col != null) Destroy(col);
            dome.transform.SetParent(transform, false);
            dome.transform.localPosition = Vector3.zero;
            dome.transform.localScale = Vector3.one * (ArenaRadius * 6f);
            // Flip inside-out.
            var mf = dome.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                var mesh = Object.Instantiate(mf.sharedMesh);
                var tris = mesh.triangles;
                for (int i = 0; i < tris.Length; i += 3)
                {
                    int t = tris[i]; tris[i] = tris[i + 2]; tris[i + 2] = t;
                }
                mesh.triangles = tris;
                mesh.RecalculateNormals();
                mf.sharedMesh = mesh;
            }
            var r = dome.GetComponent<Renderer>();
            if (r != null)
            {
                var mat = new Material(Shader.Find("Unlit/Color") ?? (r.sharedMaterial != null ? r.sharedMaterial.shader : Shader.Find("Standard")));
                var sky = new Color(0.52f, 0.78f, 1f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", sky);
                if (mat.HasProperty("_Color"))     mat.SetColor("_Color",     sky);
                mat.color = sky;
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        private void BuildPillarRing(float ringRadius, int pillarCount, float pillarMinHeight, float pillarMaxHeight, float pillarRadius, int seed)
        {
            var rng = new System.Random(seed);
            for (int i = 0; i < pillarCount; i++)
            {
                float a = (i / (float)pillarCount) * Mathf.PI * 2f;
                var pos = new Vector3(Mathf.Cos(a) * ringRadius, 0f, Mathf.Sin(a) * ringRadius);
                float h = Mathf.Lerp(pillarMinHeight, pillarMaxHeight, (float)rng.NextDouble());
                var pillar = MakePrimitive(PrimitiveType.Cylinder, "ClimbPillar", transform,
                    pos + Vector3.up * (h * 0.5f), Quaternion.identity,
                    new Vector3(pillarRadius * 2f, h * 0.5f, pillarRadius * 2f),
                    Color.Lerp(ArenaStone, ArenaStoneDark, (float)rng.NextDouble()),
                    keepCollider: true);
                ApplyGlide(pillar);

                // A small cap platform on top so landings feel planted.
                var cap = MakePrimitive(PrimitiveType.Cube, "ClimbCap", pillar.transform,
                    new Vector3(0f, 1.03f, 0f), Quaternion.identity,
                    new Vector3(1.4f, 0.1f, 1.4f) / pillar.transform.localScale.x,
                    ArenaStone, keepCollider: true);
                ApplyGlide(cap);
            }
        }

        private void BuildBridge(Vector3 a, Vector3 b)
        {
            var mid = (a + b) * 0.5f;
            var delta = b - a;
            float length = delta.magnitude;
            var dir = delta.normalized;
            var rot = Quaternion.LookRotation(dir);
            var deck = MakePrimitive(PrimitiveType.Cube, "Bridge", transform,
                mid, rot, new Vector3(1.4f, 0.2f, length), BridgeWood, keepCollider: true);
            ApplyGlide(deck);

            // Two rail posts at each end.
            MakePrimitive(PrimitiveType.Cube, "BridgePost", deck.transform,
                new Vector3( 0.7f / deck.transform.localScale.x, 0.6f, 0.49f),
                Quaternion.identity, new Vector3(0.1f / deck.transform.localScale.x, 1.2f, 0.1f / deck.transform.localScale.z),
                BridgeWood, keepCollider: true);
            MakePrimitive(PrimitiveType.Cube, "BridgePost", deck.transform,
                new Vector3(-0.7f / deck.transform.localScale.x, 0.6f, 0.49f),
                Quaternion.identity, new Vector3(0.1f / deck.transform.localScale.x, 1.2f, 0.1f / deck.transform.localScale.z),
                BridgeWood, keepCollider: true);
        }

        // ------------------------------------------------------------------ helpers
        private static PhysicsMaterial BuildGlideMaterial()
        {
            var m = new PhysicsMaterial("KOTH_Glide")
            {
                dynamicFriction = 0f,
                staticFriction  = 0f,
                bounciness      = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine   = PhysicsMaterialCombine.Minimum,
            };
            return m;
        }

        private void ApplyGlide(GameObject go)
        {
            if (go == null) return;
            var col = go.GetComponent<Collider>();
            if (col != null) col.material = GlideMaterial;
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
                if (mat.HasProperty("_Color"))     mat.SetColor("_Color",     color);
                mat.color = color;
                r.sharedMaterial = mat;
            }
            return go;
        }

        private static void MakeEmissive(GameObject go, Color color, float strength)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null || r.sharedMaterial == null) return;
            var mat = r.sharedMaterial;
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", color * strength);
            mat.EnableKeyword("_EMISSION");
        }

        /// <summary>True if <paramref name="worldPos"/> is inside the hill capture zone.</summary>
        public bool IsInHill(Vector3 worldPos)
        {
            if (HillZone == null) return false;
            var center = HillZone.transform.position;
            return (worldPos - center).sqrMagnitude <= HillZone.radius * HillZone.radius;
        }
    }
}
