using System.Collections.Generic;
using System.Linq;
using System.Text;
using GarMonkz.Cosmetics;
using GarMonkz.Overworld;
using GarMonkz.Shop;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// COSMETICS OUTPOST: a floating sky sanctuary far from everything (centre 600, 120, 600) - four grassy islands with
/// rocky undersides joined by rope-railed boardwalks, climbable cherry + oak trees, lantern-lit gazebos, a pavilion
/// with a real-time mirror next to a Cosmetics tech panel, a return portal to the Overworld Pillar, a cloud sea, petals,
/// fireflies and a fall catcher. Also converts the Overworld Pillar's "??? (Sealed 1)" portal into a glowing pink
/// COSMETICS portal. Everything walkable is on the Default layer (GorillaLocomotion). Run Build(), then Save().
public static class BuildOutpost
{
    static readonly Vector3 C = new Vector3(600f, 120f, 600f);
    const string MatDir = "Assets/Materials/Outpost";
    static StringBuilder sb;
    static Mesh PrimitiveMesh(PrimitiveType t) { var g = GameObject.CreatePrimitive(t); var m = g.GetComponent<MeshFilter>().sharedMesh; Object.DestroyImmediate(g); return m; }
    static Transform root;
    static System.Random rnd;
    static Mesh[] rocks; static Mesh lumpy, sphere, limb, cone, cylinder, cube, quad;

