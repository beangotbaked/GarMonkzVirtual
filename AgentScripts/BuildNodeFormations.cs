using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GarMonkz.Mining;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = System.Random;

/// High-detail infused ore / crystal node formations (procedural faceted meshes + PBR materials + light + sparkles)
/// for the 7 node prefabs, plus crystal spire clusters on the Co-Op Mega-Geodes. Run Build(), then Save().
public static class BuildNodeFormations
{
    const string MeshDir = "Assets/Meshes/Nodes", MatDir = "Assets/Materials/Mining/Nodes", PrefabDir = "Assets/Prefabs/Mining";

    // ------------------------------------------------------------------ mesh generation
    static void Tri(List<Vector3> v, Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
    {
        var n = Vector3.Cross(b - a, c - a);
        if (Vector3.Dot(n, (a + b + c) / 3f - inside) < 0f) { v.Add(a); v.Add(c); v.Add(b); } else { v.Add(a); v.Add(b); v.Add(c); }
    }

    static Mesh Save(string name, List<Vector3> v)
    {
        var m = new Mesh { name = name };
        var n = new Vector3[v.Count]; var uv = new Vector2[v.Count];
        for (int i = 0; i < v.Count; i += 3)
        {
            var nn = Vector3.Cross(v[i + 1] - v[i], v[i + 2] - v[i]).normalized;
            n[i] = n[i + 1] = n[i + 2] = nn;
        }
        for (int i = 0; i < v.Count; i++) uv[i] = new Vector2(v[i].x + v[i].z, v[i].y) * 0.5f;
        m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv);
        m.SetTriangles(Enumerable.Range(0, v.Count).ToArray(), 0);
        m.RecalculateBounds(); m.RecalculateTangents();
        var path = MeshDir + "/" + name + ".asset";
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null) { EditorUtility.CopySerialized(m, old); Object.DestroyImmediate(m); return old; }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    /// Hexagonal crystal spire: pivot at the base, radius 1, height 1, faceted pyramid tip.
    static Mesh HexSpire()
    {
        var v = new List<Vector3>(); var r0 = new Vector3[6]; var r1 = new Vector3[6];
        for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3f; r0[i] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); r1[i] = new Vector3(Mathf.Cos(a) * 0.88f, 0.74f, Mathf.Sin(a) * 0.88f); }
        var apex = new Vector3(0.06f, 1f, 0.03f);
        for (int i = 0; i < 6; i++)
        {
            int j = (i + 1) % 6;
            var mid = new Vector3(0f, 0.37f, 0f);
            Tri(v, r0[i], r1[i], r1[j], mid); Tri(v, r0[i], r1[j], r0[j], mid);
            Tri(v, r1[i], apex, r1[j], new Vector3(0f, 0.8f, 0f));
            Tri(v, Vector3.zero, r0[j], r0[i], new Vector3(0f, 0.5f, 0f));
        }
        return Save("Crystal Hex Spire", v);
    }

    /// Sharp irregular shard: 5-sided, twisted, off-center tip.
    static Mesh Shard()
    {
        var v = new List<Vector3>(); var rng = new Random(7); var r0 = new Vector3[5]; var r1 = new Vector3[5];
        for (int i = 0; i < 5; i++)
        {
            float a = i * Mathf.PI * 2f / 5f, rr = 0.8f + (float)rng.NextDouble() * 0.25f;
            r0[i] = new Vector3(Mathf.Cos(a) * rr, 0f, Mathf.Sin(a) * rr);
            float b = a + 0.45f; r1[i] = new Vector3(Mathf.Cos(b) * rr * 0.55f, 0.58f, Mathf.Sin(b) * rr * 0.55f);
        }
        var apex = new Vector3(0.14f, 1f, 0.08f);
        for (int i = 0; i < 5; i++)
        {
            int j = (i + 1) % 5;
            Tri(v, r0[i], r1[i], r1[j], new Vector3(0f, 0.3f, 0f)); Tri(v, r0[i], r1[j], r0[j], new Vector3(0f, 0.3f, 0f));
            Tri(v, r1[i], apex, r1[j], new Vector3(0.05f, 0.7f, 0.03f));
            Tri(v, Vector3.zero, r0[j], r0[i], new Vector3(0f, 0.5f, 0f));
        }
        return Save("Crystal Shard", v);
    }

    /// Craggy rock: displaced icosphere with deep crevices and a flat, sunk underside.
    static Mesh Rock(int seed)
    {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var verts = new List<Vector3> { new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1) };
        for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;
        var faces = new List<int[]> { new[]{0,11,5}, new[]{0,5,1}, new[]{0,1,7}, new[]{0,7,10}, new[]{0,10,11}, new[]{1,5,9}, new[]{5,11,4}, new[]{11,10,2}, new[]{10,7,6}, new[]{7,1,8}, new[]{3,9,4}, new[]{3,4,2}, new[]{3,2,6}, new[]{3,6,8}, new[]{3,8,9}, new[]{4,9,5}, new[]{2,4,11}, new[]{6,2,10}, new[]{8,6,7}, new[]{9,8,1} };
        var cache = new Dictionary<long, int>();
        int Mid(int a, int b) { long k = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; if (cache.TryGetValue(k, out var m)) return m; verts.Add(((verts[a] + verts[b]) * 0.5f).normalized); cache[k] = verts.Count - 1; return verts.Count - 1; }
        var sub = new List<int[]>();
        foreach (var f in faces) { int a = Mid(f[0], f[1]), b = Mid(f[1], f[2]), c = Mid(f[2], f[0]); sub.Add(new[] { f[0], a, c }); sub.Add(new[] { f[1], b, a }); sub.Add(new[] { f[2], c, b }); sub.Add(new[] { a, b, c }); }
        var rng = new Random(seed);
        for (int i = 0; i < verts.Count; i++)
        {
            float r = 1f + ((float)rng.NextDouble() - 0.5f) * 0.36f;
            if (rng.NextDouble() < 0.16) r *= 0.74f;                  // deep crevice
            var p = verts[i] * r;
            if (p.y < -0.3f) p.y = -0.3f + (p.y + 0.3f) * 0.15f;      // flat underside (sits sunk into the floor)
            verts[i] = p;
        }
        var v = new List<Vector3>();
        foreach (var f in sub) Tri(v, verts[f[0]], verts[f[1]], verts[f[2]], new Vector3(0f, -0.05f, 0f));
        return Save("Craggy Rock " + seed, v);
    }

    /// Angular metallic ore nugget.
    static Mesh Nugget()
    {
        var rng = new Random(31);
        var p = new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back }.Select(d => d * (0.75f + (float)rng.NextDouble() * 0.45f) + new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * 0.2f).ToArray();
        var extra = new[] { new Vector3(0.6f, 0.55f, 0.5f), new Vector3(-0.55f, -0.5f, 0.6f), new Vector3(0.5f, -0.6f, -0.55f), new Vector3(-0.6f, 0.5f, -0.5f) };
        var v = new List<Vector3>();
        int[][] f = { new[]{0,3,4}, new[]{0,4,2}, new[]{0,2,5}, new[]{0,5,3}, new[]{1,4,3}, new[]{1,2,4}, new[]{1,5,2}, new[]{1,3,5} };
        foreach (var t in f) { var c = (p[t[0]] + p[t[1]] + p[t[2]]) / 3f; var bump = c.normalized * (c.magnitude * 1.25f); Tri(v, p[t[0]], p[t[1]], bump, Vector3.zero); Tri(v, p[t[1]], p[t[2]], bump, Vector3.zero); Tri(v, p[t[2]], p[t[0]], bump, Vector3.zero); }
        _ = extra;
        return Save("Ore Nugget", v);
    }

    // ------------------------------------------------------------------ materials
    static Material Find(string name)
    {
        foreach (var g in AssetDatabase.FindAssets(name + " t:Material"))
        { var p = AssetDatabase.GUIDToAssetPath(g); if (System.IO.Path.GetFileNameWithoutExtension(p) == name) return AssetDatabase.LoadAssetAtPath<Material>(p); }
        throw new Exception("material not found: " + name);
    }

    static Material Derive(string src, string name, Action<Material> edit)
    {
        var s = Find(src); var path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(s) { name = name }; AssetDatabase.CreateAsset(m, path); } else m.CopyPropertiesFromMaterial(s);
        edit(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void Emit(Material m, Color c)
    {
        m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
    }

    static Material Spire(string src, float glow, float metal = 0.25f) => Derive(src, src + " Spire", m =>
    {
        var e = Find(src).IsKeywordEnabled("_EMISSION") ? Find(src).GetColor("_EmissionColor") : Find(src).GetColor("_BaseColor");
        Emit(m, e * glow); m.SetFloat("_Smoothness", 0.96f); m.SetFloat("_Metallic", metal);
    });

    // ------------------------------------------------------------------ node specs
    class Spec
    {
        public string prefab; public bool ore; public string rock; public Material[] spires; public Material core; public Material vein; public Color light;
        public int count; public int seed; public float lightIntensity = 1.4f;
    }

    static Mesh spireMesh, shardMesh, nuggetMesh, cubeMesh; static Mesh[] rocks;

    static GameObject Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3 scale)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localRotation = rot; go.transform.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.layer = parent.gameObject.layer;
        return go;
    }

    static Quaternion Lean(Vector3 dir, float tiltDeg, float twist)
    {
        var flat = new Vector3(dir.x, 0f, dir.z).normalized;
        var up = Vector3.up * Mathf.Cos(tiltDeg * Mathf.Deg2Rad) + flat * Mathf.Sin(tiltDeg * Mathf.Deg2Rad);
        return Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, twist, 0f);
    }

    static float R(Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

    static ParticleSystem Sparkles(Transform parent, Color c)
    {
        var go = new GameObject("Crystal Sparkles"); go.transform.SetParent(parent, false); go.transform.localPosition = new Vector3(0f, 0.4f, 0f);
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main; main.loop = true; main.startLifetime = 1.4f; main.startSpeed = 0.04f; main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
        main.startColor = new Color(c.r, c.g, c.b, 1f); main.maxParticles = 16; main.simulationSpace = ParticleSystemSimulationSpace.Local; main.playOnAwake = true; main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var em = ps.emission; em.rateOverTime = 5f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.35f;
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var pr = go.GetComponent<ParticleSystemRenderer>(); pr.sharedMaterial = Find("Ambient Particles (Additive)"); pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }

    static void BuildCrystal(Transform visual, Spec s, List<Transform> parts, List<Renderer> bases, Transform stubs)
    {
        var rng = new Random(s.seed); var rockMat = Find(s.rock);
        var baseG = new GameObject("Geode Cradle").transform; baseG.SetParent(visual, false);
        bases.Add(Part(baseG, "Cradle Plate", rocks[0], rockMat, new Vector3(0f, 0.03f, 0f), Quaternion.Euler(0f, R(rng, 0, 360), 0f), new Vector3(0.48f, 0.13f, 0.43f)).GetComponent<Renderer>());
        for (int i = 0; i < 7; i++)
        {
            float a = i * Mathf.PI * 2f / 7f + R(rng, -0.2f, 0.2f); var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var rot = Quaternion.LookRotation(dir) * Quaternion.Euler(-R(rng, 28f, 48f), 0f, R(rng, -10f, 10f));
            bases.Add(Part(baseG, "Cradle Slab", rocks[i % 3], rockMat, dir * R(rng, 0.27f, 0.33f) + Vector3.up * R(rng, 0.08f, 0.12f), rot, new Vector3(R(rng, 0.14f, 0.19f), R(rng, 0.11f, 0.16f), R(rng, 0.09f, 0.12f))).GetComponent<Renderer>());
        }
        var cr = new GameObject("Crystals").transform; cr.SetParent(visual, false);
        for (int i = 0; i < s.count; i++)
        {
            float az = i * 360f / s.count + R(rng, -12f, 12f); var dir = Quaternion.Euler(0f, az, 0f) * Vector3.forward;
            bool central = i < 3; float tilt = central ? R(rng, 0f, 12f) : R(rng, 18f, 52f);
            float len = (central ? R(rng, 0.55f, 0.8f) : R(rng, 0.32f, 0.58f)) * (1f - tilt / 90f * 0.35f);
            float rad = central ? R(rng, 0.065f, 0.085f) : R(rng, 0.045f, 0.07f);
            var basePos = dir * (0.03f + tilt / 52f * 0.15f) + Vector3.up * 0.09f;
            var mat = s.spires[i % s.spires.Length];
            parts.Add(Part(cr, "Hex Spire", spireMesh, mat, basePos, Lean(dir, tilt, R(rng, 0, 60)), new Vector3(rad, len, rad)).transform);
            if (i < 6) Part(stubs, "Cracked Stub", shardMesh, Find(s.rock), basePos, Lean(dir, tilt, 0f), new Vector3(rad * 1.1f, R(rng, 0.05f, 0.09f), rad * 1.1f));
        }
        // inner glowing core cluster
        parts.Add(Part(cr, "Glowing Core", rocks[1], s.core, new Vector3(0f, 0.14f, 0f), Quaternion.Euler(R(rng, 0, 40), R(rng, 0, 360), 0f), new Vector3(0.11f, 0.08f, 0.11f)).transform);
        for (int i = 0; i < 4; i++)
        {
            var dir = Quaternion.Euler(0f, i * 90f + R(rng, -20f, 20f), 0f) * Vector3.forward;
            parts.Add(Part(cr, "Core Spire", spireMesh, s.core, dir * 0.03f + Vector3.up * 0.12f, Lean(dir, R(rng, 5f, 28f), R(rng, 0, 60)), new Vector3(R(rng, 0.028f, 0.04f), R(rng, 0.14f, 0.24f), R(rng, 0.028f, 0.04f))).transform);
        }
        // base splinters jutting outward
        for (int i = 0; i < 7; i++)
        {
            var dir = Quaternion.Euler(0f, i * 360f / 7f + R(rng, 10f, 40f), 0f) * Vector3.forward;
            parts.Add(Part(cr, "Base Splinter", shardMesh, s.spires[(i + 1) % s.spires.Length], dir * R(rng, 0.33f, 0.44f) + Vector3.up * 0.03f, Lean(dir, R(rng, 58f, 78f), R(rng, 0, 90)), new Vector3(R(rng, 0.025f, 0.04f), R(rng, 0.07f, 0.16f), R(rng, 0.025f, 0.04f))).transform);
        }
        // glowing veins in the cradle (magma / gold)
        if (s.vein != null)
            for (int i = 0; i < 5; i++)
            {
                var dir = Quaternion.Euler(0f, i * 72f + R(rng, -15f, 15f), 0f) * Vector3.forward;
                parts.Add(Part(cr, "Vein", cubeMesh, s.vein, dir * 0.24f + Vector3.up * 0.1f, Quaternion.LookRotation(dir) * Quaternion.Euler(-14f, 0f, 0f), new Vector3(0.018f, 0.012f, 0.24f)).transform);
            }
        for (int i = 0; i < 3; i++) { var dir = Quaternion.Euler(0f, R(rng, 0, 360), 0f) * Vector3.forward; Part(stubs, "Rubble", rocks[2], Find(s.rock), dir * R(rng, 0.1f, 0.22f) + Vector3.up * 0.1f, Quaternion.Euler(R(rng, 0, 360), R(rng, 0, 360), 0f), Vector3.one * R(rng, 0.04f, 0.07f)); }
    }

    static void BuildOre(Transform visual, Spec s, List<Transform> parts, List<Renderer> bases, Transform stubs)
    {
        var rng = new Random(s.seed); var rockMat = Find(s.rock);
        var baseG = new GameObject("Stone Matrix").transform; baseG.SetParent(visual, false);
        var mainC = new Vector3(0f, 0.1f, 0f); var mainS = new Vector3(0.5f, 0.27f, 0.44f);
        bases.Add(Part(baseG, "Matrix Main", rocks[0], rockMat, mainC, Quaternion.Euler(0f, 20f, 0f), mainS).GetComponent<Renderer>());
        bases.Add(Part(baseG, "Matrix Boulder", rocks[1], rockMat, new Vector3(0.2f, 0.08f, -0.13f), Quaternion.Euler(10f, 80f, 0f), new Vector3(0.3f, 0.22f, 0.27f)).GetComponent<Renderer>());
        bases.Add(Part(baseG, "Matrix Boulder", rocks[2], rockMat, new Vector3(-0.22f, 0.06f, 0.15f), Quaternion.Euler(-8f, 200f, 0f), new Vector3(0.22f, 0.16f, 0.2f)).GetComponent<Renderer>());
        for (int i = 0; i < 3; i++) bases.Add(Part(baseG, "Rock Ridge", rocks[i], rockMat, new Vector3(R(rng, -0.12f, 0.12f), 0.27f, R(rng, -0.1f, 0.1f)), Quaternion.Euler(R(rng, -12f, 12f), R(rng, 0, 180), R(rng, -15f, 15f)), new Vector3(0.34f, 0.06f, 0.09f)).GetComponent<Renderer>());
        var ore = new GameObject("Ore").transform; ore.SetParent(visual, false);
        for (int i = 0; i < 8; i++)
        {
            var d = Quaternion.Euler(0f, i * 45f + R(rng, -15f, 15f), 0f) * Vector3.forward; d = (d + Vector3.up * R(rng, 0.25f, 1.2f)).normalized;
            var p = mainC + Vector3.Scale(d, mainS) * 0.9f;
            float sz = R(rng, 0.06f, 0.13f);
            parts.Add(Part(ore, "Ore Chunk", nuggetMesh, s.spires[0], p, Quaternion.Euler(R(rng, 0, 360), R(rng, 0, 360), R(rng, 0, 360)), new Vector3(sz, sz * R(rng, 0.7f, 1.3f), sz)).transform);
            if (i < 4) Part(stubs, "Empty Socket", nuggetMesh, rockMat, p, Quaternion.Euler(R(rng, 0, 360), R(rng, 0, 360), 0f), Vector3.one * sz * 0.6f);
        }
        for (int i = 0; i < 4; i++)
        {
            var d = Quaternion.Euler(0f, i * 90f + R(rng, -20f, 20f), 0f) * Vector3.forward; var n = (d * 0.8f + Vector3.up).normalized;
            var p = mainC + Vector3.Scale(n, mainS) * 0.97f; var tan = Vector3.Cross(n, Quaternion.Euler(0f, R(rng, 0, 180), 0f) * Vector3.right).normalized;
            parts.Add(Part(ore, "Mineral Vein", cubeMesh, s.vein, p, Quaternion.LookRotation(tan, n), new Vector3(0.016f, 0.01f, R(rng, 0.2f, 0.32f))).transform);
        }
    }

    static string BuildPrefab(Spec s)
    {
        var path = PrefabDir + "/" + s.prefab + ".prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var node = root.GetComponent<OreNode>();
            var visual = (Transform)new SerializedObject(node).FindProperty("visual").objectReferenceValue ?? root.transform;
            for (int i = visual.childCount - 1; i >= 0; i--) Object.DestroyImmediate(visual.GetChild(i).gameObject);
            foreach (var c in visual.GetComponents<NodeFormation>()) Object.DestroyImmediate(c);
            var parts = new List<Transform>(); var bases = new List<Renderer>();
            var stubs = new GameObject("Broken Stubs").transform; stubs.SetParent(visual, false);
            if (s.ore) BuildOre(visual, s, parts, bases, stubs); else BuildCrystal(visual, s, parts, bases, stubs);
            int pieces = parts.Count + bases.Count;
            // merge into one renderer per material: the break-off group grows back as one cluster
            var partsGroup = visual.Find(s.ore ? "Ore" : "Crystals"); var baseGroup = visual.Find(s.ore ? "Stone Matrix" : "Geode Cradle");
            Merge(partsGroup, s.prefab + " Parts"); bases = Merge(baseGroup, s.prefab + " Base"); Merge(stubs, s.prefab + " Stubs");
            parts = new List<Transform> { partsGroup };
            stubs.gameObject.SetActive(false);
            Light light = null; ParticleSystem sparkles = null;
            if (!s.ore)
            {
                var lg = new GameObject("Crystal Light"); lg.transform.SetParent(visual, false); lg.transform.localPosition = new Vector3(0f, 0.35f, 0f);
                light = lg.AddComponent<Light>(); light.type = LightType.Point; light.color = s.light; light.intensity = s.lightIntensity; light.range = 3.2f; light.shadows = LightShadows.None;
                sparkles = Sparkles(visual, s.light);
            }
            var f = visual.gameObject.AddComponent<NodeFormation>();
            var so = new SerializedObject(f);
            var bp = so.FindProperty("breakParts"); bp.arraySize = parts.Count; for (int i = 0; i < parts.Count; i++) bp.GetArrayElementAtIndex(i).objectReferenceValue = parts[i];
            var br = so.FindProperty("baseRenderers"); br.arraySize = bases.Count; for (int i = 0; i < bases.Count; i++) br.GetArrayElementAtIndex(i).objectReferenceValue = bases[i];
            so.FindProperty("brokenStubs").objectReferenceValue = stubs.gameObject;
            so.FindProperty("glowLight").objectReferenceValue = light;
            so.FindProperty("lightIntensity").floatValue = s.lightIntensity;
            so.FindProperty("sparkles").objectReferenceValue = sparkles;
            so.ApplyModifiedPropertiesWithoutUndo();
            int tris = visual.GetComponentsInChildren<MeshFilter>(true).Sum(m => m.sharedMesh.triangles.Length / 3);
            PrefabUtility.SaveAsPrefabAsset(root, path);
            int renderers = visual.GetComponentsInChildren<MeshRenderer>(true).Length;
            return $"{s.prefab}: {pieces} pieces merged into {renderers} renderers; break-off ({(s.ore ? "ore chunks + veins" : s.count + " hex spires + core cluster + splinters" + (s.vein != null ? " + veins" : ""))}), {bases.Count} base rocks, {tris} triangles{(light != null ? ", light " + ColorUtility.ToHtmlStringRGB(s.light) : "")}";
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    /// Combines every mesh under <paramref name="group"/> into one renderer per material (far fewer draw calls on Quest).
    static List<Renderer> Merge(Transform group, string assetPrefix)
    {
        var made = new List<Renderer>();
        var filters = group.GetComponentsInChildren<MeshFilter>(true).Where(f => f.transform != group).ToArray();
        foreach (var byMat in filters.GroupBy(f => f.GetComponent<MeshRenderer>().sharedMaterial))
        {
            var ci = byMat.Select(f => new CombineInstance { mesh = f.sharedMesh, transform = group.worldToLocalMatrix * f.transform.localToWorldMatrix }).ToArray();
            var m = new Mesh { name = assetPrefix + " " + byMat.Key.name };
            m.CombineMeshes(ci, true, true);
            m.RecalculateBounds();
            var path = MeshDir + "/" + m.name.Replace("/", "-") + ".asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old != null) { EditorUtility.CopySerialized(m, old); Object.DestroyImmediate(m); m = old; } else AssetDatabase.CreateAsset(m, path);
            var go = new GameObject(group.name + " (" + byMat.Key.name + ")"); go.transform.SetParent(group, false); go.layer = group.gameObject.layer;
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = byMat.Key; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            made.Add(r);
        }
        foreach (var f in filters) Object.DestroyImmediate(f.gameObject);
        return made;
    }

    // ------------------------------------------------------------------ mega-geodes
    static string DecorateGeodes(Dictionary<int, Material> zoneSpire, Dictionary<int, Material> zoneCore)
    {
        var sb = new StringBuilder();
        foreach (var g in Object.FindObjectsByType<MegaGeode>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var so = new SerializedObject(g); var body = ((GameObject)so.FindProperty("body").objectReferenceValue).transform; int zone = so.FindProperty("zone").intValue;
            var old = body.Find("Infused Crystal Spires"); if (old != null) Object.DestroyImmediate(old.gameObject);
            var grp = new GameObject("Infused Crystal Spires").transform; grp.SetParent(body, false);
            var spire = zoneSpire.TryGetValue(zone, out var sm) ? sm : zoneSpire[3]; var core = zoneCore.TryGetValue(zone, out var cm) ? cm : zoneCore[3];
            var rng = new Random(100 + zone);
            for (int i = 0; i < 12; i++)
            {
                float az = i * 30f + R(rng, -10f, 10f); var dir = Quaternion.Euler(0f, az, 0f) * Vector3.forward; float h = R(rng, 0.35f, 1.15f);
                var p = dir * (0.58f - (h - 0.35f) * 0.18f) + Vector3.up * h;
                Part(grp, "Geode Spire", spireMesh, i % 4 == 0 ? core : spire, p, Lean(dir, R(rng, 35f, 70f), R(rng, 0, 60)), new Vector3(R(rng, 0.05f, 0.09f), R(rng, 0.3f, 0.6f), R(rng, 0.05f, 0.09f)));
            }
            for (int i = 0; i < 9; i++)
            {
                var dir = Quaternion.Euler(0f, i * 40f + R(rng, 0f, 20f), 0f) * Vector3.forward;
                Part(grp, "Geode Splinter", shardMesh, spire, dir * R(rng, 0.72f, 0.92f) + Vector3.up * 0.04f, Lean(dir, R(rng, 60f, 80f), R(rng, 0, 90)), new Vector3(R(rng, 0.03f, 0.05f), R(rng, 0.12f, 0.24f), R(rng, 0.03f, 0.05f)));
            }
            Merge(grp, "Geode Z" + zone + " Spires");
            EditorUtility.SetDirty(g.gameObject);
            sb.AppendLine($"{g.name} (zone {zone}): +12 spires, +9 splinters merged into {grp.childCount} renderers (no colliders, hidden with the body when shattered)");
        }
        return sb.ToString();
    }

    public static string Build()
    {
        var sb = new StringBuilder();
        foreach (var d in new[] { "Assets/Meshes", MeshDir, "Assets/Materials/Mining", MatDir })
            if (!AssetDatabase.IsValidFolder(d)) { var i = d.LastIndexOf('/'); AssetDatabase.CreateFolder(d.Substring(0, i), d.Substring(i + 1)); }
        spireMesh = HexSpire(); shardMesh = Shard(); nuggetMesh = Nugget(); rocks = new[] { Rock(11), Rock(23), Rock(37) };
        var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube); cubeMesh = tmp.GetComponent<MeshFilter>().sharedMesh; Object.DestroyImmediate(tmp);

        var oreMetal = Derive("Ore Crystal", "Ore Metal", m => { m.SetColor("_BaseColor", new Color(0.86f, 0.58f, 0.24f)); m.SetFloat("_Metallic", 0.88f); m.SetFloat("_Smoothness", 0.58f); });
        var oreVein = Derive("Ore Crystal", "Ore Vein", m => { Emit(m, new Color(1.1f, 0.5f, 0.1f)); m.SetFloat("_Smoothness", 0.8f); });
        var cyan = Spire("Glowing Crystal", 0.45f); var deep = Spire("Deep Crystal", 0.45f); var emerald = Spire("Emerald", 0.45f);
        var ruby = Spire("Ruby", 0.4f, 0.3f);
        var voidSpire = Derive("Obsidian", "Obsidian Spire", m => { Emit(m, new Color(0.45f, 0.1f, 0.9f) * 0.9f); m.SetFloat("_Smoothness", 0.98f); m.SetFloat("_Metallic", 0.45f); });
        var prism = Enumerable.Range(0, 6).Select(i => Spire("Prismatic " + i, 0.5f, 0.2f)).ToArray();
        var gold = Find("Vault Gold");

        var specs = new[]
        {
            new Spec { prefab = "OreNode", ore = true, rock = "Ore Rock", spires = new[] { oreMetal }, vein = oreVein, seed = 5 },
            new Spec { prefab = "CrystalNode", rock = "Cave Rock", spires = new[] { cyan }, core = Find("Glowing Crystal"), light = new Color(0.35f, 0.9f, 1f), count = 10, seed = 1 },
            new Spec { prefab = "DeepCrystalNode", rock = "Cave Rock", spires = new[] { deep, deep, cyan }, core = Find("Deep Crystal"), light = new Color(0.65f, 0.45f, 1f), count = 11, seed = 2 },
            new Spec { prefab = "EmeraldClusterNode", rock = "Geode Rock", spires = new[] { emerald }, core = Find("Emerald"), light = new Color(0.15f, 1f, 0.45f), count = 12, seed = 3 },
            new Spec { prefab = "RubyMagmaCoreNode", rock = "Basalt", spires = new[] { ruby }, core = Find("Magma Glow"), vein = Find("Magma Glow"), light = new Color(1f, 0.35f, 0.12f), count = 12, seed = 4, lightIntensity = 1.6f },
            new Spec { prefab = "VoidObsidianNode", rock = "Basalt", spires = new[] { voidSpire }, core = Find("Void Glow"), light = new Color(0.6f, 0.25f, 1f), count = 13, seed = 6, lightIntensity = 1.6f },
            new Spec { prefab = "PrismaticStarCoreNode", rock = "Cave Rock", spires = prism, core = Find("Prismatic Core"), vein = gold, light = new Color(1f, 0.92f, 0.8f), count = 14, seed = 7, lightIntensity = 1.8f },
        };
        foreach (var s in specs) sb.AppendLine(BuildPrefab(s));
        sb.Append(DecorateGeodes(new Dictionary<int, Material> { { 3, emerald }, { 4, ruby }, { 5, voidSpire }, { 6, prism[0] } },
                                 new Dictionary<int, Material> { { 3, Find("Emerald") }, { 4, Find("Magma Glow") }, { 5, Find("Void Glow") }, { 6, Find("Prismatic Core") } }));
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return sb.ToString();
    }

    public static string SaveScene() { AssetDatabase.SaveAssets(); var s = UnityEngine.SceneManagement.SceneManager.GetActiveScene(); return "saved " + s.path + " " + EditorSceneManager.SaveScene(s); }
}
