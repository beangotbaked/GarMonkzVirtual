using System.Collections.Generic;
using System.Linq;
using System.Text;
using Fusion;
using GarMonkz.Mining;
using GarMonkz.Networking;
using GarMonkz.Shop;
using GarMonkz.Survival;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// Cave glow atmosphere, Crystal Lanterns and Co-Op Mega-Geodes. Re-runnable stages: Glow(), Lantern(), Geodes(), Save().
public static class BuildGlowGeodes
{
    const string MatDir = "Assets/Materials/Glow";
    static StringBuilder sb;
    static Material M(string p) => AssetDatabase.LoadAssetAtPath<Material>(p);
    static string P(Transform t) { var s = t.name; while (t.parent != null) { t = t.parent; s = t.name + "/" + s; } return s; }

    static Material MakeMat(string name, string template, Color c, Color? emission, float smooth = 0.8f)
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Glow");
        var path = MatDir + "/" + name + ".mat";
        var m = M(path);
        if (m == null) { m = new Material(M(template)); AssetDatabase.CreateAsset(m, path); } else m.CopyPropertiesFromMaterial(M(template));
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
        m.SetColor("_BaseColor", c);
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Prim(PrimitiveType t, string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Material mat, bool collide, int layer = 0, bool isStatic = true)
    {
        var g = GameObject.CreatePrimitive(t); g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, rot); g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = mat;
        if (!collide) Object.DestroyImmediate(g.GetComponent<Collider>());
        else if (t != PrimitiveType.Cube) { Object.DestroyImmediate(g.GetComponent<Collider>()); g.AddComponent<MeshCollider>().sharedMesh = g.GetComponent<MeshFilter>().sharedMesh; }
        g.layer = layer;
        if (isStatic) GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.BatchingStatic);
        return g;
    }

    static Color MatColor(Material m)
    {
        if (m == null) return Color.white;
        Color c = m.IsKeywordEnabled("_EMISSION") && m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor") : m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
        float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
        if (max < 0.05f) c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
        max = Mathf.Max(0.05f, Mathf.Max(c.r, Mathf.Max(c.g, c.b)));
        c /= max; c.a = 1f;
        return c;
    }

    // ================================================================== 1. GLOW
    public static string Glow()
    {
        sb = new StringBuilder();

        // ---- deeper, darker zone profiles (Hub keeps its warm safe-room light)
        var hl = Object.FindFirstObjectByType<HeadlampController>();
        var so = new SerializedObject(hl);
        var zs = so.FindProperty("zones");
        var profiles = new Dictionary<string, (Color amb, Color fog, float dens, float li, float lr)>
        {
            { "Zone 1", (new Color(0.055f, 0.045f, 0.04f), new Color(0.018f, 0.013f, 0.01f), 0.035f, 0.85f, 0.9f) },
            { "Zone 2", (new Color(0.03f, 0.045f, 0.055f), new Color(0.004f, 0.018f, 0.026f), 0.042f, 0.8f, 0.88f) },
            { "Zone 3", (new Color(0.035f, 0.025f, 0.05f), new Color(0.028f, 0.01f, 0.045f), 0.048f, 0.7f, 0.85f) },
            { "Zone 4", (new Color(0.032f, 0.015f, 0.01f), new Color(0.055f, 0.014f, 0.004f), 0.052f, 0.62f, 0.8f) },
            { "Zone 5", (new Color(0.014f, 0.007f, 0.026f), new Color(0.014f, 0.004f, 0.028f), 0.066f, 0.5f, 0.75f) },
            { "Zone 6", (new Color(0.009f, 0.007f, 0.015f), new Color(0.007f, 0.005f, 0.013f), 0.075f, 0.42f, 0.7f) },
        };
        for (int i = 0; i < zs.arraySize; i++)
        {
            var z = zs.GetArrayElementAtIndex(i);
            var name = z.FindPropertyRelative("name").stringValue;
            var key = profiles.Keys.FirstOrDefault(k => name.StartsWith(k));
            if (key == null) continue;
            var p = profiles[key];
            sb.AppendLine($"  {name}: ambient {z.FindPropertyRelative("ambient").colorValue} -> {p.amb}, fog {z.FindPropertyRelative("fogDensity").floatValue} -> {p.dens}");
            z.FindPropertyRelative("ambient").colorValue = p.amb;
            z.FindPropertyRelative("fogColor").colorValue = p.fog;
            z.FindPropertyRelative("fogDensity").floatValue = p.dens;
            z.FindPropertyRelative("lightIntensityScale").floatValue = p.li;
            z.FindPropertyRelative("lightRangeScale").floatValue = p.lr;
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        // ---- particle light prefab + glow FX manager
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/FX")) AssetDatabase.CreateFolder("Assets/Prefabs", "FX");
        var lg = new GameObject("Particle Glow Light");
        var pl = lg.AddComponent<Light>(); pl.type = LightType.Point; pl.range = 1.2f; pl.intensity = 1.2f; pl.shadows = LightShadows.None;
        var lightPrefab = PrefabUtility.SaveAsPrefabAsset(lg, "Assets/Prefabs/FX/Particle Glow Light.prefab").GetComponent<Light>();
        Object.DestroyImmediate(lg);
        foreach (var r in SceneRoots("Cave Glow FX", "Cave Glow Lights", "Cave Glow Volume")) Object.DestroyImmediate(r);
        var fx = new GameObject("Cave Glow FX").AddComponent<CaveGlowFX>();
        var fso = new SerializedObject(fx);
        fso.FindProperty("particleLightPrefab").objectReferenceValue = lightPrefab;
        fso.FindProperty("sparkMaterial").objectReferenceValue = M("Assets/Materials/Mining/Ambient Particles (Additive).mat");
        fso.ApplyModifiedPropertiesWithoutUndo();

        // ---- small glow lights on crystal clusters + glowing ore nodes (budgeted at runtime)
        var root = new GameObject("Cave Glow Lights").transform;
        int clusters = 0, ores = 0;
        foreach (Transform zone in GameObject.Find("Cave Map").transform)
        {
            if (!zone.name.StartsWith("Zone ")) continue;
            var wc = zone.Find("Wall Crystals");
            if (wc == null) continue;
            foreach (Transform cluster in wc)
            {
                var rs = cluster.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) continue;
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                var c = MatColor(rs[0].sharedMaterial);
                AddGlow(root, "Crystal Glow - " + zone.name.Split(' ')[1] + " " + clusters, b.center, c, 2.6f, 1.3f, 1f, null);
                clusters++;
            }
        }
        foreach (var n in Object.FindObjectsByType<OreNode>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (n.DropType == ChunkType.Ore) continue; // plain rock ore doesn't glow
            AddGlow(root, "Ore Glow - " + n.name, n.transform.position + Vector3.up * 0.35f, CaveGlowFX.ColorFor(n.DropType), 2.2f, 1.1f, 1f, n);
            ores++;
        }
        sb.AppendLine($"glow lights: {clusters} crystal clusters + {ores} glowing ore nodes (budget keeps the nearest 12 on)");

        // ---- floating crystal motes / embers carry tiny lights
        int ps = 0;
        foreach (var p in GameObject.Find("Cave Map/Zone Atmosphere").GetComponentsInChildren<ParticleSystem>(true))
        {
            var l = p.lights;
            l.enabled = true; l.light = lightPrefab; l.ratio = 0.15f; l.maxLights = 3;
            l.useParticleColor = true; l.sizeAffectsRange = false; l.alphaAffectsIntensity = true;
            l.rangeMultiplier = 1.6f; l.intensityMultiplier = 1.2f;
            EditorUtility.SetDirty(p); ps++;
        }
        sb.AppendLine($"zone atmosphere particle systems with lights: {ps} (max 3 lights each)");

        // ---- emissive bloom (+ subtle vignette) and post-processing on the player camera
        if (!AssetDatabase.IsValidFolder("Assets/Settings")) AssetDatabase.CreateFolder("Assets", "Settings");
        const string profPath = "Assets/Settings/Cave Glow Profile.asset";
        var prof = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profPath);
        if (prof == null) { prof = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(prof, profPath); }
        if (!prof.TryGet<Bloom>(out var bloom)) bloom = prof.Add<Bloom>(true);
        bloom.active = true;
        bloom.threshold.Override(0.85f); bloom.intensity.Override(0.9f); bloom.scatter.Override(0.65f);
        bloom.highQualityFiltering.Override(false); bloom.downscale.Override(BloomDownscaleMode.Quarter); bloom.maxIterations.Override(5);
        if (!prof.TryGet<Vignette>(out var vig)) vig = prof.Add<Vignette>(true);
        vig.active = true; vig.intensity.Override(0.28f); vig.smoothness.Override(0.45f);
        foreach (var comp in prof.components) EditorUtility.SetDirty(comp);
        EditorUtility.SetDirty(prof);
        var vgo = new GameObject("Cave Glow Volume");
        var vol = vgo.AddComponent<Volume>(); vol.isGlobal = true; vol.priority = 1f; vol.sharedProfile = prof;
        var cam = GorillaLocomotion.Player.Instance != null ? GorillaLocomotion.Player.Instance.headCollider.GetComponent<Camera>() : Object.FindFirstObjectByType<GorillaLocomotion.Player>().GetComponentInChildren<Camera>();
        var cd = cam.GetUniversalAdditionalCameraData(); cd.renderPostProcessing = true; EditorUtility.SetDirty(cd);
        sb.AppendLine("bloom volume added; post-processing on for " + P(cam.transform));

        // which pipeline asset each quality level uses (Quest = Android)
        var names = QualitySettings.names;
        for (int i = 0; i < names.Length; i++)
        {
            var rp = QualitySettings.GetRenderPipelineAssetAt(i) as UniversalRenderPipelineAsset;
            sb.AppendLine($"  quality '{names[i]}': {(rp != null ? rp.name : "default (" + GraphicsSettings.defaultRenderPipeline?.name + ")")}");
        }
        sb.AppendLine("  android default quality level: " + names[QualitySettingsDefault("Android")]);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }

    static int QualitySettingsDefault(string platform)
    {
        var qs = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
        var per = qs.FindProperty("m_PerPlatformDefaultQuality");
        for (int i = 0; i < per.arraySize; i++) { var e = per.GetArrayElementAtIndex(i); if (e.FindPropertyRelative("first").stringValue == platform) return e.FindPropertyRelative("second").intValue; }
        return QualitySettings.GetQualityLevel();
    }

    static IEnumerable<GameObject> SceneRoots(params string[] names) => EditorSceneManager.GetActiveScene().GetRootGameObjects().Where(g => names.Contains(g.name)).ToList();

    static void AddGlow(Transform root, string name, Vector3 pos, Color c, float range, float intensity, float priority, OreNode node)
    {
        var g = new GameObject(name); g.transform.SetParent(root, false); g.transform.position = pos;
        var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None; l.enabled = false;
        var gl = g.AddComponent<CrystalGlowLight>();
        var s = new SerializedObject(gl);
        s.FindProperty("baseIntensity").floatValue = intensity; s.FindProperty("priority").floatValue = priority;
        if (node != null) s.FindProperty("node").objectReferenceValue = node;
        s.ApplyModifiedPropertiesWithoutUndo();
    }

    // ================================================================== 2. LANTERN
    public static string Lantern()
    {
        sb = new StringBuilder();
        var crystal = MakeMat("Lantern Crystal", "Assets/Materials/Mining/Glowing Crystal.mat", new Color(0.7f, 0.95f, 1f), new Color(1.2f, 1.8f, 2f), 0.95f);
        var brass = M("Assets/Materials/Mining/Vault Gold.mat") ?? M("Assets/Materials/Mining/Hub Lantern.mat");
        var go = new GameObject("Crystal Lantern");
        var t = go.transform;
        var c1 = Prim(PrimitiveType.Cube, "Crystal", t, new Vector3(0, 0.0f, 0), Quaternion.Euler(8f, 45f, 0f), new Vector3(0.055f, 0.13f, 0.055f), crystal, false, 2, false);
        var c2 = Prim(PrimitiveType.Cube, "Crystal Tip", t, new Vector3(0, 0.075f, 0), Quaternion.Euler(45f, 45f, 0f), new Vector3(0.04f, 0.04f, 0.04f), crystal, false, 2, false);
        var c3 = Prim(PrimitiveType.Cube, "Crystal Base", t, new Vector3(0, -0.075f, 0), Quaternion.Euler(45f, 45f, 0f), new Vector3(0.035f, 0.035f, 0.035f), crystal, false, 2, false);
        foreach (var y in new[] { -0.09f, 0.09f }) Prim(PrimitiveType.Cylinder, "Cage Ring", t, new Vector3(0, y, 0), Quaternion.identity, new Vector3(0.1f, 0.006f, 0.1f), brass, false, 2, false);
        for (int i = 0; i < 4; i++)
        {
            float a = i * 90f * Mathf.Deg2Rad;
            Prim(PrimitiveType.Cube, "Cage Bar", t, new Vector3(Mathf.Cos(a) * 0.048f, 0, Mathf.Sin(a) * 0.048f), Quaternion.identity, new Vector3(0.008f, 0.18f, 0.008f), brass, false, 2, false);
        }
        Prim(PrimitiveType.Cube, "Handle L", t, new Vector3(-0.02f, 0.11f, 0), Quaternion.Euler(0, 0, -30f), new Vector3(0.007f, 0.05f, 0.007f), brass, false, 2, false);
        Prim(PrimitiveType.Cube, "Handle R", t, new Vector3(0.02f, 0.11f, 0), Quaternion.Euler(0, 0, 30f), new Vector3(0.007f, 0.05f, 0.007f), brass, false, 2, false);
        var lgo = new GameObject("Lantern Light"); lgo.transform.SetParent(t, false);
        var light = lgo.AddComponent<Light>(); light.type = LightType.Point; light.range = 1.4f; light.intensity = 0.6f; light.shadows = LightShadows.None;
        var rb = go.AddComponent<Rigidbody>(); rb.mass = 0.25f; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; rb.angularDamping = 0.5f;
        var col = go.AddComponent<CapsuleCollider>(); col.radius = 0.055f; col.height = 0.2f;
        var lantern = go.AddComponent<CrystalLantern>();
        var scannerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Shop/Hazard Scanner.prefab");
        var glowShell = new SerializedObject(scannerPrefab.GetComponent<HazardScannerGadget>()).FindProperty("highlightMaterial").objectReferenceValue;
        var lso = new SerializedObject(lantern);
        lso.FindProperty("glow").objectReferenceValue = light;
        var cr = lso.FindProperty("crystalRenderers"); cr.arraySize = 3;
        cr.GetArrayElementAtIndex(0).objectReferenceValue = c1.GetComponent<Renderer>();
        cr.GetArrayElementAtIndex(1).objectReferenceValue = c2.GetComponent<Renderer>();
        cr.GetArrayElementAtIndex(2).objectReferenceValue = c3.GetComponent<Renderer>();
        lso.FindProperty("highlightMaterial").objectReferenceValue = glowShell;
        lso.ApplyModifiedPropertiesWithoutUndo();
        go.layer = 2;
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, "Assets/Prefabs/Shop/Crystal Lantern.prefab");
        Object.DestroyImmediate(go);

        var shop = Object.FindFirstObjectByType<TechShopPanel>();
        var sso = new SerializedObject(shop); sso.FindProperty("lanternPrefab").objectReferenceValue = prefab; sso.ApplyModifiedPropertiesWithoutUndo();
        var locker = Object.FindFirstObjectByType<StorageLocker>();
        if (locker != null) { var ls = new SerializedObject(locker); ls.FindProperty("lanternPrefab").objectReferenceValue = prefab; ls.ApplyModifiedPropertiesWithoutUndo(); }
        sb.AppendLine("Crystal Lantern prefab built (highlight: " + glowShell?.name + "); added to the Tech Shop ($20) and the Storage Locker");
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }

    // ================================================================== 3. MEGA-GEODES
    static OreChunk Chunk(ChunkType t) => AssetDatabase.FindAssets("t:Prefab").Select(AssetDatabase.GUIDToAssetPath)
        .Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p).GetComponent<OreChunk>()).FirstOrDefault(c => c != null && c.Type == t);

    public static string Geodes()
    {
        sb = new StringBuilder();
        foreach (var r in SceneRoots("Co-Op Mega-Geodes")) Object.DestroyImmediate(r);
        var root = new GameObject("Co-Op Mega-Geodes").transform;
        var shell = M("Assets/Materials/Mining/Geode Rock.mat"); var shellAlt = M("Assets/Materials/Mining/Geode Rock Alt.mat") ?? shell;
        var star = MakeMat("Geode Star", "Assets/Materials/Mining/Glowing Crystal.mat", new Color(0.8f, 0.4f, 1f), new Color(1.4f, 0.5f, 2.2f), 0.9f);
        var shieldMat = MakeMat("Mega-Geode Shield", "Assets/Materials/Mining/Dispenser Glass.mat", new Color(0.75f, 0.4f, 1f, 0.2f), new Color(0.5f, 0.25f, 0.9f), 0.95f);

        // shelves for the lava / void zones
        BuildShelf(root, "Zone 4 Geode Shelf", new Vector3(29.75f, -9.38f, 38.5f), new Vector3(2.3f, 0.6f, 3.0f), M("Assets/Materials/Mining/Basalt.mat"), M("Assets/Materials/Mining/Basalt Alt.mat"));
        BuildShelf(root, "Zone 5 Geode Shelf", new Vector3(33.5f, -12.38f, 23.2f), new Vector3(2.2f, 0.6f, 2.8f), M("Assets/Materials/Mining/Void Rock.mat"), M("Assets/Materials/Mining/Void Rock Alt.mat"));
        Physics.SyncTransforms();

        var defs = new[]
        {
            (zone: 3, pos: new Vector3(5.2f, -7.38f, 39.0f), hp: 60, color: new Color(0.75f, 0.35f, 1f), crystal: "Assets/Materials/Mining/Amethyst Crystal.mat", count: 16,
             loot: new[] { ChunkType.GlowingCrystal, ChunkType.Emerald, ChunkType.CutCrystal, ChunkType.CutEmerald }),
            (zone: 4, pos: new Vector3(29.6f, -9.38f, 38.5f), hp: 90, color: new Color(1f, 0.35f, 0.15f), crystal: "Assets/Materials/Mining/Ruby.mat", count: 18,
             loot: new[] { ChunkType.Emerald, ChunkType.RubyMagmaCore, ChunkType.CutEmerald, ChunkType.CutRuby }),
            (zone: 5, pos: new Vector3(33.45f, -12.38f, 23.2f), hp: 120, color: new Color(0.6f, 0.2f, 1f), crystal: "Assets/Materials/Mining/Void Glow.mat", count: 20,
             loot: new[] { ChunkType.RubyMagmaCore, ChunkType.VoidObsidian, ChunkType.CutRuby, ChunkType.RiftCore }),
            (zone: 6, pos: new Vector3(32.5f, -19.88f, 3.7f), hp: 160, color: new Color(1f, 0.92f, 0.75f), crystal: "Assets/Materials/Mining/Prismatic Core.mat", count: 22,
             loot: new[] { ChunkType.VoidObsidian, ChunkType.PrismaticStarCore, ChunkType.RiftCore, ChunkType.CutPrismaticGem }),
        };
        for (int i = 0; i < defs.Length; i++)
        {
            var d = defs[i];
            // ground the base on the floor/shelf below
            var basePos = d.pos;
            if (Physics.Raycast(d.pos + Vector3.up * 1.2f, Vector3.down, out var gh, 3f, 1, QueryTriggerInteraction.Ignore)) basePos = gh.point;
            var g = BuildGeode(root, i, d.zone, basePos, d.hp, d.color, M(d.crystal) ?? M("Assets/Materials/Mining/Amethyst Crystal.mat"), shell, shellAlt, star, shieldMat, d.loot.Select(Chunk).Where(c => c != null).ToArray(), d.count);
            var near = Object.FindObjectsByType<FallingDripstone>(FindObjectsSortMode.None).Where(f => Vector2.Distance(new Vector2(f.transform.position.x, f.transform.position.z), new Vector2(basePos.x, basePos.z)) < 1.6f).Select(f => f.name).ToList();
            sb.AppendLine($"Zone {d.zone} Mega-Geode at {basePos} HP {d.hp}, loot {string.Join("/", d.loot)} x{d.count}" + (near.Count > 0 ? "  WARNING dripstone overhead: " + string.Join(",", near) : ""));
        }

        // networked director prefab (copy of the event director's prefab: same Master Client Object NetworkObject setup)
        const string src = "Assets/Prefabs/Network/CaveEventDirector.prefab", dst = "Assets/Prefabs/Network/MegaGeodeDirector.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(dst) == null) AssetDatabase.CopyAsset(src, dst);
        var pr = PrefabUtility.LoadPrefabContents(dst);
        try
        {
            pr.name = "MegaGeodeDirector";
            var old = pr.GetComponent<CaveEventDirector>(); if (old != null) Object.DestroyImmediate(old);
            if (pr.GetComponent<MegaGeodeDirector>() == null) pr.AddComponent<MegaGeodeDirector>();
            PrefabUtility.SaveAsPrefabAsset(pr, dst);
        }
        finally { PrefabUtility.UnloadPrefabContents(pr); }
        var dirPrefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(dst);
        var fcm = Object.FindFirstObjectByType<FusionConnectionManager>();
        var fso = new SerializedObject(fcm); fso.FindProperty("megaGeodeDirectorPrefab").objectReferenceValue = dirPrefab; fso.ApplyModifiedPropertiesWithoutUndo();
        var srcNo = new SerializedObject(AssetDatabase.LoadAssetAtPath<NetworkObject>(src)); var dstNo = new SerializedObject(dirPrefab);
        sb.AppendLine($"director prefab: {dst} (NetworkObject flags {dstNo.FindProperty("Flags")?.intValue} vs event director {srcNo.FindProperty("Flags")?.intValue}); assigned to FusionConnectionManager");

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }

    static void BuildShelf(Transform root, string name, Vector3 top, Vector3 size, Material a, Material b)
    {
        var s = new GameObject(name).transform; s.SetParent(root, false);
        var rnd = new System.Random(name.GetHashCode());
        float R(float x, float y) => x + (float)rnd.NextDouble() * (y - x);
        Prim(PrimitiveType.Cube, "Shelf Slab", s, top - Vector3.up * size.y * 0.5f, Quaternion.Euler(0, R(-3, 3), 0), size, a, true);
        for (int i = 0; i < 7; i++)  // jagged rim + underside
        {
            var off = new Vector3(R(-0.5f, 0.5f) * size.x, -R(0.35f, 0.9f), R(-0.5f, 0.5f) * size.z);
            Prim(PrimitiveType.Cube, "Shelf Rock", s, top + off, Quaternion.Euler(R(-25, 25), R(0, 360), R(-25, 25)), new Vector3(R(0.6f, 1.1f), R(0.5f, 0.9f), R(0.6f, 1.1f)), i % 2 == 0 ? a : b, true);
        }
    }

    static MegaGeode BuildGeode(Transform root, int index, int zone, Vector3 basePos, int hp, Color color, Material crystalMat, Material shell, Material shellAlt, Material starMat, Material shieldMat, OreChunk[] loot, int count)
    {
        // "front" = away from the nearest wall, so both stars face open floor
        Vector3 wallDir = Vector3.forward; float best = 99f;
        for (int k = 0; k < 24; k++)
        {
            var dir = Quaternion.Euler(0, k * 15f, 0) * Vector3.forward;
            if (Physics.Raycast(basePos + Vector3.up * 0.9f, dir, out var h, 6f, 1, QueryTriggerInteraction.Ignore) && h.distance < best) { best = h.distance; wallDir = dir; }
        }
        var front = -wallDir;
        var g = new GameObject("Mega-Geode - Zone " + zone).transform; g.SetParent(root, false);
        g.SetPositionAndRotation(basePos, Quaternion.LookRotation(front));
        var rnd = new System.Random(1000 + zone);
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        Vector3 W(float x, float y, float z) => g.TransformPoint(new Vector3(x, y, z));

        var body = new GameObject("Body").transform; body.SetParent(g, false);
        // rock shell: rough boulder of rotated blocks, split open at the front/top
        for (int k = 0; k < 6; k++)
        {
            float a = k * 60f + 30f; var dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
            var p = W(0, 0, 0) + g.rotation * (dir * 0.36f) + Vector3.up * 0.32f;
            Prim(PrimitiveType.Cube, "Shell Base", body, p, g.rotation * Quaternion.Euler(R(-10, 10), a + R(-15, 15), R(-12, 12)), new Vector3(R(0.55f, 0.7f), R(0.55f, 0.7f), R(0.5f, 0.65f)), k % 2 == 0 ? shell : shellAlt, true);
        }
        for (int k = 0; k < 4; k++)
        {
            float a = k * 90f + 45f; var dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
            var p = W(0, 0, 0) + g.rotation * (dir * 0.28f) + Vector3.up * 0.82f;
            Prim(PrimitiveType.Cube, "Shell Upper", body, p, g.rotation * Quaternion.Euler(R(-18, 18), a + R(-20, 20), R(-18, 18)), new Vector3(R(0.45f, 0.6f), R(0.5f, 0.65f), R(0.42f, 0.55f)), k % 2 == 0 ? shellAlt : shell, true);
        }
        Prim(PrimitiveType.Cube, "Shell Cap", body, W(R(-0.08f, 0.08f), 1.2f, -0.1f), g.rotation * Quaternion.Euler(R(-15, 15), R(0, 90), R(-15, 15)), new Vector3(0.5f, 0.38f, 0.45f), shell, true);
        // glowing core + crystal crown bursting out of the top and the front crack
        Prim(PrimitiveType.Sphere, "Glowing Core", body, W(0, 0.75f, 0.05f), Quaternion.identity, Vector3.one * 0.5f, crystalMat, false);
        for (int k = 0; k < 14; k++)
        {
            bool top = k < 8;
            var origin = top ? W(R(-0.25f, 0.25f), 1.15f, R(-0.25f, 0.2f)) : W(R(-0.3f, 0.3f), R(0.45f, 1.0f), 0.38f);
            var outward = top ? (Vector3.up + g.rotation * new Vector3(R(-0.6f, 0.6f), 0, R(-0.6f, 0.4f))).normalized : (g.forward + Vector3.up * R(0.1f, 0.6f) + g.right * R(-0.5f, 0.5f)).normalized;
            float len = top ? R(0.35f, 0.7f) : R(0.22f, 0.4f);
            Prim(PrimitiveType.Cube, "Mega Crystal", body, origin + outward * len * 0.4f, Quaternion.FromToRotation(Vector3.up, outward) * Quaternion.Euler(0, R(0, 90), 0), new Vector3(R(0.09f, 0.15f), len, R(0.09f, 0.15f)), crystalMat, false);
        }
        Physics.SyncTransforms();

        // two purple 4-point star weak spots on the front, ~0.7 m apart at gorilla arm height
        var stars = new Transform[2]; var starRenderers = new List<Renderer>();
        for (int s = 0; s < 2; s++)
        {
            var dir = Quaternion.AngleAxis(s == 0 ? -38f : 38f, Vector3.up) * g.forward;
            var from = basePos + Vector3.up * 0.85f + dir * 1.5f;
            var surface = Physics.Raycast(from, -dir, out var sh, 1.5f, 1, QueryTriggerInteraction.Ignore) && sh.collider.transform.IsChildOf(body) ? sh.point + sh.normal * 0.02f : basePos + Vector3.up * 0.85f + dir * 0.62f;
            var st = new GameObject("Weak Spot Star " + (s == 0 ? "L" : "R")).transform; st.SetParent(g, false);
            st.SetPositionAndRotation(surface, Quaternion.LookRotation(-dir, Vector3.up));
            void Arm(string n, float angle, Vector3 size) { var a = Prim(PrimitiveType.Cube, n, st, st.position, st.rotation * Quaternion.Euler(0, 0, angle), size, starMat, false, 0, false); starRenderers.Add(a.GetComponent<Renderer>()); }
            Arm("Star Arm V", 0f, new Vector3(0.05f, 0.32f, 0.015f));
            Arm("Star Arm H", 90f, new Vector3(0.05f, 0.32f, 0.015f));
            Arm("Star Spark A", 45f, new Vector3(0.028f, 0.15f, 0.012f));
            Arm("Star Spark B", -45f, new Vector3(0.028f, 0.15f, 0.012f));
            Arm("Star Core", 45f, new Vector3(0.075f, 0.075f, 0.02f));
            stars[s] = st;
        }

        // remnant shown while regrowing
        var remnant = new GameObject("Remnant").transform; remnant.SetParent(g, false);
        Prim(PrimitiveType.Cube, "Remnant Rock", remnant, W(0, 0.12f, 0), g.rotation * Quaternion.Euler(0, 20, 0), new Vector3(0.7f, 0.24f, 0.6f), shell, true);
        for (int k = 0; k < 4; k++) Prim(PrimitiveType.Cube, "Regrowing Crystal", remnant, W(R(-0.2f, 0.2f), 0.3f, R(-0.2f, 0.2f)), Quaternion.Euler(R(-25, 25), R(0, 90), R(-25, 25)), new Vector3(0.07f, R(0.15f, 0.3f), 0.07f), crystalMat, false);
        remnant.gameObject.SetActive(false);

        // shimmering shield (visual only - no collider) + core light + label
        var shieldGo = Prim(PrimitiveType.Sphere, "Shimmer Shield", g, W(0, 0.95f, 0), Quaternion.identity, Vector3.one * 1.9f, shieldMat, false, 0, false);
        shieldGo.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        var lgo = new GameObject("Geode Core Light"); lgo.transform.SetParent(g, false); lgo.transform.position = W(0, 1.0f, 0.5f);
        var light = lgo.AddComponent<Light>(); light.type = LightType.Point; light.color = color; light.range = 4.5f; light.intensity = 1.8f; light.shadows = LightShadows.None;
        var lab = new GameObject("Geode Label"); lab.transform.SetParent(g, false); lab.transform.position = W(0, 2.45f, 0);
        var tmp = lab.AddComponent<TextMeshPro>(); tmp.alignment = TextAlignmentOptions.Center; tmp.fontSize = 0.9f; tmp.rectTransform.sizeDelta = new Vector2(1.6f, 0.6f);
        tmp.enableAutoSizing = true; tmp.fontSizeMin = 0.3f; tmp.fontSizeMax = 1.2f; tmp.color = Color.white; tmp.text = "<b>CO-OP MEGA-GEODE</b>";

        var mg = g.gameObject.AddComponent<MegaGeode>();
        var so = new SerializedObject(mg);
        so.FindProperty("index").intValue = index; so.FindProperty("zone").intValue = zone; so.FindProperty("maxHealth").intValue = hp;
        so.FindProperty("body").objectReferenceValue = body.gameObject; so.FindProperty("remnant").objectReferenceValue = remnant.gameObject;
        so.FindProperty("shield").objectReferenceValue = shieldGo.GetComponent<Renderer>();
        var sp = so.FindProperty("stars"); sp.arraySize = 2; sp.GetArrayElementAtIndex(0).objectReferenceValue = stars[0]; sp.GetArrayElementAtIndex(1).objectReferenceValue = stars[1];
        var sr = so.FindProperty("starRenderers"); sr.arraySize = starRenderers.Count; for (int k = 0; k < starRenderers.Count; k++) sr.GetArrayElementAtIndex(k).objectReferenceValue = starRenderers[k];
        so.FindProperty("label").objectReferenceValue = tmp; so.FindProperty("coreLight").objectReferenceValue = light;
        so.FindProperty("glowColor").colorValue = color;
        var lp = so.FindProperty("rewardPrefabs"); lp.arraySize = loot.Length; for (int k = 0; k < loot.Length; k++) lp.GetArrayElementAtIndex(k).objectReferenceValue = loot[k];
        so.FindProperty("rewardCount").intValue = count;
        so.ApplyModifiedPropertiesWithoutUndo();
        return mg;
    }

    public static string Save()
    {
        var s = EditorSceneManager.GetActiveScene();
        return $"saved {s.path}: {EditorSceneManager.SaveScene(s)}";
    }
}
