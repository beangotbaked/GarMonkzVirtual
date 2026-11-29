using System.Collections.Generic;
using System.Linq;
using System.Text;
using GarMonkz.Mining;
using GarMonkz.Shop;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Builds: glow materials, refined ingot/gem prefabs, the Hazard Scanner prefab, the Hub Geode Crusher & Smelting
/// Forge, the Crystal Resonance wrist button, and wires the Tech Shop. Does not save (call Save()).
public static class BuildForge
{
    const string MatDir = "Assets/Materials/Forge", MeshDir = "Assets/Meshes/Forge", RefinedDir = "Assets/Prefabs/Mining/Refined";
    const int IgnoreRaycast = 2;

    static Material Mine(string n) => AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/" + n + ".mat");

    static Material Make(string name, System.Func<Material> f)
    {
        var path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = f(); AssetDatabase.CreateAsset(m, path); return m;
    }

    static Material Lit(Color c, float metal, float smooth, Color? emission = null)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", smooth);
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
        return m;
    }

    static Material Glow(bool throughWalls, bool grid)
    {
        var m = new Material(Shader.Find("GarMonkz/GlowShell"));
        m.SetFloat("_ZTest", throughWalls ? 8f : 4f);   // Always : LessEqual
        m.SetFloat("_Cull", grid ? 0f : 2f);            // Off : Back
        m.SetFloat("_Inflate", grid ? 0f : 0.012f);
        m.SetFloat("_Fill", grid ? 0f : 0.2f);
        m.SetFloat("_GridDensity", grid ? 12f : 0f);
        m.SetFloat("_GridWidth", 0.035f);
        return m;
    }

    static Mesh SaveMesh(Mesh m, string name)
    {
        var path = MeshDir + "/" + name + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) return existing;
        m.name = name; m.RecalculateBounds(); AssetDatabase.CreateAsset(m, path); return m;
    }

    static Mesh FlatMesh(List<Vector3[]> faces)
    {
        var v = new List<Vector3>(); var t = new List<int>();
        foreach (var f in faces)
        {
            int b = v.Count; v.AddRange(f);
            for (int i = 1; i < f.Length - 1; i++) { t.Add(b); t.Add(b + i); t.Add(b + i + 1); }
        }
        var m = new Mesh(); m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    /// Trapezoid bar: 1 long (x), 0.5 wide, 0.35 tall, top face inset.
    static Mesh IngotMesh()
    {
        Vector3[] b = { new Vector3(-0.5f, 0, -0.25f), new Vector3(0.5f, 0, -0.25f), new Vector3(0.5f, 0, 0.25f), new Vector3(-0.5f, 0, 0.25f) };
        Vector3[] u = { new Vector3(-0.4f, 0.35f, -0.17f), new Vector3(0.4f, 0.35f, -0.17f), new Vector3(0.4f, 0.35f, 0.17f), new Vector3(-0.4f, 0.35f, 0.17f) };
        var faces = new List<Vector3[]> { new[] { b[0], b[1], b[2], b[3] }, new[] { u[3], u[2], u[1], u[0] } };
        for (int i = 0; i < 4; i++) { int j = (i + 1) % 4; faces.Add(new[] { b[j], b[i], u[i], u[j] }); }
        var m = FlatMesh(faces);
        var v = m.vertices; for (int i = 0; i < v.Length; i++) v[i].y -= 0.175f; m.vertices = v; m.RecalculateBounds();
        return m;
    }

    /// Brilliant-cut gem: octagonal table + crown + pavilion to a point. Unit radius.
    static Mesh GemMesh()
    {
        const int n = 8; var faces = new List<Vector3[]>();
        Vector3 P(float r, float y, int i, float off = 0f) { float a = (i + off) / n * Mathf.PI * 2f; return new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); }
        var table = Enumerable.Range(0, n).Select(i => P(0.55f, 0.35f, i, 0.5f)).Reverse().ToArray();
        faces.Add(table);
        var culet = new Vector3(0, -0.75f, 0);
        for (int i = 0; i < n; i++)
        {
            var g0 = P(1f, 0.05f, i); var g1 = P(1f, 0.05f, i + 1); var t0 = P(0.55f, 0.35f, i, 0.5f); var tm1 = P(0.55f, 0.35f, i - 1, 0.5f);
            faces.Add(new[] { g0, tm1, t0 });           // star / crown facets
            faces.Add(new[] { g0, t0, g1 });
            faces.Add(new[] { g1, g0, culet });         // pavilion
        }
        return FlatMesh(faces);
    }

    static Mesh RingMesh()
    {
        const int seg = 48; var v = new List<Vector3>(); var t = new List<int>();
        for (int i = 0; i < seg; i++)
        {
            float a = i / (float)seg * Mathf.PI * 2f; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            v.Add(d * 0.42f); v.Add(d * 0.5f);
        }
        for (int i = 0; i < seg; i++)
        {
            int a0 = i * 2, a1 = a0 + 1, b0 = (i + 1) % seg * 2, b1 = b0 + 1;
            t.AddRange(new[] { a0, b0, a1, a1, b0, b1 });
        }
        var m = new Mesh(); m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); return m;
    }

    static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat, Quaternion? rot = null, bool collider = false)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name; go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos; go.transform.localRotation = rot ?? Quaternion.identity; go.transform.localScale = localScale;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    static TextMeshPro Text(string name, Transform parent, Vector3 localPos, Quaternion localRot, string text, float size, Color color, Vector2 rect)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos; go.transform.localRotation = localRot;
        var t = go.AddComponent<TextMeshPro>();
        t.text = text; t.fontSize = size; t.color = color; t.alignment = TextAlignmentOptions.Center; t.fontStyle = FontStyles.Bold;
        t.rectTransform.sizeDelta = rect; t.textWrappingMode = TextWrappingModes.Normal;
        return t;
    }

    static void SetLayer(GameObject go, int layer) { foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer; }

    static void Set(Object o, string field, object value)
    {
        var so = new SerializedObject(o); var p = so.FindProperty(field);
        if (p == null) throw new System.Exception("no field " + field + " on " + o);
        switch (value)
        {
            case Object r: p.objectReferenceValue = r; break;
            case float f: p.floatValue = f; break;
            case int i: p.intValue = i; break;
            case Vector3 v: p.vector3Value = v; break;
            case Object[] arr: p.arraySize = arr.Length; for (int k = 0; k < arr.Length; k++) p.GetArrayElementAtIndex(k).objectReferenceValue = arr[k]; break;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    public static string Save()
    {
        AssetDatabase.SaveAssets();
        var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(sc);
        return "Saved: " + EditorSceneManager.SaveScene(sc);
    }

    public static string Build()
    {
        var sb = new StringBuilder();
        if (GameObject.Find("Mining Shop/Geode Crusher & Forge") != null) return "Already built.";
        foreach (var (parent, name) in new[] { ("Assets/Materials", "Forge"), ("Assets/Meshes", "Forge"), ("Assets/Prefabs/Mining", "Refined") })
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);

        // ---------------- materials + meshes ----------------
        var xray = Make("GlowShell X-Ray", () => Glow(true, false));
        var wave = Make("GlowShell Sonar Wave", () => Glow(false, true));
        var iron = Make("Iron Ingot", () => Lit(new Color(0.62f, 0.64f, 0.68f), 0.95f, 0.78f));
        var gold = Make("Gold Ingot", () => Lit(new Color(1f, 0.76f, 0.28f), 1f, 0.86f, new Color(0.25f, 0.16f, 0.02f)));
        var voidIngot = Make("Void Ingot", () => Lit(new Color(0.2f, 0.07f, 0.32f), 0.9f, 0.8f, new Color(0.45f, 0.1f, 0.9f)));
        var hopperGlowMat = Make("Forge Hopper Glow", () => Lit(new Color(1f, 0.45f, 0.1f), 0f, 0.4f, new Color(1f, 0.55f, 0.15f) * 1.2f));
        var furnaceGlowMat = Make("Forge Furnace Glow", () => Lit(new Color(1f, 0.3f, 0.05f), 0f, 0.2f, new Color(1f, 0.35f, 0.05f) * 3f));
        var steelDark = Make("Forge Steel", () => Lit(new Color(0.22f, 0.23f, 0.26f), 0.85f, 0.55f));
        var hazardStripe = Make("Forge Hazard Yellow", () => Lit(new Color(0.95f, 0.72f, 0.08f), 0.3f, 0.5f));
        var lensMat = Make("Scanner Lens", () => Lit(new Color(0.3f, 1f, 0.8f), 0.2f, 0.9f, new Color(0.3f, 1f, 0.8f)));
        var cellMat = Make("Scanner Cell", () => Lit(new Color(0.3f, 1f, 0.45f), 0f, 0.5f, new Color(0.3f, 1f, 0.45f)));
        var ringMat = Make("Resonance Ring", () => Lit(new Color(0.45f, 0.85f, 1f), 0f, 0.6f, new Color(0.45f, 0.85f, 1f) * 1.5f));
        var bodyMat = Mine("Machine Body") ?? steelDark; var glass = Mine("Dispenser Glass"); var dark = Mine("Drone Dark") ?? steelDark;
        var signMat = Mine("Sign Board"); var metal = Mine("Barrier Metal") ?? steelDark; var btnBase = Mine("Button Base") ?? dark; var btnCap = Mine("Button Cap") ?? hazardStripe;
        var ingotMesh = SaveMesh(IngotMesh(), "Ingot");
        var gemMesh = SaveMesh(GemMesh(), "Cut Gem");
        var ringMesh = SaveMesh(RingMesh(), "Danger Ring");

        // ---------------- refined chunk prefabs ----------------
        var gemMats = new Dictionary<ChunkType, Material>
        {
            { ChunkType.GlowingCrystal, Mine("Glowing Crystal") }, { ChunkType.Emerald, Mine("Emerald") }, { ChunkType.RubyMagmaCore, Mine("Ruby") },
            { ChunkType.PrismaticStarCore, Mine("Prismatic Core") }, { ChunkType.RiftCore, Mine("Rift Core") },
        };
        var ingotMats = new Dictionary<ChunkType, Material> { { ChunkType.Ore, iron }, { ChunkType.VoidObsidian, voidIngot }, { ChunkType.GoldenShard, gold } };
        var refined = new OreChunk[ChunkInfo.RawCount];
        for (int i = 0; i < ChunkInfo.RawCount; i++)
        {
            var raw = (ChunkType)i; var type = ChunkInfo.Refined(raw);
            string path = RefinedDir + "/" + ChunkInfo.DisplayName(type) + ".prefab";
            var existing = AssetDatabase.LoadAssetAtPath<OreChunk>(path);
            if (existing != null) { refined[i] = existing; continue; }
            var root = new GameObject(ChunkInfo.DisplayName(type));
            var rb = root.AddComponent<Rigidbody>(); rb.mass = 0.4f; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            bool ingot = ChunkInfo.IsIngot(type);
            var vis = new GameObject("Visual"); vis.transform.SetParent(root.transform, false);
            vis.AddComponent<MeshFilter>().sharedMesh = ingot ? ingotMesh : gemMesh;
            vis.AddComponent<MeshRenderer>().sharedMaterial = ingot ? ingotMats[raw] : gemMats[raw];
            var bc = root.AddComponent<BoxCollider>();
            if (ingot) { vis.transform.localScale = Vector3.one * 0.17f; bc.size = new Vector3(0.17f, 0.06f, 0.085f); }
            else { vis.transform.localScale = new Vector3(0.065f, 0.075f, 0.065f); bc.size = new Vector3(0.12f, 0.085f, 0.12f); bc.center = new Vector3(0, -0.012f, 0); }
            var oc = root.AddComponent<OreChunk>();
            var so = new SerializedObject(oc); so.FindProperty("type").intValue = (int)type; so.FindProperty("despawnSeconds").floatValue = 300f; so.ApplyModifiedPropertiesWithoutUndo();
            SetLayer(root, IgnoreRaycast);
            refined[i] = PrefabUtility.SaveAsPrefabAsset(root, path).GetComponent<OreChunk>();
            Object.DestroyImmediate(root);
        }
        sb.AppendLine("Refined prefabs: " + string.Join(", ", refined.Select(r => r.name)));

        // ---------------- Hazard Scanner prefab ----------------
        const string scannerPath = "Assets/Prefabs/Shop/Hazard Scanner.prefab";
        var scannerAsset = AssetDatabase.LoadAssetAtPath<GameObject>(scannerPath);
        if (scannerAsset == null)
        {
            var root = new GameObject("Hazard Scanner");
            var rb = root.AddComponent<Rigidbody>(); rb.mass = 0.5f; rb.interpolation = RigidbodyInterpolation.Interpolate;
            var body = root.AddComponent<BoxCollider>(); body.size = new Vector3(0.09f, 0.2f, 0.07f); body.center = new Vector3(0, 0.02f, 0);
            var vis = new GameObject("Visual").transform; vis.SetParent(root.transform, false);
            Prim(PrimitiveType.Cylinder, "Grip", vis, new Vector3(0, -0.05f, 0), new Vector3(0.04f, 0.055f, 0.04f), dark);
            Prim(PrimitiveType.Cube, "Body", vis, new Vector3(0, 0.055f, 0), new Vector3(0.085f, 0.11f, 0.05f), bodyMat);
            Prim(PrimitiveType.Cube, "Bumper", vis, new Vector3(0, 0.112f, 0), new Vector3(0.09f, 0.012f, 0.055f), hazardStripe);
            Prim(PrimitiveType.Cube, "Screen Bezel", vis, new Vector3(0, 0.07f, -0.026f), new Vector3(0.072f, 0.05f, 0.004f), dark);
            var screen = Text("Screen", vis, new Vector3(0, 0.07f, -0.0285f), Quaternion.identity, "HAZARD SCANNER", 0.07f, new Color(0.4f, 1f, 0.8f), new Vector2(0.068f, 0.045f));
            screen.fontStyle = FontStyles.Bold;
            var lens = Prim(PrimitiveType.Cylinder, "Lens", vis, new Vector3(0, 0.13f, 0), new Vector3(0.05f, 0.006f, 0.05f), lensMat);
            Prim(PrimitiveType.Cylinder, "Lens Rim", vis, new Vector3(0, 0.124f, 0), new Vector3(0.058f, 0.006f, 0.058f), steelDark);
            Prim(PrimitiveType.Cylinder, "Antenna", vis, new Vector3(0.03f, 0.16f, 0.015f), new Vector3(0.005f, 0.035f, 0.005f), steelDark);
            Prim(PrimitiveType.Sphere, "Antenna Tip", vis, new Vector3(0.03f, 0.196f, 0.015f), Vector3.one * 0.012f, lensMat);
            var cells = new Renderer[3];
            for (int c = 0; c < 3; c++) cells[c] = Prim(PrimitiveType.Cube, "Battery Cell " + (c + 1), vis, new Vector3(-0.025f + c * 0.025f, 0.03f, -0.026f), new Vector3(0.018f, 0.012f, 0.004f), cellMat).GetComponent<Renderer>();
            Prim(PrimitiveType.Cylinder, "Scan Button Base", vis, new Vector3(0, 0.08f, 0.027f), new Vector3(0.03f, 0.004f, 0.03f), btnBase, Quaternion.Euler(90, 0, 0));
            Prim(PrimitiveType.Cylinder, "Scan Button", vis, new Vector3(0, 0.08f, 0.031f), new Vector3(0.022f, 0.004f, 0.022f), btnCap, Quaternion.Euler(90, 0, 0));
            Text("Scan Label", vis, new Vector3(0, 0.055f, 0.0262f), Quaternion.Euler(0, 180, 0), "SCAN", 0.06f, Color.white, new Vector2(0.05f, 0.015f));
            var btnTrig = new GameObject("Scan Button Trigger"); btnTrig.transform.SetParent(root.transform, false); btnTrig.transform.localPosition = new Vector3(0, 0.08f, 0.034f);
            var sc = btnTrig.AddComponent<SphereCollider>(); sc.isTrigger = true; sc.radius = 0.018f;
            var lightGo = new GameObject("Lens Light"); lightGo.transform.SetParent(root.transform, false); lightGo.transform.localPosition = new Vector3(0, 0.15f, 0);
            var l = lightGo.AddComponent<Light>(); l.type = LightType.Point; l.range = 1.2f; l.intensity = 0.3f; l.shadows = LightShadows.None;
            var gadget = root.AddComponent<HazardScannerGadget>();
            Set(gadget, "highlightMaterial", xray); Set(gadget, "ringMesh", ringMesh); Set(gadget, "screen", screen);
            Set(gadget, "batteryCells", cells.Cast<Object>().ToArray()); Set(gadget, "lens", lens.GetComponent<Renderer>()); Set(gadget, "lensLight", l); Set(gadget, "scanButton", sc);
            SetLayer(root, IgnoreRaycast);
            scannerAsset = PrefabUtility.SaveAsPrefabAsset(root, scannerPath);
            Object.DestroyImmediate(root);
        }
        var panel = Object.FindFirstObjectByType<TechShopPanel>();
        Set(panel, "scannerPrefab", scannerAsset);
        sb.AppendLine("Scanner prefab: " + scannerPath);

        // ---------------- Geode Crusher & Smelting Forge (front faces west, into the Hub) ----------------
        var shop = GameObject.Find("Mining Shop").transform;
        var forge = new GameObject("Geode Crusher & Forge").transform;
        forge.SetParent(shop, true);
        forge.SetPositionAndRotation(new Vector3(4.85f, -0.88f, 2.95f), Quaternion.identity);
        var bodyT = new GameObject("Body").transform; bodyT.SetParent(forge, false);
        // chassis
        Prim(PrimitiveType.Cube, "Chassis", bodyT, new Vector3(0, 0.42f, 0), new Vector3(1.1f, 0.84f, 0.95f), bodyMat, null, true);
        Prim(PrimitiveType.Cube, "Base Plinth", bodyT, new Vector3(0, 0.04f, 0), new Vector3(1.18f, 0.08f, 1.02f), steelDark);
        for (int s = 0; s < 2; s++)
            Prim(PrimitiveType.Cube, "Hazard Stripe", bodyT, new Vector3(-0.552f, 0.1f + s * 0.68f, 0), new Vector3(0.01f, 0.04f, 0.95f), hazardStripe);
        // furnace window with the spinning grinder + glowing core behind it
        Prim(PrimitiveType.Cube, "Furnace Window Frame", bodyT, new Vector3(-0.556f, 0.38f, -0.05f), new Vector3(0.02f, 0.36f, 0.5f), steelDark);
        Prim(PrimitiveType.Cube, "Furnace Glass", bodyT, new Vector3(-0.565f, 0.38f, -0.05f), new Vector3(0.006f, 0.3f, 0.44f), glass);
        Prim(PrimitiveType.Cube, "Furnace Core Glow", bodyT, new Vector3(-0.48f, 0.38f, -0.05f), new Vector3(0.02f, 0.28f, 0.42f), furnaceGlowMat);
        var grinder = new GameObject("Grinder").transform; grinder.SetParent(bodyT, false);
        grinder.localPosition = new Vector3(-0.53f, 0.38f, -0.05f); grinder.localRotation = Quaternion.LookRotation(Vector3.left);
        Prim(PrimitiveType.Cylinder, "Grinder Drum", grinder, Vector3.zero, new Vector3(0.24f, 0.015f, 0.24f), steelDark, Quaternion.Euler(90, 0, 0));
        for (int k = 0; k < 8; k++)
        {
            float a = k * 45f * Mathf.Deg2Rad;
            Prim(PrimitiveType.Cube, "Grinder Tooth", grinder, new Vector3(Mathf.Cos(a) * 0.12f, Mathf.Sin(a) * 0.12f, -0.01f), new Vector3(0.05f, 0.025f, 0.02f), metal, Quaternion.Euler(0, 0, k * 45f));
        }
        Prim(PrimitiveType.Cylinder, "Grinder Hub", grinder, new Vector3(0, 0, -0.015f), new Vector3(0.06f, 0.01f, 0.06f), hazardStripe, Quaternion.Euler(90, 0, 0));
        var flGo = new GameObject("Furnace Light"); flGo.transform.SetParent(bodyT, false); flGo.transform.localPosition = new Vector3(-0.75f, 0.42f, -0.05f);
        var furnaceLight = flGo.AddComponent<Light>(); furnaceLight.type = LightType.Point; furnaceLight.color = new Color(1f, 0.45f, 0.12f); furnaceLight.range = 2.6f; furnaceLight.intensity = 1f; furnaceLight.shadows = LightShadows.None;
        // intake hopper (funnel) with a glowing throat
        float hy0 = 0.84f, hy1 = 1.22f;
        foreach (var (pos, rot, size) in new[]
        {
            (new Vector3(-0.25f, (hy0 + hy1) / 2, 0), Quaternion.Euler(0, 0, -32), new Vector3(0.02f, 0.45f, 0.62f)),
            (new Vector3(0.25f, (hy0 + hy1) / 2, 0), Quaternion.Euler(0, 0, 32), new Vector3(0.02f, 0.45f, 0.62f)),
            (new Vector3(0, (hy0 + hy1) / 2, -0.25f), Quaternion.Euler(32, 0, 0), new Vector3(0.62f, 0.45f, 0.02f)),
            (new Vector3(0, (hy0 + hy1) / 2, 0.25f), Quaternion.Euler(-32, 0, 0), new Vector3(0.62f, 0.45f, 0.02f)),
        })
            Prim(PrimitiveType.Cube, "Hopper Plate", bodyT, pos, size, metal, rot);
        var throat = Prim(PrimitiveType.Cube, "Hopper Glow Throat", bodyT, new Vector3(0, hy0 + 0.01f, 0), new Vector3(0.28f, 0.02f, 0.28f), hopperGlowMat);
        foreach (var x in new[] { -0.36f, 0.36f }) Prim(PrimitiveType.Cube, "Hopper Rim", bodyT, new Vector3(x, hy1, 0), new Vector3(0.03f, 0.03f, 0.75f), hazardStripe);
        foreach (var z in new[] { -0.36f, 0.36f }) Prim(PrimitiveType.Cube, "Hopper Rim", bodyT, new Vector3(0, hy1, z), new Vector3(0.75f, 0.03f, 0.03f), hazardStripe);
        // chimney
        Prim(PrimitiveType.Cylinder, "Chimney", bodyT, new Vector3(0.42f, 1.15f, 0.34f), new Vector3(0.14f, 0.32f, 0.14f), steelDark);
        Prim(PrimitiveType.Cylinder, "Chimney Cap", bodyT, new Vector3(0.42f, 1.48f, 0.34f), new Vector3(0.2f, 0.02f, 0.2f), metal);
        // output chute (slopes down to the west) + collection tray
        var chute = new GameObject("Output Chute").transform; chute.SetParent(bodyT, false);
        chute.localPosition = new Vector3(-0.78f, 0.4f, 0.3f); chute.localRotation = Quaternion.Euler(0, 0, 28);
        Prim(PrimitiveType.Cube, "Chute Floor", chute, new Vector3(0, -0.06f, 0), new Vector3(0.5f, 0.015f, 0.26f), metal, null, true);
        foreach (var z in new[] { -0.13f, 0.13f }) Prim(PrimitiveType.Cube, "Chute Wall", chute, new Vector3(0, 0, z), new Vector3(0.5f, 0.12f, 0.015f), metal, null, true);
        Prim(PrimitiveType.Cube, "Chute Mouth", bodyT, new Vector3(-0.56f, 0.55f, 0.3f), new Vector3(0.02f, 0.16f, 0.28f), dark);
        var tray = new GameObject("Output Tray").transform; tray.SetParent(bodyT, false); tray.localPosition = new Vector3(-1.2f, 0f, 0.3f);
        Prim(PrimitiveType.Cube, "Tray Floor", tray, new Vector3(0, 0.02f, 0), new Vector3(0.42f, 0.04f, 0.42f), steelDark, null, true);
        foreach (var (p, s) in new[] { (new Vector3(-0.2f, 0.07f, 0), new Vector3(0.02f, 0.1f, 0.42f)), (new Vector3(0, 0.07f, -0.2f), new Vector3(0.42f, 0.1f, 0.02f)), (new Vector3(0, 0.07f, 0.2f), new Vector3(0.42f, 0.1f, 0.02f)) })
            Prim(PrimitiveType.Cube, "Tray Lip", tray, p, s, hazardStripe, null, true);
        var spawn = new GameObject("Chute Spawn").transform; spawn.SetParent(forge, false); spawn.localPosition = new Vector3(-0.62f, 0.6f, 0.3f);
        // sparks
        var sparkGo = new GameObject("Sparks"); sparkGo.transform.SetParent(forge, false); sparkGo.transform.localPosition = new Vector3(-0.6f, 0.45f, 0f);
        sparkGo.transform.localRotation = Quaternion.LookRotation(Vector3.left + Vector3.up * 0.4f);
        var ps = sparkGo.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main; main.playOnAwake = false; main.loop = false; main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.8f); main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.01f, 0.025f); main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.3f), new Color(1f, 0.4f, 0.05f)); main.gravityModifier = 1.2f; main.maxParticles = 300; main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission; em.enabled = false;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 35f; sh.radius = 0.08f;
        var psr = sparkGo.GetComponent<ParticleSystemRenderer>(); psr.sharedMaterial = Mine("Ambient Particles (Additive)"); psr.renderMode = ParticleSystemRenderMode.Stretch; psr.velocityScale = 0.05f; psr.lengthScale = 2f;
        // audio
        var audio = forge.gameObject.AddComponent<AudioSource>(); audio.spatialBlend = 1f; audio.minDistance = 1f; audio.maxDistance = 14f; audio.playOnAwake = false;
        // display panel above the window
        Prim(PrimitiveType.Cube, "Display Board", bodyT, new Vector3(-0.558f, 0.7f, -0.05f), new Vector3(0.01f, 0.2f, 0.78f), signMat);
        var display = Text("Display", bodyT, new Vector3(-0.565f, 0.7f, -0.05f), Quaternion.Euler(0, 90, 0), "GEODE CRUSHER", 0.5f, Color.white, new Vector2(0.76f, 0.19f));
        // REFINE button (front, south side)
        var btn = new GameObject("Refine Button"); btn.transform.SetParent(forge, false);
        btn.transform.localPosition = new Vector3(-0.57f, 0.38f, -0.4f); btn.transform.localRotation = Quaternion.Euler(0, 0, 90);
        Prim(PrimitiveType.Cylinder, "Button Base", btn.transform, Vector3.zero, new Vector3(0.11f, 0.012f, 0.11f), btnBase);
        var cap = Prim(PrimitiveType.Cylinder, "Button Cap", btn.transform, new Vector3(0, 0.018f, 0), new Vector3(0.08f, 0.012f, 0.08f), btnCap);
        var bcol = btn.AddComponent<SphereCollider>(); bcol.isTrigger = true; bcol.radius = 0.05f; bcol.center = new Vector3(0, 0.03f, 0);
        var pb = btn.AddComponent<PhysicalButton>();
        Set(pb, "cap", cap.transform); Set(pb, "capRenderer", cap.GetComponent<Renderer>());
        btn.layer = IgnoreRaycast;
        Text("Refine Label", forge, new Vector3(-0.566f, 0.5f, -0.4f), Quaternion.Euler(0, 90, 0), "REFINE\n<size=60%>held items</size>", 0.35f, new Color(1f, 0.8f, 0.3f), new Vector2(0.2f, 0.1f));
        // hopper trigger on the root (Ignore Raycast so locomotion never touches it)
        var trig = forge.gameObject.AddComponent<BoxCollider>(); trig.isTrigger = true; trig.center = new Vector3(0, 1.08f, 0); trig.size = new Vector3(0.62f, 0.42f, 0.62f);
        forge.gameObject.layer = IgnoreRaycast;
        var intake = new GameObject("Intake Point").transform; intake.SetParent(forge, false); intake.localPosition = new Vector3(0, 0.8f, 0);
        foreach (var r in forge.GetComponentsInChildren<Collider>()) if (!r.isTrigger) r.gameObject.isStatic = true;

        var smelter = forge.gameObject.AddComponent<GeodeSmelter>();
        Set(smelter, "hopperTrigger", trig); Set(smelter, "intakePoint", intake); Set(smelter, "grinder", grinder); Set(smelter, "body", bodyT);
        Set(smelter, "chuteSpawn", spawn); Set(smelter, "furnaceLight", furnaceLight); Set(smelter, "hopperGlow", throat.GetComponent<Renderer>());
        Set(smelter, "sparks", ps); Set(smelter, "furnaceAudio", audio); Set(smelter, "display", display); Set(smelter, "refineButton", pb);
        Set(smelter, "refinedPrefabs", refined.Cast<Object>().ToArray());
        sb.AppendLine("Forge built at " + forge.position);

        // ---------------- Crystal Resonance wrist button (left controller) ----------------
        var player = Object.FindFirstObjectByType<GorillaLocomotion.Player>();
        var wrist = new GameObject("Resonance Wrist Button");
        wrist.transform.SetParent(player.leftHandTransform, false);
        wrist.transform.localPosition = new Vector3(0.0f, 0.03f, -0.1f);
        wrist.transform.localRotation = Quaternion.identity;
        Prim(PrimitiveType.Cylinder, "Strap", wrist.transform, new Vector3(0, -0.012f, 0), new Vector3(0.065f, 0.006f, 0.05f), dark);
        Prim(PrimitiveType.Cylinder, "Puck", wrist.transform, Vector3.zero, new Vector3(0.042f, 0.008f, 0.042f), steelDark);
        var ring = Prim(PrimitiveType.Cylinder, "Ready Ring", wrist.transform, new Vector3(0, 0.006f, 0), new Vector3(0.05f, 0.003f, 0.05f), ringMat);
        Prim(PrimitiveType.Cylinder, "Crystal Cap", wrist.transform, new Vector3(0, 0.011f, 0), new Vector3(0.026f, 0.008f, 0.026f), Mine("Glowing Crystal"));
        var wcol = wrist.AddComponent<SphereCollider>(); wcol.isTrigger = true; wcol.radius = 0.028f; wcol.center = new Vector3(0, 0.012f, 0);
        var pulse = wrist.AddComponent<CrystalResonancePulse>();
        Set(pulse, "waveMaterial", wave); Set(pulse, "highlightMaterial", xray); Set(pulse, "readyRing", ring.GetComponent<Renderer>());
        SetLayer(wrist, IgnoreRaycast);
        foreach (var r in wrist.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sb.AppendLine("Wrist button on " + player.leftHandTransform.name);

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return sb.ToString();
    }
}
