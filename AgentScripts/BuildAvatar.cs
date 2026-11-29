using System.Collections.Generic;
using System.Linq;
using System.Text;
using GarMonkz.Cosmetics;
using GarMonkz.Networking;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Stylized low-poly gorilla avatar: materials, meshes, the "Gorilla Avatar" visual prefab (head with brow / face /
/// snout / eyes / ears, barrel torso, two-bone arms, mitt hands, 5 hats, name tag), the "LocalAvatar" layer, the
/// networked NetworkPlayerPrefab upgrade (NetworkGorillaAppearance) and the local first-person avatar in the scene.
/// Run Build(), then Save().
public static class BuildAvatar
{
    const string MatDir = "Assets/Materials/Avatar", MeshDir = "Assets/Meshes/Avatar", PrefabDir = "Assets/Prefabs/Avatar";
    const string NetPrefab = "Assets/Prefabs/Network/NetworkPlayerPrefab.prefab";
    const string VisualPrefab = PrefabDir + "/Gorilla Avatar.prefab";
    static StringBuilder sb;
    static Mesh PrimitiveMesh(PrimitiveType t) { var g = GameObject.CreatePrimitive(t); var m = g.GetComponent<MeshFilter>().sharedMesh; Object.DestroyImmediate(g); return m; }

    static void Folder(string path)
    {
        var parts = path.Split('/'); var cur = parts[0];
        for (int i = 1; i < parts.Length; i++) { var next = cur + "/" + parts[i]; if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]); cur = next; }
    }

    // ------------------------------------------------------------------ layer
    public static int EnsureLayer(string name)
    {
        int existing = LayerMask.NameToLayer(name); if (existing >= 0) return existing;
        var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tm.FindProperty("layers");
        for (int i = 8; i < 32; i++)
        {
            var p = layers.GetArrayElementAtIndex(i);
            if (string.IsNullOrEmpty(p.stringValue)) { p.stringValue = name; tm.ApplyModifiedPropertiesWithoutUndo(); return i; }
        }
        return -1;
    }

    // ------------------------------------------------------------------ materials
    static Material Mat(string name, Color c, float smooth = 0.15f, Color? emission = null)
    {
        var path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ meshes
    static void Tri(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
    {
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0) { var x = b; b = c; c = x; }
        int i = v.Count; v.Add(a); v.Add(b); v.Add(c); t.Add(i); t.Add(i + 1); t.Add(i + 2);
    }

    static Mesh Save(Mesh m, string name)
    {
        var path = $"{MeshDir}/{name}.asset";
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null) { old.Clear(); EditorUtility.CopySerialized(m, old); Object.DestroyImmediate(m); return old; }
        AssetDatabase.CreateAsset(m, path); return m;
    }

    static Mesh Finish(List<Vector3> v, List<int> t, string name)
    {
        var m = new Mesh { name = name }; m.SetVertices(v); m.SetTriangles(t, 0);
        m.SetUVs(0, v.Select(p => new Vector2(p.x + p.z, p.y)).ToList());
        m.RecalculateNormals(); m.RecalculateBounds(); m.RecalculateTangents();
        return Save(m, name);
    }

    /// Faceted icosphere (radius 0.5), subdivided once: 80 triangles.
    static Mesh LowPolySphere(string name, float jitter, int seed)
    {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var p = new List<Vector3> { new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1) };
        var f = new List<int[]> { new[]{0,11,5}, new[]{0,5,1}, new[]{0,1,7}, new[]{0,7,10}, new[]{0,10,11}, new[]{1,5,9}, new[]{5,11,4}, new[]{11,10,2}, new[]{10,7,6}, new[]{7,1,8},
                                  new[]{3,9,4}, new[]{3,4,2}, new[]{3,2,6}, new[]{3,6,8}, new[]{3,8,9}, new[]{4,9,5}, new[]{2,4,11}, new[]{6,2,10}, new[]{8,6,7}, new[]{9,8,1} };
        var mid = new Dictionary<long, int>();
        int Mid(int a, int b) { long k = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; if (mid.TryGetValue(k, out var i)) return i; p.Add((p[a] + p[b]) * 0.5f); mid[k] = p.Count - 1; return p.Count - 1; }
        var f2 = new List<int[]>();
        foreach (var tri in f) { int a = Mid(tri[0], tri[1]), b = Mid(tri[1], tri[2]), c = Mid(tri[2], tri[0]); f2.Add(new[] { tri[0], a, c }); f2.Add(new[] { tri[1], b, a }); f2.Add(new[] { tri[2], c, b }); f2.Add(new[] { a, b, c }); }
        var rnd = new System.Random(seed);
        for (int i = 0; i < p.Count; i++) p[i] = p[i].normalized * 0.5f * (1f + ((float)rnd.NextDouble() - 0.5f) * jitter);
        var v = new List<Vector3>(); var tris = new List<int>();
        foreach (var tri in f2) Tri(v, tris, p[tri[0]], p[tri[1]], p[tri[2]], (p[tri[0]] + p[tri[1]] + p[tri[2]]));
        return Finish(v, tris, name);
    }

    /// Tapered 7-sided limb from y=0 (radius r0) to y=1 (radius r1), capped; absolute radii (x/z scale stays 1).
    static Mesh Limb(string name, float r0, float r1)
    {
        const int sides = 7; var v = new List<Vector3>(); var t = new List<int>();
        Vector3 R(float y, float r, int s) { float a = s / (float)sides * Mathf.PI * 2f; return new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); }
        for (int s = 0; s < sides; s++)
        {
            int s2 = (s + 1) % sides;
            var a = R(0, r0, s); var b = R(0, r0, s2); var c = R(1, r1, s2); var d = R(1, r1, s);
            var o = (a + b + c + d) * 0.25f; o.y = 0;
            Tri(v, t, a, b, c, o); Tri(v, t, a, c, d, o);
            Tri(v, t, a, b, Vector3.zero, Vector3.down); Tri(v, t, d, c, Vector3.up, Vector3.up);
        }
        return Finish(v, t, name);
    }

    /// 8-sided cone, base radius 0.5 at y=-0.5, tip at y=+0.5.
    static Mesh Cone(string name)
    {
        const int sides = 8; var v = new List<Vector3>(); var t = new List<int>();
        for (int s = 0; s < sides; s++)
        {
            float a0 = s / (float)sides * Mathf.PI * 2f, a1 = (s + 1) / (float)sides * Mathf.PI * 2f;
            var a = new Vector3(Mathf.Cos(a0) * 0.5f, -0.5f, Mathf.Sin(a0) * 0.5f); var b = new Vector3(Mathf.Cos(a1) * 0.5f, -0.5f, Mathf.Sin(a1) * 0.5f);
            Tri(v, t, a, b, new Vector3(0, 0.5f, 0), (a + b) * 0.5f + Vector3.up * 0.3f);
            Tri(v, t, a, b, new Vector3(0, -0.5f, 0), Vector3.down);
        }
        return Finish(v, t, name);
    }

    // ------------------------------------------------------------------ parts
    static Mesh sphere, sphere2, upperArm, foreArm, cone, cylinder, cube;

    static GameObject Part(string name, Transform parent, Mesh mesh, Material mat, Vector3 lp, Vector3 ls, Vector3? euler = null)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false);
        g.transform.localPosition = lp; g.transform.localScale = ls; g.transform.localEulerAngles = euler ?? Vector3.zero;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        return g;
    }

    public static string Build()
    {
        sb = new StringBuilder();
        Folder(MatDir); Folder(MeshDir); Folder(PrefabDir);
        int layer = EnsureLayer(LocalGorillaAvatar.LayerName);
        sb.AppendLine($"layer '{LocalGorillaAvatar.LayerName}' = {layer}");

        var fur = Mat("Gorilla Fur", Color.white, 0.12f);
        var skin = Mat("Gorilla Skin", new Color(0.2f, 0.16f, 0.15f), 0.3f);
        var eyeW = Mat("Gorilla Eye White", new Color(0.95f, 0.95f, 0.92f), 0.6f);
        var eyeD = Mat("Gorilla Eye Dark", new Color(0.05f, 0.04f, 0.04f), 0.8f);
        var yellow = Mat("Hat Hard Hat Yellow", new Color(1f, 0.78f, 0.12f), 0.55f);
        var lamp = Mat("Hat Lamp Glow", new Color(1f, 0.95f, 0.7f), 0.8f, new Color(2.5f, 2.2f, 1.4f));
        var dark = Mat("Hat Dark Metal", new Color(0.12f, 0.12f, 0.13f), 0.5f);
        var black = Mat("Hat Black Felt", new Color(0.06f, 0.06f, 0.07f), 0.25f);
        var red = Mat("Hat Crimson Band", new Color(0.7f, 0.06f, 0.1f), 0.3f);
        var leather = Mat("Hat Cowboy Leather", new Color(0.55f, 0.34f, 0.18f), 0.2f);
        var leatherDark = Mat("Hat Cowboy Band", new Color(0.25f, 0.15f, 0.08f), 0.3f);
        var pink = Mat("Hat Party Pink", new Color(1f, 0.35f, 0.72f), 0.4f);
        var cyanStripe = Mat("Hat Party Stripe", new Color(0.3f, 0.95f, 1f), 0.4f, new Color(0.15f, 0.5f, 0.55f));
        var pom = Mat("Hat Party Pompom", new Color(1f, 0.95f, 0.4f), 0.2f);
        var gold = Mat("Hat Crown Gold", new Color(1f, 0.78f, 0.25f), 0.85f);
        gold.SetFloat("_Metallic", 0.9f);
        var crystal = Mat("Hat Crown Crystal", new Color(0.4f, 0.95f, 1f), 0.9f, new Color(0.6f, 1.8f, 2.2f));
        var tagMat = (Material)null;

        sphere = LowPolySphere("Avatar Sphere", 0f, 1); sphere2 = LowPolySphere("Avatar Lumpy Sphere", 0.12f, 7);
        upperArm = Limb("Avatar Upper Arm", 0.068f, 0.056f); foreArm = Limb("Avatar Fore Arm", 0.058f, 0.072f);
        cone = Cone("Avatar Cone");
        cylinder = PrimitiveMesh(PrimitiveType.Cylinder); cube = PrimitiveMesh(PrimitiveType.Cube);

        // ---- visual prefab
        var root = new GameObject("Gorilla Avatar");
        var vis = root.AddComponent<GorillaAvatarVisual>();
        var furR = new List<Renderer>(); var handR = new List<Renderer>();
        Renderer F(GameObject g) { var r = g.GetComponent<Renderer>(); furR.Add(r); return r; }

        // head (origin = eye point / camera)
        var head = new GameObject("Head").transform; head.SetParent(root.transform, false);
        F(Part("Skull", head, sphere2, fur, new Vector3(0, 0.035f, -0.06f), new Vector3(0.25f, 0.25f, 0.27f)));
        F(Part("Crest", head, sphere2, fur, new Vector3(0, 0.12f, -0.09f), new Vector3(0.15f, 0.12f, 0.17f)));
        F(Part("Brow Ridge", head, sphere, fur, new Vector3(0, 0.055f, 0.045f), new Vector3(0.21f, 0.06f, 0.08f)));
        Part("Face", head, sphere, skin, new Vector3(0, 0.0f, 0.035f), new Vector3(0.17f, 0.15f, 0.09f));
        Part("Muzzle", head, sphere, skin, new Vector3(0, -0.06f, 0.06f), new Vector3(0.14f, 0.09f, 0.1f));
        foreach (var sx in new[] { -1f, 1f })
        {
            Part("Nostril", head, sphere, eyeD, new Vector3(sx * 0.022f, -0.042f, 0.108f), new Vector3(0.022f, 0.016f, 0.012f));
            Part("Eye", head, sphere, eyeW, new Vector3(sx * 0.042f, 0.022f, 0.073f), new Vector3(0.036f, 0.032f, 0.02f));
            Part("Pupil", head, sphere, eyeD, new Vector3(sx * 0.042f, 0.022f, 0.083f), new Vector3(0.019f, 0.019f, 0.008f));
            Part("Ear", head, sphere, skin, new Vector3(sx * 0.125f, 0.01f, -0.05f), new Vector3(0.03f, 0.06f, 0.05f));
        }
        Part("Mouth", head, cube, eyeD, new Vector3(0, -0.085f, 0.1f), new Vector3(0.07f, 0.006f, 0.02f), new Vector3(8, 0, 0));

        // hats (index 1..5), sitting on the skull
        var hatsRoot = new GameObject("Hats").transform; hatsRoot.SetParent(head, false); hatsRoot.localPosition = new Vector3(0, 0.135f, -0.06f);
        var hats = new GameObject[6];
        GameObject Hat(int i, string name) { var g = new GameObject(name); g.transform.SetParent(hatsRoot, false); hats[i] = g; return g; }
        { var h = Hat(1, "Miner Helmet").transform;
          Part("Dome", h, sphere, yellow, new Vector3(0, 0.0f, 0), new Vector3(0.285f, 0.2f, 0.3f));
          Part("Brim", h, cylinder, yellow, new Vector3(0, -0.035f, 0.015f), new Vector3(0.33f, 0.006f, 0.35f));
          Part("Ridge", h, cube, yellow, new Vector3(0, 0.09f, 0), new Vector3(0.035f, 0.03f, 0.24f));
          Part("Lamp Housing", h, cylinder, dark, new Vector3(0, 0.0f, 0.15f), new Vector3(0.06f, 0.02f, 0.06f), new Vector3(90, 0, 0));
          Part("Lamp Lens", h, cylinder, lamp, new Vector3(0, 0.0f, 0.172f), new Vector3(0.045f, 0.004f, 0.045f), new Vector3(90, 0, 0)); }
        { var h = Hat(2, "Party Hat").transform; h.localEulerAngles = new Vector3(-6, 0, 10);
          Part("Cone", h, cone, pink, new Vector3(0, 0.1f, 0), new Vector3(0.17f, 0.26f, 0.17f));
          Part("Stripe Low", h, cylinder, cyanStripe, new Vector3(0, 0.02f, 0), new Vector3(0.152f, 0.006f, 0.152f));
          Part("Stripe High", h, cylinder, cyanStripe, new Vector3(0, 0.11f, 0), new Vector3(0.088f, 0.006f, 0.088f));
          Part("Pompom", h, sphere2, pom, new Vector3(0, 0.235f, 0), new Vector3(0.065f, 0.065f, 0.065f)); }
        { var h = Hat(3, "Cowboy Hat").transform;
          Part("Brim", h, cylinder, leather, new Vector3(0, -0.02f, 0), new Vector3(0.46f, 0.008f, 0.4f));
          Part("Brim Curl L", h, cube, leather, new Vector3(-0.2f, 0.0f, 0), new Vector3(0.08f, 0.012f, 0.3f), new Vector3(0, 0, 28));
          Part("Brim Curl R", h, cube, leather, new Vector3(0.2f, 0.0f, 0), new Vector3(0.08f, 0.012f, 0.3f), new Vector3(0, 0, -28));
          Part("Crown", h, sphere, leather, new Vector3(0, 0.055f, 0), new Vector3(0.21f, 0.15f, 0.25f));
          Part("Dent", h, cube, leatherDark, new Vector3(0, 0.125f, 0), new Vector3(0.025f, 0.02f, 0.15f));
          Part("Band", h, cylinder, leatherDark, new Vector3(0, 0.0f, 0), new Vector3(0.215f, 0.018f, 0.255f)); }
        { var h = Hat(4, "Top Hat").transform;
          Part("Brim", h, cylinder, black, new Vector3(0, -0.025f, 0), new Vector3(0.31f, 0.007f, 0.31f));
          Part("Tube", h, cylinder, black, new Vector3(0, 0.1f, 0), new Vector3(0.2f, 0.125f, 0.2f));
          Part("Band", h, cylinder, red, new Vector3(0, 0.0f, 0), new Vector3(0.205f, 0.022f, 0.205f));
          Part("Lid", h, cylinder, black, new Vector3(0, 0.226f, 0), new Vector3(0.21f, 0.004f, 0.21f)); }
        { var h = Hat(5, "Crystal Crown").transform;
          for (int i = 0; i < 12; i++)
          {
              float a = i / 12f * 360f; var dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
              Part("Band Plate", h, cube, gold, dir * 0.105f + Vector3.up * 0.0f, new Vector3(0.058f, 0.055f, 0.012f), new Vector3(0, a, 0));
              if (i % 2 == 0)
              {
                  Part("Gold Point", h, cone, gold, dir * 0.105f + Vector3.up * 0.045f, new Vector3(0.03f, 0.05f, 0.012f), new Vector3(0, a, 0));
                  Part("Crystal", h, cone, crystal, dir * 0.098f + Vector3.up * 0.075f, new Vector3(0.026f, 0.07f, 0.026f), new Vector3(-12f, a, 0));
              }
          }
          Part("Center Crystal", h, cone, crystal, new Vector3(0, 0.075f, 0.1f), new Vector3(0.04f, 0.11f, 0.04f), new Vector3(-8, 0, 0)); }
        for (int i = 1; i < hats.Length; i++) hats[i].SetActive(false);

        // torso (origin below the head; yaw only)
        var torso = new GameObject("Torso").transform; torso.SetParent(root.transform, false);
        F(Part("Chest", torso, sphere2, fur, new Vector3(0, -0.2f, -0.02f), new Vector3(0.46f, 0.52f, 0.37f)));
        Part("Belly", torso, sphere, skin, new Vector3(0, -0.24f, 0.13f), new Vector3(0.28f, 0.33f, 0.1f));
        foreach (var sx in new[] { -1f, 1f })
        {
            F(Part("Shoulder", torso, sphere2, fur, new Vector3(sx * 0.19f, 0.07f, -0.02f), new Vector3(0.2f, 0.18f, 0.2f)));
            Part("Pec", torso, sphere, skin, new Vector3(sx * 0.08f, -0.06f, 0.15f), new Vector3(0.15f, 0.1f, 0.06f));
        }
        F(Part("Neck", torso, sphere2, fur, new Vector3(0, 0.1f, -0.04f), new Vector3(0.24f, 0.16f, 0.2f)));

        // arms + hands
        Transform Arm(string n, Mesh m) { var g = Part(n, root.transform, m, fur, Vector3.zero, Vector3.one); furR.Add(g.GetComponent<Renderer>()); return g.transform; }
        Transform Hand(string n, float side)
        {
            var h = new GameObject(n).transform; h.SetParent(root.transform, false);
            var back = Part("Hand Fur", h, sphere2, fur, new Vector3(0, 0, -0.005f), new Vector3(0.11f, 0.085f, 0.13f)); furR.Add(back.GetComponent<Renderer>()); handR.Add(back.GetComponent<Renderer>());
            handR.Add(Part("Palm", h, sphere, skin, new Vector3(-side * 0.03f, 0, 0.01f), new Vector3(0.05f, 0.07f, 0.1f)).GetComponent<Renderer>());
            for (int k = 0; k < 4; k++)
                handR.Add(Part("Knuckle", h, sphere, skin, new Vector3(-0.0f, 0.03f - k * 0.02f, 0.065f), new Vector3(0.05f, 0.022f, 0.045f), new Vector3(0, 0, 0)).GetComponent<Renderer>());
            handR.Add(Part("Thumb", h, sphere, skin, new Vector3(-side * 0.02f, 0.045f, 0.03f), new Vector3(0.035f, 0.03f, 0.05f), new Vector3(0, 0, side * 30f)).GetComponent<Renderer>());
            return h;
        }
        vis.upperArmL = Arm("Upper Arm L", upperArm); vis.foreArmL = Arm("Fore Arm L", foreArm); vis.handL = Hand("Hand L", -1f);
        vis.upperArmR = Arm("Upper Arm R", upperArm); vis.foreArmR = Arm("Fore Arm R", foreArm); vis.handR = Hand("Hand R", 1f);

        // name tag
        var tagGo = new GameObject("Name Tag"); tagGo.transform.SetParent(root.transform, false);
        var tag = tagGo.AddComponent<TextMeshPro>(); tag.text = ""; tag.alignment = TextAlignmentOptions.Center; tag.fontStyle = FontStyles.Bold;
        tag.color = new Color(1f, 0.92f, 0.97f); tag.rectTransform.sizeDelta = new Vector2(0.9f, 0.16f);
        tag.enableAutoSizing = true; tag.fontSizeMin = 0.4f; tag.fontSizeMax = 1.1f; tag.textWrappingMode = TextWrappingModes.NoWrap;
        tag.outlineWidth = 0f;

        vis.head = head; vis.torso = torso; vis.hats = hats; vis.nameTag = tag;
        vis.furRenderers = furR.ToArray(); vis.handRenderers = handR.ToArray();
        foreach (var c in root.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, VisualPrefab);
        Object.DestroyImmediate(root);
        sb.AppendLine($"Gorilla Avatar prefab: {prefab.GetComponentsInChildren<Renderer>(true).Length} renderers ({furR.Count} fur), 5 hats, name tag, 0 colliders");

        sb.AppendLine(UpgradeNetworkPrefab(prefab));
        sb.AppendLine(LocalAvatar(prefab, layer));
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }

    static string UpgradeNetworkPrefab(GameObject visualPrefab)
    {
        var root = PrefabUtility.LoadPrefabContents(NetPrefab);
        var s = new StringBuilder();
        foreach (var n in new[] { "Head/Head Mesh", "Left Hand/Left Hand Mesh", "Right Hand/Right Hand Mesh" })
        { var t = root.transform.Find(n); if (t != null) { Object.DestroyImmediate(t.gameObject); s.Append("removed " + n + "; "); } }
        var old = root.transform.Find("Gorilla Avatar"); if (old != null) Object.DestroyImmediate(old.gameObject);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(visualPrefab, root.transform);
        inst.name = "Gorilla Avatar";
        var vis = inst.GetComponent<GorillaAvatarVisual>();
        vis.headSource = root.transform.Find("Head"); vis.leftHandSource = root.transform.Find("Left Hand"); vis.rightHandSource = root.transform.Find("Right Hand");
        var app = root.GetComponent<NetworkGorillaAppearance>();
        if (app == null) app = root.AddComponent<NetworkGorillaAppearance>();
        var so = new SerializedObject(app); so.FindProperty("visual").objectReferenceValue = vis; so.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(root, NetPrefab);
        PrefabUtility.UnloadPrefabContents(root);
        var saved = AssetDatabase.LoadAssetAtPath<GameObject>(NetPrefab);
        var no = saved.GetComponent<Fusion.NetworkObject>();
        var nbs = no.NetworkedBehaviours;
        s.Append($"NetworkPlayerPrefab: Gorilla Avatar + NetworkGorillaAppearance added; NetworkObject behaviours: {(nbs == null ? "null" : string.Join(", ", nbs.Select(b => b != null ? b.GetType().Name : "null")))}");
        return s.ToString();
    }

    static string LocalAvatar(GameObject visualPrefab, int layer)
    {
        var old = GameObject.Find("Local Gorilla Avatar"); if (old != null) Object.DestroyImmediate(old);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(visualPrefab);
        inst.name = "Local Gorilla Avatar";
        var vis = inst.GetComponent<GorillaAvatarVisual>(); vis.showNameTag = false;
        var local = inst.AddComponent<LocalGorillaAvatar>();
        var p = Object.FindFirstObjectByType<GorillaLocomotion.Player>();
        var rigHands = new[] { p.leftHandFollower, p.rightHandFollower }.Select(t => t.GetComponent<Renderer>()).Where(r => r != null).ToArray();
        var so = new SerializedObject(local); var arr = so.FindProperty("rigHandRenderers"); arr.arraySize = rigHands.Length;
        for (int i = 0; i < rigHands.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = rigHands[i];
        so.ApplyModifiedPropertiesWithoutUndo();
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = vis.handRenderers.Contains(r) ? 0 : layer;
        var cam = p.headCollider.GetComponent<Camera>(); if (cam == null) cam = Camera.main;
        if (cam != null) { cam.cullingMask &= ~(1 << layer); EditorUtility.SetDirty(cam); }
        EditorSceneManager.MarkSceneDirty(inst.scene);
        return $"Local Gorilla Avatar in the scene (hands on Default, body on '{LayerMask.LayerToName(layer)}'); rig hand spheres replaced at runtime ({rigHands.Length}); VR camera culling mask excludes layer {layer} ({cam?.cullingMask})";
    }

    public static string Save() { var s = EditorSceneManager.GetActiveScene(); AssetDatabase.SaveAssets(); return $"saved {s.path}: {EditorSceneManager.SaveScene(s)}"; }
}