    static float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
    static void Static(GameObject g) => GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.BatchingStatic);

    static Material Mat(string name, Color c, float smooth = 0.2f, Color? emission = null, bool unlit = false)
    {
        var path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c); if (!unlit) { m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f); }
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
        m.enableInstancing = true; EditorUtility.SetDirty(m); return m;
    }

    static GameObject Obj(string name, Transform parent, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3 scale, int collider = 0)
    {
        // collider: 0 none, 1 box, 2 convex mesh, 3 mesh
        var g = new GameObject(name); g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, rot); g.transform.localScale = scale;
        g.AddComponent<MeshFilter>().sharedMesh = mesh; g.AddComponent<MeshRenderer>().sharedMaterial = mat;
        if (collider == 1) g.AddComponent<BoxCollider>();
        else if (collider >= 2) { var mc = g.AddComponent<MeshCollider>(); mc.sharedMesh = mesh; mc.convex = collider == 2; }
        g.layer = 0; Static(g); return g;
    }

    static Transform Group(string name, Transform parent) { var t = new GameObject(name).transform; t.SetParent(parent, false); return t; }

    static Light Lamp(Transform parent, Vector3 pos, Color c, float intensity, float range)
    {
        var g = new GameObject("Lantern Light"); g.transform.SetParent(parent, false); g.transform.position = pos;
        var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range; l.shadows = LightShadows.None;
        g.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>(); return l;
    }

    static Vector3 Ground(Vector3 p, float above = 0f)
    {
        Physics.SyncTransforms();
        if (Physics.Raycast(new Vector3(p.x, C.y + 30f, p.z), Vector3.down, out var h, 80f, ~0, QueryTriggerInteraction.Ignore)) return h.point + Vector3.up * above;
        return new Vector3(p.x, C.y, p.z);
    }

    // ------------------------------------------------------------------ materials
    static Material grass, grassDark, rock, plank, woodDark, bark, blossom, blossomDeep, oak, oakLight, rope, paper, gold, roofRed, cloud, mirrorMat, stone, pinkCrystal;

    static void Materials()
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Outpost");
        grass = Mat("Outpost Grass", new Color(0.42f, 0.7f, 0.33f), 0.08f);
        grassDark = Mat("Outpost Grass Edge", new Color(0.3f, 0.52f, 0.25f), 0.08f);
        rock = Mat("Outpost Island Rock", new Color(0.55f, 0.48f, 0.44f), 0.12f);
        plank = Mat("Outpost Plank", new Color(0.62f, 0.42f, 0.24f), 0.2f);
        woodDark = Mat("Outpost Dark Wood", new Color(0.33f, 0.2f, 0.12f), 0.25f);
        bark = Mat("Outpost Bark", new Color(0.36f, 0.25f, 0.18f), 0.1f);
        blossom = Mat("Outpost Cherry Blossom", new Color(1f, 0.72f, 0.84f), 0.15f, new Color(0.12f, 0.05f, 0.08f));
        blossomDeep = Mat("Outpost Cherry Blossom Deep", new Color(0.95f, 0.52f, 0.72f), 0.15f);
        oak = Mat("Outpost Oak Leaves", new Color(0.3f, 0.56f, 0.24f), 0.1f);
        oakLight = Mat("Outpost Oak Leaves Light", new Color(0.45f, 0.68f, 0.3f), 0.1f);
        rope = Mat("Outpost Rope", new Color(0.78f, 0.66f, 0.46f), 0.1f);
        paper = Mat("Outpost Lantern Paper", new Color(1f, 0.82f, 0.55f), 0.3f, new Color(2.4f, 1.5f, 0.6f));
        gold = Mat("Outpost Gold Trim", new Color(1f, 0.8f, 0.35f), 0.8f); gold.SetFloat("_Metallic", 0.85f);
        roofRed = Mat("Outpost Roof", new Color(0.62f, 0.16f, 0.2f), 0.3f);
        cloud = Mat("Outpost Cloud", new Color(1f, 0.97f, 0.98f), 0.05f, new Color(0.35f, 0.32f, 0.36f));
        stone = Mat("Outpost Path Stone", new Color(0.72f, 0.7f, 0.66f), 0.15f);
        pinkCrystal = Mat("Outpost Pink Crystal", new Color(1f, 0.55f, 0.85f), 0.9f, new Color(1.8f, 0.5f, 1.3f));
        mirrorMat = Mat("Outpost Mirror Surface", Color.white, 0f, null, true);
    }

    // ------------------------------------------------------------------ islands
    static float IslandH(float x, float z, float seed) => (Mathf.PerlinNoise(x / 9f + seed, z / 9f - seed) - 0.5f) * 0.45f + (Mathf.PerlinNoise(x / 3.3f - seed, z / 3.3f + seed) - 0.5f) * 0.12f;

    static Transform Island(string name, Vector3 c, float radius, float seed)
    {
        var g = Group(name, root);
        const int segs = 56; int rings = Mathf.CeilToInt(radius / 1.1f);
        float RimR(float th) => radius * (1f + 0.09f * (Mathf.PerlinNoise(Mathf.Cos(th) * 1.3f + seed, Mathf.Sin(th) * 1.3f + seed) - 0.5f) * 2f);
        Vector3 P(int ring, int s)
        {
            float th = s / (float)segs * Mathf.PI * 2f, f = ring / (float)rings, r = RimR(th) * f;
            float x = Mathf.Cos(th) * r, z = Mathf.Sin(th) * r;
            float h = IslandH(x + c.x, z + c.z, seed) - 0.45f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.82f, 1f, f));
            return c + new Vector3(x, h, z);
        }
        var v = new List<Vector3>(); var t = new List<int>();
        void Tri(Vector3 a, Vector3 b, Vector3 d, Vector3 o) { if (Vector3.Dot(Vector3.Cross(b - a, d - a), o) < 0) { var x = b; b = d; d = x; } int i = v.Count; v.Add(a); v.Add(b); v.Add(d); t.Add(i); t.Add(i + 1); t.Add(i + 2); }
        for (int s = 0; s < segs; s++)
        {
            int s2 = (s + 1) % segs;
            Tri(P(0, 0), P(1, s), P(1, s2), Vector3.up);
            for (int ring = 1; ring < rings; ring++) { Tri(P(ring, s), P(ring + 1, s), P(ring + 1, s2), Vector3.up); Tri(P(ring, s), P(ring + 1, s2), P(ring, s2), Vector3.up); }
        }
        var top = MeshFrom(v, t, name + " Top");
        Obj("Grass Top", g, top, grass, Vector3.zero, Quaternion.identity, Vector3.one, 3);
        // earthy skirt around the rim (also a collider, so nobody slips through the edge)
        var sv = new List<Vector3>(); var st = new List<int>(); v = sv; t = st;
        for (int s = 0; s < segs; s++)
        {
            int s2 = (s + 1) % segs; var a = P(rings, s); var b = P(rings, s2); var out1 = (a - c); out1.y = 0;
            Tri(a, b, b - Vector3.up * 1.6f, out1); Tri(a, b - Vector3.up * 1.6f, a - Vector3.up * 1.6f, out1);
        }
        Obj("Earth Skirt", g, MeshFrom(sv, st, name + " Skirt"), grassDark, Vector3.zero, Quaternion.identity, Vector3.one, 3);
        // rocky underside: rings of big rocks tapering to a point (climbable)
        var under = Group("Rocky Underside", g);
        float depth = radius * 0.85f;
        for (float d = 1.2f; d < depth; d += R(1.6f, 2.4f))
        {
            float rr = radius * Mathf.Lerp(0.92f, 0.1f, d / depth); int n = Mathf.Max(1, Mathf.RoundToInt(2f * Mathf.PI * rr / R(3.5f, 5f)));
            for (int k = 0; k < n; k++)
            {
                float th = (k + R(0f, 0.6f)) / n * Mathf.PI * 2f; float sz = Mathf.Lerp(5.5f, 3f, d / depth) * R(0.8f, 1.25f);
                var p = c + new Vector3(Mathf.Cos(th) * rr, -d - sz * 0.15f, Mathf.Sin(th) * rr);
                Obj("Underside Rock", under, rocks[rnd.Next(rocks.Length)], rock, p, Quaternion.Euler(R(-25, 25), R(0, 360), R(-25, 25)), new Vector3(sz, sz * R(0.7f, 1.1f), sz), 2);
            }
        }
        // a few glowing crystals hanging under the island
        for (int k = 0; k < Mathf.RoundToInt(radius / 3f); k++)
        {
            float th = R(0, Mathf.PI * 2f), rr = R(0.2f, 0.6f) * radius, len = R(1.2f, 2.8f);
            var p = c + new Vector3(Mathf.Cos(th) * rr, -depth * R(0.45f, 0.75f) - len * 0.5f, Mathf.Sin(th) * rr);
            Obj("Hanging Crystal", under, cone, pinkCrystal, p, Quaternion.Euler(180f + R(-12, 12), R(0, 360), R(-12, 12)), new Vector3(len * 0.3f, len, len * 0.3f));
        }
        // boulders + flowers on top
        var deco = Group("Boulders & Flowers", g);
        for (int k = 0; k < Mathf.RoundToInt(radius * 0.6f); k++)
        {
            float th = R(0, Mathf.PI * 2f), rr = R(0.75f, 0.92f) * radius, sz = R(0.6f, 1.6f);
            var p = c + new Vector3(Mathf.Cos(th) * rr, 0, Mathf.Sin(th) * rr); p.y = c.y + IslandH(p.x, p.z, seed) - 0.3f;
            Obj("Boulder", deco, rocks[rnd.Next(rocks.Length)], rock, p, Quaternion.Euler(R(-20, 20), R(0, 360), R(-20, 20)), new Vector3(sz, sz * 0.7f, sz), 2);
        }
        sb.AppendLine($"island {name}: radius {radius} at {c}");
        return g;
    }

    static Mesh MeshFrom(List<Vector3> v, List<int> t, string name)
    {
        var m = new Mesh { name = name }; if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.SetVertices(v); m.SetTriangles(t, 0); m.SetUVs(0, v.Select(p => new Vector2(p.x, p.z) / 3f).ToList());
        m.RecalculateNormals(); m.RecalculateBounds();
        if (!AssetDatabase.IsValidFolder("Assets/Meshes/Outpost")) AssetDatabase.CreateFolder("Assets/Meshes", "Outpost");
        var path = $"Assets/Meshes/Outpost/{name}.asset";
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path); if (old != null) { old.Clear(); EditorUtility.CopySerialized(m, old); Object.DestroyImmediate(m); return old; }
        AssetDatabase.CreateAsset(m, path); return m;
    }

    // ------------------------------------------------------------------ boardwalk
    static void Boardwalk(string name, Vector3 a, Vector3 b)
    {
        var g = Group(name, root);
        a = Ground(a); b = Ground(b);
        var d = b - a; float len = d.magnitude; var dir = d / len; var flat = new Vector3(dir.x, 0, dir.z).normalized;
        var rot = Quaternion.LookRotation(dir, Vector3.up); var side = Vector3.Cross(Vector3.up, flat);
        // walking surface: one smooth collider; planks are visual
        var deck = new GameObject("Deck Collider"); deck.transform.SetParent(g, false);
        deck.transform.SetPositionAndRotation((a + b) * 0.5f + Vector3.up * 0.06f, rot); var bc = deck.AddComponent<BoxCollider>(); bc.size = new Vector3(2.2f, 0.12f, len + 0.6f);
        for (float s = 0.1f; s < len + 0.2f; s += 0.32f)
        {
            var p = a + dir * (s - 0.2f) + Vector3.up * 0.08f + side * R(-0.03f, 0.03f);
            Obj("Plank", g, cube, plank, p, rot * Quaternion.Euler(0, R(-2, 2), R(-1.5f, 1.5f)), new Vector3(2.2f + R(-0.1f, 0.1f), 0.07f, 0.27f));
        }
        foreach (var sx in new[] { -1f, 1f })
        {
            Obj("Stringer", g, cube, woodDark, (a + b) * 0.5f + side * sx * 1.0f, rot, new Vector3(0.12f, 0.14f, len + 0.4f));
            var posts = new List<Vector3>();
            int n = Mathf.Max(2, Mathf.CeilToInt(len / 2.4f));
            for (int k = 0; k <= n; k++)
            {
                var p = a + dir * (len * k / n) + side * sx * 1.05f;
                Obj("Post", g, cube, woodDark, p + Vector3.up * 0.55f, Quaternion.LookRotation(flat), new Vector3(0.13f, 1.25f, 0.13f), 1);
                Obj("Support", g, cube, woodDark, p - Vector3.up * 1.3f, Quaternion.LookRotation(flat), new Vector3(0.1f, 2.6f, 0.1f));
                posts.Add(p + Vector3.up * 1.05f);
            }
            for (int k = 0; k < posts.Count - 1; k++)
            {
                var m = (posts[k] + posts[k + 1]) * 0.5f; var seg = posts[k + 1] - posts[k];
                // a little sag in the rope
                Obj("Rope Rail", g, cylinder, rope, m - Vector3.up * 0.05f, Quaternion.FromToRotation(Vector3.up, seg), new Vector3(0.06f, seg.magnitude * 0.5f, 0.06f), 2);
            }
        }
        sb.AppendLine($"boardwalk {name}: {len:0.0} m");
    }

    // ------------------------------------------------------------------ trees
    static void Tree(string name, Vector3 at, bool cherry, float height)
    {
        var g = Group(name, root); at = Ground(at);
        var leafA = cherry ? blossom : oak; var leafB = cherry ? blossomDeep : oakLight;
        float trunkR = cherry ? 0.32f : 0.45f; float k = trunkR / 0.072f;
        var lean = Quaternion.Euler(R(-6, 6), R(0, 360), R(-6, 6));
        var top = at + lean * Vector3.up * height * 0.62f;
        void Seg(string n, Vector3 a, Vector3 b, float rad)
        {
            var d = b - a; float kk = rad / 0.072f;
            Obj(n, g, limb, bark, a, Quaternion.FromToRotation(Vector3.up, d), new Vector3(kk, d.magnitude, kk), 2);
        }
        Seg("Trunk", at - Vector3.up * 0.3f, top, trunkR);
        // roots
        for (int i = 0; i < 4; i++) { var dir = Quaternion.Euler(0, i * 90 + R(-20, 20), 0) * Vector3.forward; Seg("Root", at + Vector3.up * 0.4f, at + dir * R(0.9f, 1.4f) - Vector3.up * 0.15f, trunkR * 0.45f); }
        int branches = cherry ? 5 : 4;
        var canopy = new List<(Vector3 p, float s)> { (top + Vector3.up * height * 0.15f, height * (cherry ? 0.42f : 0.5f)) };
        for (int i = 0; i < branches; i++)
        {
            float ang = i * 360f / branches + R(-25, 25), hgt = R(0.45f, 0.95f);
            var start = Vector3.Lerp(at, top, hgt);
            var dir = Quaternion.Euler(-R(cherry ? 20 : 15, cherry ? 40 : 30), ang, 0) * Vector3.forward;
            float bl = height * R(0.32f, 0.46f); var end = start + dir * bl;
            Seg("Branch", start, end, trunkR * 0.42f);
            canopy.Add((end + Vector3.up * 0.3f, height * R(0.22f, 0.32f)));
        }
        foreach (var (p, s) in canopy)
        {
            Obj("Canopy", g, lumpy, rnd.NextDouble() < 0.6 ? leafA : leafB, p, Quaternion.Euler(R(0, 360), R(0, 360), R(0, 360)), new Vector3(s * R(1f, 1.25f), s * R(0.7f, 0.9f), s * R(1f, 1.25f)), 2);
            for (int j = 0; j < 2; j++)
                Obj("Canopy Puff", g, lumpy, rnd.NextDouble() < 0.5 ? leafA : leafB, p + new Vector3(R(-s, s), R(-s * 0.2f, s * 0.35f), R(-s, s)) * 0.45f, Quaternion.Euler(R(0, 360), R(0, 360), 0), Vector3.one * s * R(0.45f, 0.65f), 2);
        }
        if (cherry) Petals(g, top + Vector3.up * height * 0.15f, height);
    }

    static void Petals(Transform parent, Vector3 at, float size)
    {
        var go = new GameObject("Falling Petals"); go.transform.SetParent(parent, false); go.transform.position = at;
        var ps = go.AddComponent<ParticleSystem>();
        var m = ps.main; m.startLifetime = new ParticleSystem.MinMaxCurve(5f, 8f); m.startSpeed = 0.1f; m.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.09f);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.75f, 0.88f), new Color(1f, 0.55f, 0.78f)); m.gravityModifier = 0.03f; m.maxParticles = 120;
        m.startRotation3D = true; m.startRotationX = new ParticleSystem.MinMaxCurve(0, 6.28f); m.startRotationY = new ParticleSystem.MinMaxCurve(0, 6.28f);
        m.simulationSpace = ParticleSystemSimulationSpace.World; m.prewarm = true;
        var em = ps.emission; em.rateOverTime = 9f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = size * 0.45f;
        var no = ps.noise; no.enabled = true; no.strength = 0.4f; no.frequency = 0.4f;
        var rol = ps.rotationOverLifetime; rol.enabled = true; rol.separateAxes = true; rol.x = new ParticleSystem.MinMaxCurve(-2, 2); rol.y = new ParticleSystem.MinMaxCurve(-2, 2);
        var r = go.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = quad; r.sharedMaterial = blossom;
    }

    // ------------------------------------------------------------------ gazebo
    static void Gazebo(string name, Vector3 at, float radius, float facingDeg)
    {
        var g = Group(name, root); at = Ground(at);
        var face = Quaternion.Euler(0, facingDeg, 0);
        Obj("Deck", g, cylinder, plank, at + Vector3.up * 0.12f, Quaternion.Euler(0, 22.5f, 0), new Vector3(radius * 2f, 0.12f, radius * 2f), 2);
        Obj("Deck Rim", g, cylinder, woodDark, at + Vector3.up * 0.02f, Quaternion.identity, new Vector3(radius * 2.08f, 0.12f, radius * 2.08f));
        const int sides = 8; float h = 2.7f; var top = new List<Vector3>();
        for (int i = 0; i < sides; i++)
        {
            var dir = face * Quaternion.Euler(0, i * 45f + 22.5f, 0) * Vector3.forward; var p = at + dir * radius * 0.92f;
            Obj("Post", g, cube, woodDark, p + Vector3.up * (0.24f + h * 0.5f), Quaternion.LookRotation(dir), new Vector3(0.18f, h, 0.18f), 1);
            top.Add(p + Vector3.up * (0.24f + h));
            if (i != 0 && i != sides - 1) // leave the front open as an entrance
            {
                var n = face * Quaternion.Euler(0, (i + 1) * 45f + 22.5f, 0) * Vector3.forward; var q = at + n * radius * 0.92f;
                if (i + 1 < sides)
                {
                    var m = (p + q) * 0.5f;
                    Obj("Rail", g, cube, plank, m + Vector3.up * 1.05f, Quaternion.LookRotation(q - p), new Vector3(0.1f, 0.1f, (q - p).magnitude), 1);
                    Obj("Rail Low", g, cube, plank, m + Vector3.up * 0.6f, Quaternion.LookRotation(q - p), new Vector3(0.06f, 0.06f, (q - p).magnitude));
                }
            }
        }
        var roofC = at + Vector3.up * (0.24f + h + 0.75f);
        Obj("Roof", g, cone, roofRed, roofC, Quaternion.Euler(0, 22.5f, 0), new Vector3(radius * 2.6f, 1.6f, radius * 2.6f), 2);
        Obj("Roof Trim", g, cylinder, gold, roofC - Vector3.up * 0.78f, Quaternion.Euler(0, 22.5f, 0), new Vector3(radius * 2.62f, 0.04f, radius * 2.62f));
        Obj("Finial", g, sphere, gold, roofC + Vector3.up * 0.95f, Quaternion.identity, Vector3.one * 0.32f);
        Obj("Ring Beam", g, cylinder, woodDark, at + Vector3.up * (0.24f + h), Quaternion.Euler(0, 22.5f, 0), new Vector3(radius * 1.9f, 0.08f, radius * 1.9f));
        // hanging paper lanterns
        for (int i = 0; i < 4; i++)
        {
            var dir = face * Quaternion.Euler(0, i * 90f + 45f, 0) * Vector3.forward; var p = at + dir * radius * 0.55f + Vector3.up * (h - 0.35f);
            Obj("Lantern Cord", g, cylinder, rope, p + Vector3.up * 0.35f, Quaternion.identity, new Vector3(0.015f, 0.3f, 0.015f));
            Obj("Paper Lantern", g, lumpy, paper, p, Quaternion.identity, new Vector3(0.34f, 0.42f, 0.34f));
            Obj("Lantern Cap", g, cylinder, woodDark, p + Vector3.up * 0.22f, Quaternion.identity, new Vector3(0.2f, 0.02f, 0.2f));
        }
        Lamp(g, at + Vector3.up * (h - 0.5f), new Color(1f, 0.75f, 0.45f), 2.4f, 9f);
        Fireflies(g, at + Vector3.up * 1.5f, radius + 3f);
    }

    static void Fireflies(Transform parent, Vector3 at, float radius)
    {
        var go = new GameObject("Fireflies"); go.transform.SetParent(parent, false); go.transform.position = at;
        var ps = go.AddComponent<ParticleSystem>();
        var m = ps.main; m.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f); m.startSpeed = 0.05f; m.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.07f);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.95f, 0.5f), new Color(0.75f, 1f, 0.5f)); m.maxParticles = 40; m.simulationSpace = ParticleSystemSimulationSpace.World; m.prewarm = true;
        var em = ps.emission; em.rateOverTime = 6f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = radius;
        var no = ps.noise; no.enabled = true; no.strength = 0.5f; no.frequency = 0.5f;
        var col = ps.colorOverLifetime; col.enabled = true; var gr = new Gradient();
        gr.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.3f), new GradientAlphaKey(1, 0.7f), new GradientAlphaKey(0, 1) }); col.color = gr;
        var tmpl = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/FX/Particle Glow Light.prefab");
        if (tmpl != null) { var lm = ps.lights; lm.enabled = true; lm.light = tmpl.GetComponent<Light>(); lm.ratio = 0.1f; lm.maxLights = 4; lm.useParticleColor = true; lm.rangeMultiplier = 1.5f; }
        var atm = GameObject.Find("Cave Map/Zone Atmosphere");
        var src = atm != null ? atm.GetComponentInChildren<ParticleSystemRenderer>() : null;
        var r = go.GetComponent<ParticleSystemRenderer>(); if (src != null) r.sharedMaterial = src.sharedMaterial;
    }

    // ------------------------------------------------------------------ pavilion: mirror + cosmetics panel
    static void Pavilion(Vector3 at, float facingDeg)
    {
        var g = Group("Cosmetics Pavilion", root); at = Ground(at);
        var face = Quaternion.Euler(0, facingDeg, 0); var fwd = face * Vector3.forward; var right = face * Vector3.right;
        Obj("Stone Floor", g, cylinder, stone, at + Vector3.up * 0.08f, face, new Vector3(9f, 0.1f, 6f), 2);
        // back wall + roof
        var wallC = at - fwd * 1.6f + Vector3.up * 1.75f;
        Obj("Back Wall", g, cube, plank, wallC, face, new Vector3(7.2f, 3.3f, 0.3f), 1);
        for (float x = -3.4f; x <= 3.41f; x += 1.7f) Obj("Wall Post", g, cube, woodDark, wallC + right * x + fwd * 0.18f, face, new Vector3(0.22f, 3.4f, 0.1f));
        foreach (var sx in new[] { -1f, 1f }) Obj("Front Post", g, cube, woodDark, at + right * sx * 3.4f + fwd * 1.4f + Vector3.up * 1.75f, face, new Vector3(0.24f, 3.5f, 0.24f), 1);
        Obj("Roof", g, cube, roofRed, at + Vector3.up * 3.65f - fwd * 0.1f, face * Quaternion.Euler(-12f, 0, 0), new Vector3(8.2f, 0.18f, 4.2f), 1);
        Obj("Roof Beam", g, cube, gold, at + Vector3.up * 3.42f + fwd * 1.45f, face, new Vector3(7.4f, 0.1f, 0.12f));
        // title
        var title = new GameObject("Outpost Title"); title.transform.SetParent(g, false);
        title.transform.SetPositionAndRotation(wallC + Vector3.up * 1.35f + fwd * 0.2f, Quaternion.LookRotation(-fwd));
        var tt = title.AddComponent<TextMeshPro>(); tt.text = "COSMETICS OUTPOST"; tt.fontStyle = FontStyles.Bold; tt.alignment = TextAlignmentOptions.Center;
        tt.color = new Color(1f, 0.82f, 0.93f); tt.rectTransform.sizeDelta = new Vector2(6.4f, 0.55f); tt.enableAutoSizing = true; tt.fontSizeMin = 0.5f; tt.fontSizeMax = 4f;
        // lanterns
        foreach (var sx in new[] { -1f, 1f })
        {
            var p = at + right * sx * 3.1f + fwd * 1.1f + Vector3.up * 2.85f;
            Obj("Paper Lantern", g, lumpy, paper, p, Quaternion.identity, new Vector3(0.38f, 0.46f, 0.38f));
            Lamp(g, p - Vector3.up * 0.2f + fwd * 0.3f, new Color(1f, 0.78f, 0.5f), 1.8f, 7f);
        }

        // ---- mirror (left, as seen by someone facing the wall)
        var mirrorC = wallC - right * 1.75f + fwd * 0.22f + Vector3.up * -0.1f;
        const float mw = 1.6f, mh = 2.3f;
        var frame = Group("Mirror", g);
        Obj("Frame Top", frame, cube, gold, mirrorC + Vector3.up * (mh * 0.5f + 0.06f), face, new Vector3(mw + 0.24f, 0.12f, 0.1f));
        Obj("Frame Bottom", frame, cube, gold, mirrorC - Vector3.up * (mh * 0.5f + 0.06f), face, new Vector3(mw + 0.24f, 0.12f, 0.1f));
        foreach (var sx in new[] { -1f, 1f }) Obj("Frame Side", frame, cube, gold, mirrorC + right * sx * (mw * 0.5f + 0.06f), face, new Vector3(0.12f, mh + 0.24f, 0.1f));
        Obj("Frame Crest", frame, sphere, pinkCrystal, mirrorC + Vector3.up * (mh * 0.5f + 0.2f), Quaternion.identity, new Vector3(0.2f, 0.26f, 0.12f));
        var surf = GameObject.CreatePrimitive(PrimitiveType.Quad); surf.name = "Mirror Surface";
        Object.DestroyImmediate(surf.GetComponent<Collider>());
        surf.transform.SetParent(frame, false);
        surf.transform.SetPositionAndRotation(mirrorC + fwd * 0.03f, Quaternion.LookRotation(-fwd, Vector3.up)); surf.transform.localScale = new Vector3(mw, mh, 1f);
        surf.GetComponent<Renderer>().sharedMaterial = mirrorMat; surf.layer = 1; // TransparentFX: the mirror camera doesn't draw itself
        var mGo = new GameObject("Mirror Logic"); mGo.transform.SetParent(frame, false);
        mGo.transform.SetPositionAndRotation(mirrorC + fwd * 0.031f, Quaternion.LookRotation(fwd, Vector3.up));
        var mirror = mGo.AddComponent<MirrorSurface>();
        var mso = new SerializedObject(mirror); mso.FindProperty("surface").objectReferenceValue = surf.GetComponent<Renderer>();
        mso.FindProperty("width").floatValue = mw; mso.FindProperty("height").floatValue = mh; mso.ApplyModifiedPropertiesWithoutUndo();

        // ---- cosmetics tech panel (clone of the Storage Locker's panel, re-driven)
        var srcPanel = GameObject.Find("Mining Shop/Storage Locker/Storage Panel");
        var srcLockerPanel = srcPanel.GetComponent<StorageLockerPanel>();
        var srcFloorY = -0.88f; var srcFacing = Vector3.right; // the locker panel faces east (into the Workshop)
        var panel = Object.Instantiate(srcPanel, g); panel.name = "Cosmetics Panel";
        var delta = Quaternion.FromToRotation(srcFacing, fwd);
        panel.transform.SetPositionAndRotation(wallC + right * 1.55f + fwd * 0.55f, delta * srcPanel.transform.rotation);
        var p0 = panel.transform.position; p0.y = at.y + (srcPanel.transform.position.y - srcFloorY) + 0.12f; panel.transform.position = p0;
        var old = panel.GetComponent<StorageLockerPanel>();
        var cos = panel.AddComponent<CosmeticsPanel>();
        var from = new SerializedObject(old); var to = new SerializedObject(cos);
        var it = to.GetIterator(); int copied = 0;
        while (it.NextVisible(true))
        {
            if (it.propertyPath == "m_Script" || (it.propertyType != SerializedPropertyType.ObjectReference && it.propertyType != SerializedPropertyType.Float)) continue;
            var fp = from.FindProperty(it.propertyPath); if (fp == null || fp.propertyType != it.propertyType) continue;
            if (it.propertyType == SerializedPropertyType.ObjectReference) { it.objectReferenceValue = fp.objectReferenceValue; copied++; }
        }
        to.ApplyModifiedPropertiesWithoutUndo();
        // references point into the clone already (Instantiate remaps); re-map any that still point at the source
        var so2 = new SerializedObject(cos); var it2 = so2.GetIterator();
        while (it2.NextVisible(true))
        {
            if (it2.propertyPath == "m_Script" || it2.propertyType != SerializedPropertyType.ObjectReference || it2.objectReferenceValue == null) continue;
            Transform tr = it2.objectReferenceValue is Component cc ? cc.transform : (it2.objectReferenceValue as GameObject)?.transform;
            if (tr == null || tr.IsChildOf(panel.transform)) continue;
            var rel = RelPath(srcPanel.transform, tr); var mapped = rel == null ? null : panel.transform.Find(rel);
            if (mapped != null) it2.objectReferenceValue = it2.objectReferenceValue is Component c2 ? mapped.GetComponent(c2.GetType()) : (Object)mapped.gameObject;
        }
        so2.ApplyModifiedPropertiesWithoutUndo();
        Object.DestroyImmediate(old);
        foreach (var tmp in panel.GetComponentsInChildren<TMP_Text>(true))
        {
            if (tmp.name == "Title") tmp.text = "COSMETICS";
            else if (tmp.name == "Subtitle" || tmp.name.Contains("Sub")) tmp.text = "Fur colours are free · hats cost mining money";
        }
        sb.AppendLine($"pavilion: mirror {mw}x{mh} m + Cosmetics panel ({copied} references wired)");
    }

    static string RelPath(Transform root, Transform t)
    {
        var parts = new List<string>();
        for (var x = t; x != null; x = x.parent) { if (x == root) { parts.Reverse(); return string.Join("/", parts); } parts.Add(x.name); }
        return null;
    }

    // ------------------------------------------------------------------ portals
    static Transform spawn;

    static void ReturnPortal(Vector3 at, float facingDeg)
    {
        var src = GameObject.Find("Cave Map/Hub Room/Overworld Return Portal");
        var p = Object.Instantiate(src, root); p.name = "Return Portal - OVERWORLD PILLAR";
        at = Ground(at);
        var srcFloor = -0.88f;
        var off = src.transform.position.y - srcFloor;
        p.transform.SetPositionAndRotation(at + Vector3.up * off, Quaternion.Euler(0, facingDeg, 0) * src.transform.rotation);
        foreach (var tmp in p.GetComponentsInChildren<TMP_Text>(true)) if (tmp.text.Contains("OVERWORLD")) tmp.text = "OVERWORLD PILLAR";
        var portal = p.GetComponentInChildren<OverworldPortal>(true);
        var so = new SerializedObject(portal);
        sb.AppendLine($"return portal at {p.transform.position:0.0} -> {((Transform)so.FindProperty("destination").objectReferenceValue).name} ({so.FindProperty("destinationName").stringValue})");
    }

    static string PillarPortal()
    {
        var portals = GameObject.Find("Overworld/Portals").transform;
        var sealedP = portals.Find("Portal - ??? (Sealed 1)");
        var existing = portals.Find("Portal - COSMETICS");
        Vector3 pos; Quaternion rot;
        if (sealedP != null) { pos = sealedP.position; rot = sealedP.rotation; Object.DestroyImmediate(sealedP.gameObject); }
        else if (existing != null) { pos = existing.position; rot = existing.rotation; }
        else return "no sealed or COSMETICS portal found";
        if (existing != null) Object.DestroyImmediate(existing.gameObject);
        var mines = portals.Find("Portal - THE MINES");
        var p = Object.Instantiate(mines.gameObject, portals); p.name = "Portal - COSMETICS";
        p.transform.SetPositionAndRotation(pos, rot);
        // pink + rose-gold recolour
        Material Recolor(Material m, string name, Color baseC, Color emis)
        {
            var path = $"{MatDir}/{name}.mat"; var n = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (n == null) { n = new Material(m); AssetDatabase.CreateAsset(n, path); }
            n.CopyPropertiesFromMaterial(m);
            if (n.HasProperty("_BaseColor")) { var a = n.GetColor("_BaseColor").a; n.SetColor("_BaseColor", new Color(baseC.r, baseC.g, baseC.b, a)); }
            if (n.HasProperty("_EmissionColor")) n.SetColor("_EmissionColor", emis);
            EditorUtility.SetDirty(n); return n;
        }
        var map = new Dictionary<string, Material>();
        foreach (var r in p.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials; bool ch = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue; var n = mats[i].name;
                Material rep = null;
                if (n == "Portal Veil Cyan") rep = map.TryGetValue(n, out var x) ? x : map[n] = Recolor(mats[i], "Portal Veil Pink", new Color(1f, 0.45f, 0.8f), new Color(1.6f, 0.45f, 1.2f));
                else if (n == "Portal Veil Gold") rep = map.TryGetValue(n, out var y) ? y : map[n] = Recolor(mats[i], "Portal Veil Rose", new Color(1f, 0.7f, 0.8f), new Color(1.4f, 0.8f, 0.9f));
                else if (n == "Portal Crystal Cyan") rep = map.TryGetValue(n, out var z) ? z : map[n] = Recolor(mats[i], "Portal Crystal Pink", new Color(1f, 0.5f, 0.85f), new Color(1.8f, 0.5f, 1.4f));
                if (rep != null) { mats[i] = rep; ch = true; }
            }
            if (ch) r.sharedMaterials = mats;
        }
        foreach (var ps in p.GetComponentsInChildren<ParticleSystem>(true)) { var m = ps.main; m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.85f), new Color(1f, 0.85f, 0.95f)); }
        foreach (var l in p.GetComponentsInChildren<Light>(true)) l.color = new Color(1f, 0.5f, 0.85f);
        foreach (var tmp in p.GetComponentsInChildren<TMP_Text>(true)) tmp.text = "COSMETICS";
        var portal = p.GetComponentInChildren<OverworldPortal>(true);
        var so = new SerializedObject(portal);
        so.FindProperty("locked").boolValue = false;
        so.FindProperty("destination").objectReferenceValue = spawn;
        so.FindProperty("destinationName").stringValue = "COSMETICS OUTPOST";
        so.FindProperty("flashColor").colorValue = new Color(1f, 0.5f, 0.85f);
        so.ApplyModifiedPropertiesWithoutUndo();
        return $"Overworld Pillar: '??? (Sealed 1)' -> active pink 'COSMETICS' portal at {pos:0.0} -> {spawn.name}";
    }

    // ------------------------------------------------------------------ build
    public static string Build()
    {
        sb = new StringBuilder(); rnd = new System.Random(2026);
        var old = GameObject.Find("Cosmetics Outpost"); if (old != null) Object.DestroyImmediate(old);
        root = new GameObject("Cosmetics Outpost").transform;
        Materials();
        rocks = Enumerable.Range(0, 8).Select(i => AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/Meshes/Cave3x/Cave Rock {i}.asset")).Where(m => m != null).ToArray();
        lumpy = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Meshes/Avatar/Avatar Lumpy Sphere.asset");
        sphere = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Meshes/Avatar/Avatar Sphere.asset");
        limb = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Meshes/Avatar/Avatar Fore Arm.asset");
        cone = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Meshes/Avatar/Avatar Cone.asset");
        cylinder = PrimitiveMesh(PrimitiveType.Cylinder); cube = PrimitiveMesh(PrimitiveType.Cube); quad = PrimitiveMesh(PrimitiveType.Quad);

        // islands
        var main = C; var west = C + new Vector3(-27f, -1.2f, 5f); var east = C + new Vector3(25f, 0.8f, -5f); var north = C + new Vector3(3f, 2.2f, 27f);
        Island("Main Island", main, 15f, 11f); Island("Blossom Isle (West)", west, 8.5f, 23f); Island("Lantern Isle (East)", east, 8f, 37f); Island("Oak Knoll (North)", north, 6.5f, 51f);
        Physics.SyncTransforms();
        // boardwalks rim to rim
        void Walk(string n, Vector3 a, float ra, Vector3 b, float rb) { var d = (b - a); d.y = 0; d.Normalize(); Boardwalk(n, a + d * (ra - 1.2f), b - d * (rb - 1.2f)); }
        Walk("Boardwalk West", main, 15f, west, 8.5f); Walk("Boardwalk East", main, 15f, east, 8f); Walk("Boardwalk North", main, 15f, north, 6.5f);

        // trees
        Tree("Cherry Tree (Main 1)", C + new Vector3(8.5f, 0, 3.5f), true, 7.5f);
        Tree("Cherry Tree (Main 2)", C + new Vector3(9f, 0, -7f), true, 6.5f);
        Tree("Oak Tree (Main)", C + new Vector3(-9.5f, 0, 6.5f), false, 9f);
        Tree("Cherry Tree (West)", west + new Vector3(-2.5f, 0, 2f), true, 7f);
        Tree("Oak Tree (West)", west + new Vector3(2.5f, 0, -3f), false, 7.5f);
        Tree("Cherry Tree (East)", east + new Vector3(2.5f, 0, 3f), true, 6.5f);
        Tree("Oak Tree (North)", north + new Vector3(0.5f, 0, 1.5f), false, 9.5f);
        // gazebos
        Gazebo("Gazebo (Main)", C + new Vector3(-8.5f, 0, -4f), 3f, 60f);
        Gazebo("Gazebo (East)", east + new Vector3(-0.5f, 0, -1.5f), 2.8f, 270f);
        // pavilion with the mirror + panel on the north side, facing south (toward the spawn)
        Pavilion(C + new Vector3(0f, 0f, 8.5f), 180f);

        // spawn + return portal on the south side
        var sp = new GameObject("Cosmetics Outpost Spawn").transform; sp.SetParent(root, false);
        sp.position = Ground(C + new Vector3(0, 0, -6.5f), 0.9f); sp.rotation = Quaternion.identity; spawn = sp;
        ReturnPortal(C + new Vector3(0, 0, -10.5f), 0f);

        // stepping-stone path spawn -> pavilion
        var path = Group("Stone Path", root);
        for (float z = -5f; z <= 5.5f; z += 0.85f)
        {
            var p = Ground(C + new Vector3(R(-0.35f, 0.35f), 0, z));
            Obj("Path Stone", path, rocks[rnd.Next(rocks.Length)], stone, p + Vector3.up * 0.02f, Quaternion.Euler(0, R(0, 360), 0), new Vector3(R(0.8f, 1.1f), 0.12f, R(0.7f, 1f)));
        }

        // cloud sea + distant floating rocks
        var clouds = Group("Cloud Sea", root);
        for (int i = 0; i < 46; i++)
        {
            float th = R(0, Mathf.PI * 2f), rr = R(10f, 95f), s = R(9f, 22f);
            var p = C + new Vector3(Mathf.Cos(th) * rr, R(-34f, -26f), Mathf.Sin(th) * rr);
            Obj("Cloud", clouds, lumpy, cloud, p, Quaternion.Euler(0, R(0, 360), 0), new Vector3(s, s * R(0.25f, 0.4f), s * R(0.7f, 1f)));
        }
        var far = Group("Distant Sky Rocks", root);
        for (int i = 0; i < 9; i++)
        {
            float th = i / 9f * Mathf.PI * 2f + R(-0.2f, 0.2f), rr = R(55f, 85f), s = R(4f, 9f);
            var p = C + new Vector3(Mathf.Cos(th) * rr, R(-8f, 14f), Mathf.Sin(th) * rr);
            Obj("Sky Rock", far, rocks[rnd.Next(rocks.Length)], rock, p, Quaternion.Euler(R(0, 360), R(0, 360), R(0, 360)), new Vector3(s, s * 0.8f, s));
            Obj("Sky Rock Grass", far, lumpy, grass, p + Vector3.up * s * 0.42f, Quaternion.identity, new Vector3(s * 0.9f, s * 0.12f, s * 0.9f));
        }

        // safety + sky lighting
        var catcher = new GameObject("Outpost Fall Catcher"); catcher.transform.SetParent(root, false); catcher.transform.position = C;
        var fc = catcher.AddComponent<OutpostFallCatcher>(); var fso = new SerializedObject(fc);
        fso.FindProperty("respawnPoint").objectReferenceValue = spawn; fso.FindProperty("radius").floatValue = 130f;
        fso.FindProperty("catchBelowY").floatValue = C.y - 22f; fso.FindProperty("floorY").floatValue = C.y - 400f; fso.ApplyModifiedPropertiesWithoutUndo();
        var atm = Object.FindFirstObjectByType<OverworldAtmosphere>(FindObjectsInactive.Include);
        if (atm != null)
        {
            var so = new SerializedObject(atm); var ex = so.FindProperty("extraRegions"); ex.arraySize = 1;
            ex.GetArrayElementAtIndex(0).boundsValue = new Bounds(C + Vector3.up * 5f, new Vector3(260f, 140f, 260f)); so.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine("OverworldAtmosphere: Outpost sky region added");
        }

        sb.AppendLine(PillarPortal());
        foreach (var c in root.GetComponentsInChildren<Collider>(true)) c.gameObject.layer = c.gameObject.layer == 1 ? 1 : 0;
        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        sb.AppendLine($"Cosmetics Outpost: {root.GetComponentsInChildren<Renderer>(true).Length} renderers, {root.GetComponentsInChildren<Collider>(true).Length} colliders, {root.GetComponentsInChildren<Light>(true).Length} lights");
        return sb.ToString();
    }

    public static string Save() { var s = EditorSceneManager.GetActiveScene(); AssetDatabase.SaveAssets(); return $"saved {s.path}: {EditorSceneManager.SaveScene(s)}"; }
}
