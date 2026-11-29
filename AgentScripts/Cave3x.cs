using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GarMonkz.Mining;
using GarMonkz.Shop;
using GarMonkz.Survival;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = System.Random;

/// 3x cave rebuild for GarMonkz (Zones 1-6, tunnels, drop shafts, lift/zipline network, hazards, geodes, nodes).
///   Scale()    - expands everything 3x about the Hub's north doorway (Hub + Workshop untouched), re-maps all world-space
///                data (lift path/stops, kill height, zone bounds, dripstone roofs, geyser speed, light ranges ...),
///                keeps gameplay props at a sensible size, caps the two places the Hub joins the caves, and swaps the
///                old cube rocks / dirt chunks for irregular rock meshes.
///   Skin()     - displaced, bumpy rock skins (mesh colliders, Default layer) over every floor / wall / ceiling face.
///   Features() - boulders, stalactites, stalagmites, cliff shelves, rock ribs, glowing crystal veins (raycast placed).
///   Snap()     - re-seats ore nodes, geysers, event points, wall/hanging crystals + their glow lights on the new rock.
///   Lighting() - darker ambient + fog, bigger/denser atmosphere particles, glowing spores, cave reverb zones.
///   Verify(), Leaks(), Save().
public static class Cave3x
{
    const float K = 3f;
    static readonly Vector3 P = new Vector3(1.6f, -0.88f, 6.0f); // Hub north doorway, floor level
    static Vector3 Aff(Vector3 p) => P + K * (p - P);
    static Bounds AffB(Bounds b) => new Bounds(Aff(b.center), b.size * K);

    const string MeshDir = "Assets/Meshes/Cave3x";
    const string MarkerName = "Cave 3x Marker";
    static StringBuilder sb;

    // ===================================================================================================== helpers
    static Transform MapT => GameObject.Find("Cave Map").transform;

    static IEnumerable<Transform> ScaledRoots()
    {
        foreach (Transform c in MapT)
            if (c.name != "Hub Room" && c.name != "Workshop Room" && c.name != MarkerName) yield return c;
        foreach (var n in new[] { "Ore Nodes", "Zipline Network", "Co-Op Mega-Geodes", "Cave Glow Lights" })
        {
            var g = GameObject.Find(n); if (g != null) yield return g.transform;
        }
        var ev = GameObject.Find("Cave Events");
        if (ev != null) foreach (Transform c in ev.transform) if (c.name.Contains("Spawn Points")) yield return c;
    }

    static bool IsCube(Transform t) { var mf = t.GetComponent<MeshFilter>(); return mf != null && mf.sharedMesh != null && mf.sharedMesh.name == "Cube"; }

    static bool IsStructural(Transform t)
    {
        var bc = t.GetComponent<BoxCollider>();
        if (bc == null || bc.isTrigger || !IsCube(t)) return false;
        if (t.name.StartsWith("Floor") || t.name.StartsWith("Ceiling") || t.name.StartsWith("Wall")) return true;
        return t.parent != null && t.parent.name == "Drop Shaft" && t.name.StartsWith("Shaft ") && !t.name.Contains("Climb");
    }

    /// Room groups: zone / tunnel roots, their Drop Shafts, and the Hub connector.
    static List<Transform> Groups()
    {
        var list = new List<Transform>();
        foreach (Transform c in MapT)
        {
            if (!(c.name.StartsWith("Zone ") && c.name != "Zone Atmosphere") && !c.name.StartsWith("Tunnel") && c.name != "Hub East Connector") continue;
            list.Add(c);
            foreach (Transform d in c) if (d.name == "Drop Shaft") list.Add(d);
        }
        return list;
    }

    static List<Transform> Pieces(Transform g) { var l = new List<Transform>(); foreach (Transform c in g) if (IsStructural(c)) l.Add(c); return l; }

    static readonly string[] DecorWords = { "Rock", "Boulder", "Stalactite", "Stalagmite", "Dirt Chunk", "Crystal", "Crack", "Root", "Pebble", "Light Shaft", "Shard", "Timber", "Shell Wall" };
    static bool IsDecorName(string n) => DecorWords.Any(w => n.Contains(w));

    static void Static(GameObject g) => GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);

    static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

    static void EnsureDir()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Meshes")) AssetDatabase.CreateFolder("Assets", "Meshes");
        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder("Assets/Meshes", "Cave3x");
        if (!AssetDatabase.IsValidFolder(MeshDir + "/Skins")) AssetDatabase.CreateFolder(MeshDir, "Skins");
    }

    static Mesh SaveMesh(Mesh m, string path)
    {
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null) { old.Clear(); EditorUtility.CopySerialized(m, old); Object.DestroyImmediate(m); return old; }
        AssetDatabase.CreateAsset(m, path); return m;
    }

    // ===================================================================================================== meshes
    static float N3(Vector3 p, float seed) =>
        (Mathf.PerlinNoise(p.x * 1.7f + seed, p.y * 1.9f + p.z * 0.7f) + Mathf.PerlinNoise(p.z * 2.1f - seed, p.x * 0.6f + p.y * 1.3f)) - 1f;

    /// Irregular boxy rock filling the unit cube (+-0.5): subdivided cube, rounded and noise-chipped, flat shaded.
    static Mesh MakeRock(int seed, int div, float round, float jag, string name)
    {
        var verts = new List<Vector3>(); var tris = new List<int>();
        Vector3 Deform(Vector3 p)
        {
            var q = Vector3.Lerp(p, p.normalized * 0.62f, round);
            return q + q.normalized * N3(p * 2.2f, seed * 13.37f) * jag;
        }
        var faces = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        foreach (var n in faces)
        {
            var a = Vector3.Cross(n, Mathf.Abs(n.y) > 0.5f ? Vector3.forward : Vector3.up); var b = Vector3.Cross(n, a);
            for (int i = 0; i < div; i++)
                for (int j = 0; j < div; j++)
                {
                    Vector3 C(int ii, int jj) => Deform(n * 0.5f + a * (ii / (float)div - 0.5f) + b * (jj / (float)div - 0.5f));
                    AddQuad(verts, tris, C(i, j), C(i + 1, j), C(i + 1, j + 1), C(i, j + 1), n);
                }
        }
        // normalise into the unit box so it fills (and stays inside) a BoxCollider of the same transform
        var bmin = new Vector3(verts.Min(v => v.x), verts.Min(v => v.y), verts.Min(v => v.z));
        var bmax = new Vector3(verts.Max(v => v.x), verts.Max(v => v.y), verts.Max(v => v.z));
        var size = bmax - bmin; var mid = (bmin + bmax) * 0.5f;
        for (int i = 0; i < verts.Count; i++) { var v = verts[i] - mid; verts[i] = new Vector3(v.x / size.x, v.y / size.y, v.z / size.z); }
        return Finish(verts, tris, name);
    }

    /// Rock ledge / pillar: nearly flat walkable top, rough strata-banded sides, chipped edges (fills the unit cube).
    static Mesh MakeLedge(int seed, string name)
    {
        const int div = 4;
        var verts = new List<Vector3>(); var tris = new List<int>();
        Vector3 Deform(Vector3 p)
        {
            float side = 1f - Mathf.Abs(p.normalized.y);                  // 0 on top/bottom centres, 1 on the sides
            var hor = new Vector3(p.x, 0, p.z); var hn = hor.sqrMagnitude > 1e-6f ? hor.normalized : Vector3.zero;
            float band = Mathf.PerlinNoise(p.y * 5.5f + seed, seed * 0.37f) - 0.5f;   // horizontal strata
            float bump = N3(p * 2.6f, seed * 7.1f);
            var q = p + hn * (bump * 0.11f + band * 0.09f) * Mathf.Clamp01(side * 1.4f);
            if (p.y > 0.45f) q.y = 0.5f + bump * 0.015f;                               // walkable top
            else q.y += bump * 0.05f * side;
            // chip the top edge
            if (p.y > 0.45f && (Mathf.Abs(p.x) > 0.45f || Mathf.Abs(p.z) > 0.45f)) q.y -= 0.05f + Mathf.Abs(bump) * 0.06f;
            return q;
        }
        var faces = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        foreach (var n in faces)
        {
            var a = Vector3.Cross(n, Mathf.Abs(n.y) > 0.5f ? Vector3.forward : Vector3.up); var b = Vector3.Cross(n, a);
            for (int i = 0; i < div; i++)
                for (int j = 0; j < div; j++)
                {
                    Vector3 C(int ii, int jj) => Deform(n * 0.5f + a * (ii / (float)div - 0.5f) + b * (jj / (float)div - 0.5f));
                    AddQuad(verts, tris, C(i, j), C(i + 1, j), C(i + 1, j + 1), C(i, j + 1), n);
                }
        }
        var bmin = new Vector3(verts.Min(v => v.x), verts.Min(v => v.y), verts.Min(v => v.z));
        var bmax = new Vector3(verts.Max(v => v.x), verts.Max(v => v.y), verts.Max(v => v.z));
        var size = bmax - bmin; var mid = (bmin + bmax) * 0.5f;
        for (int i = 0; i < verts.Count; i++) { var v = verts[i] - mid; verts[i] = new Vector3(v.x / size.x, v.y / size.y, v.z / size.z); }
        return Finish(verts, tris, name);
    }

    /// Jagged downward-pointing cone (top cap at y=+0.5, tip at y=-0.5, radius 0.5).
    static Mesh MakeSpike(int seed, string name)
    {
        var rnd = new Random(seed); int sides = 7, rings = 4;
        var ring = new Vector3[rings][];
        float bendX = (float)(rnd.NextDouble() - 0.5) * 0.25f, bendZ = (float)(rnd.NextDouble() - 0.5) * 0.25f;
        for (int k = 0; k < rings; k++)
        {
            float t = k / (float)rings, y = 0.5f - t, r = 0.5f * Mathf.Pow(1f - t, 1.25f);
            ring[k] = new Vector3[sides];
            for (int s = 0; s < sides; s++)
            {
                float ang = (s + (float)rnd.NextDouble() * 0.35f) / sides * Mathf.PI * 2f, rr = r * (0.8f + 0.35f * (float)rnd.NextDouble());
                ring[k][s] = new Vector3(Mathf.Cos(ang) * rr + bendX * t * t, y, Mathf.Sin(ang) * rr + bendZ * t * t);
            }
        }
        var tip = new Vector3(bendX, -0.5f, bendZ);
        var verts = new List<Vector3>(); var tris = new List<int>();
        for (int k = 0; k < rings - 1; k++)
            for (int s = 0; s < sides; s++)
            {
                int s2 = (s + 1) % sides; var c = (ring[k][s] + ring[k + 1][s2]) * 0.5f; var outN = new Vector3(c.x, 0, c.z);
                AddQuad(verts, tris, ring[k][s], ring[k][s2], ring[k + 1][s2], ring[k + 1][s], outN);
            }
        for (int s = 0; s < sides; s++)
        {
            int s2 = (s + 1) % sides; var a = ring[rings - 1][s]; var b = ring[rings - 1][s2];
            AddTri(verts, tris, a, b, tip, new Vector3((a.x + b.x) * 0.5f, -0.3f, (a.z + b.z) * 0.5f));
            AddTri(verts, tris, ring[0][s], ring[0][s2], new Vector3(0, 0.5f, 0), Vector3.up);
        }
        return Finish(verts, tris, name);
    }

    static void AddTri(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
    {
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0) { var x = b; b = c; c = x; }
        int i = v.Count; v.Add(a); v.Add(b); v.Add(c); t.Add(i); t.Add(i + 1); t.Add(i + 2);
    }

    static void AddQuad(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
    { AddTri(v, t, a, b, c, outward); AddTri(v, t, a, c, d, outward); }

    static Mesh Finish(List<Vector3> verts, List<int> tris, string name, List<Vector2> uv = null)
    {
        var m = new Mesh { name = name };
        if (verts.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.SetVertices(verts); m.SetTriangles(tris, 0);
        if (uv == null) { uv = new List<Vector2>(verts.Count); foreach (var p in verts) uv.Add(new Vector2(p.x + p.z, p.y + p.z * 0.5f)); }
        m.SetUVs(0, uv);
        m.RecalculateNormals(); m.RecalculateBounds(); m.RecalculateTangents();
        return m;
    }

    static Mesh[] rocks, dirt, spikes;
    static void LoadMeshes()
    {
        EnsureDir();
        rocks = new Mesh[8]; dirt = new Mesh[6]; spikes = new Mesh[6];
        for (int i = 0; i < rocks.Length; i++)
        {
            var p = $"{MeshDir}/Cave Rock {i}.asset";
            rocks[i] = AssetDatabase.LoadAssetAtPath<Mesh>(p) ?? SaveMesh(MakeRock(i + 1, 3, 0.35f + 0.05f * (i % 4), 0.09f + 0.015f * (i % 3), "Cave Rock " + i), p);
        }
        for (int i = 0; i < dirt.Length; i++)
        {
            var p = $"{MeshDir}/Dirt Clump {i}.asset";
            dirt[i] = AssetDatabase.LoadAssetAtPath<Mesh>(p) ?? SaveMesh(MakeRock(100 + i, 2, 0.25f, 0.08f, "Dirt Clump " + i), p);
        }
        for (int i = 0; i < spikes.Length; i++)
        {
            var p = $"{MeshDir}/Cave Spike {i}.asset";
            spikes[i] = AssetDatabase.LoadAssetAtPath<Mesh>(p) ?? SaveMesh(MakeSpike(200 + i, "Cave Spike " + i), p);
        }
    }

    // ===================================================================================================== SCALE
    public static string Scale()
    {
        sb = new StringBuilder();
        if (MapT.Find(MarkerName) != null) return "already scaled - nothing done";
        int nRoots = 0, nLights = 0, nAudio = 0;

        // capture glow lights' CrystalGlowLight base values before anything moves
        foreach (var root in ScaledRoots().ToList())
        {
            if (root.parent != null && (root.parent.lossyScale - Vector3.one).sqrMagnitude > 1e-4f) { sb.AppendLine("SKIP (scaled parent) " + root.name); continue; }
            root.position = Aff(root.position);
            root.localScale *= K;
            nRoots++;
            foreach (var l in root.GetComponentsInChildren<Light>(true))
            {
                l.range *= 2.2f; nLights++;
                var cg = l.GetComponent<CrystalGlowLight>();
                if (cg != null) { var so = new SerializedObject(cg); so.FindProperty("baseIntensity").floatValue *= 1.15f; so.ApplyModifiedPropertiesWithoutUndo(); }
                else l.intensity *= 1.15f;
            }
            foreach (var a in root.GetComponentsInChildren<AudioSource>(true)) { a.maxDistance *= 2f; a.minDistance *= 1.5f; nAudio++; }
        }
        sb.AppendLine($"scaled {nRoots} roots 3x about {P}; light ranges x2.2 ({nLights}), audio ranges x2 ({nAudio})");

        // ---- gameplay props: keep them a sensible size (net size in brackets)
        int nNodes = 0, nGeo = 0, nTorch = 0, nSign = 0, nGey = 0, nDrip = 0;
        foreach (var n in Object.FindObjectsByType<OreNode>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { n.transform.localScale *= 0.5f; nNodes++; }   // 1.5x
        foreach (var g in Object.FindObjectsByType<MegaGeode>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            g.transform.localScale *= 0.5f; nGeo++;                                                                                                  // 1.5x
            var so = new SerializedObject(g); so.FindProperty("rewardRadius").floatValue *= 2f; so.ApplyModifiedPropertiesWithoutUndo();
        }
        foreach (var root in ScaledRoots())
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true).ToList())
            {
                if (t.name == "Torch") { t.localScale *= 0.5f; nTorch++; }                                                                         // 1.5x
                else if (t.name.EndsWith("Sign") && !HasAncestorEndingSign(t)) { t.localScale *= 2f / 3f; nSign++; }                              // 2x
            }
        }
        foreach (var g in Object.FindObjectsByType<LaunchGeyser>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            g.transform.localScale *= 0.5f; nGey++;
            var so = new SerializedObject(g);
            so.FindProperty("launchSpeed").floatValue *= 1.75f;                       // sqrt(3): reaches 3x the height
            so.FindProperty("horizontalPush").vector3Value *= 1.75f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        foreach (var d in Object.FindObjectsByType<FallingDripstone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            d.transform.localScale *= 0.5f; nDrip++;
            var so = new SerializedObject(d);
            var rb = so.FindProperty("roofBounds"); rb.boundsValue = AffB(rb.boundsValue);
            so.FindProperty("minRoofHeight").floatValue *= K;
            so.FindProperty("fallSpeed").floatValue *= 1.5f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        sb.AppendLine($"props resized: {nNodes} ore nodes + {nGeo} mega-geodes 1.5x, {nTorch} torches 1.5x, {nSign} signs 2x, {nGey} geysers 1.5x (launch x1.75), {nDrip} dripstones 1.5x");

        // ---- world-space data
        var el = Object.FindFirstObjectByType<ShaftElevator>(FindObjectsInactive.Include);
        if (el != null)
        {
            var so = new SerializedObject(el);
            var path = so.FindProperty("path");
            for (int i = 0; i < path.arraySize; i++) { var e = path.GetArrayElementAtIndex(i); e.vector3Value = Aff(e.vector3Value); }
            var floors = so.FindProperty("floors");
            for (int i = 0; i < floors.arraySize; i++)
            {
                var f = floors.GetArrayElementAtIndex(i);
                f.FindPropertyRelative("distance").floatValue *= K;
                f.FindPropertyRelative("leafOpenOffset").vector3Value *= K;
            }
            so.FindProperty("carGateOpenOffset").vector3Value *= K;
            so.FindProperty("speed").floatValue *= 2f;
            so.FindProperty("acceleration").floatValue *= 2f;
            so.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine($"lift: {path.arraySize} path points + {floors.arraySize} stops re-mapped, speed {so.FindProperty("speed").floatValue}");
        }
        var net = Object.FindFirstObjectByType<ChasmSafetyNet>(FindObjectsInactive.Include);
        if (net != null)
        {
            var so = new SerializedObject(net); var kh = so.FindProperty("killHeight");
            kh.floatValue = P.y + K * (kh.floatValue - P.y); so.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine($"safety net kill height -> {kh.floatValue:0.0}, net {net.GetComponent<Collider>().bounds.min:0} .. {net.GetComponent<Collider>().bounds.max:0}");
        }
        var pp = Object.FindFirstObjectByType<PlayerProgress>(FindObjectsInactive.Include);
        if (pp != null)
        {
            var so = new SerializedObject(pp); var zb = so.FindProperty("zoneBounds");
            for (int i = 0; i < zb.arraySize; i++) { var e = zb.GetArrayElementAtIndex(i); e.boundsValue = AffB(e.boundsValue); }
            so.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine($"PlayerProgress: {zb.arraySize} zone bounds re-mapped");
        }
        var hl = Object.FindFirstObjectByType<HeadlampController>(FindObjectsInactive.Include);
        if (hl != null)
        {
            var so = new SerializedObject(hl); var zs = so.FindProperty("zones"); int n = 0;
            for (int i = 0; i < zs.arraySize; i++)
            {
                var z = zs.GetArrayElementAtIndex(i);
                if (z.FindPropertyRelative("name").stringValue == "Hub Room") continue;
                var bp = z.FindPropertyRelative("bounds"); bp.boundsValue = AffB(bp.boundsValue); n++;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine($"HeadlampController: {n} zone light bounds re-mapped (Hub Room kept)");
        }
        var fx = Object.FindFirstObjectByType<CaveGlowFX>(FindObjectsInactive.Include);
        if (fx != null)
        {
            var so = new SerializedObject(fx);
            so.FindProperty("glowLightRadius").floatValue = 32f;
            so.FindProperty("maxActiveGlowLights").intValue = 16;
            so.FindProperty("maxSparkLights").intValue = 6;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---- junctions where the (unscaled) Hub meets the caves
        sb.AppendLine(Junctions());

        // ---- remove decor that the expansion pushed into the Hub / Workshop / connector
        sb.AppendLine(ClearProtected());

        // ---- old cube rocks / dirt chunks -> irregular rock meshes
        sb.AppendLine(SwapCubeRocks());

        var marker = new GameObject(MarkerName); marker.transform.SetParent(MapT, false);
        EditorSceneManager.MarkSceneDirty(marker.scene);
        return sb.ToString();
    }

    /// One-shot repair: props whose pivot is far from their visuals (groups at the world origin) were shrunk toward the
    /// wrong point. Undo the shrink and redo it about the visuals' own centre (bottom centre for floor props).
    public static string FixPivots()
    {
        sb = new StringBuilder(); int fixedN = 0, okN = 0;
        var items = new List<(Transform t, float f, bool floor)>();
        foreach (var n in Object.FindObjectsByType<OreNode>(FindObjectsInactive.Include, FindObjectsSortMode.None)) items.Add((n.transform, 0.5f, true));
        foreach (var g in Object.FindObjectsByType<MegaGeode>(FindObjectsInactive.Include, FindObjectsSortMode.None)) items.Add((g.transform, 0.5f, true));
        foreach (var g in Object.FindObjectsByType<LaunchGeyser>(FindObjectsInactive.Include, FindObjectsSortMode.None)) items.Add((g.transform, 0.5f, true));
        foreach (var d in Object.FindObjectsByType<FallingDripstone>(FindObjectsInactive.Include, FindObjectsSortMode.None)) items.Add((d.transform, 0.5f, false));
        foreach (var root in ScaledRoots())
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Torch") items.Add((t, 0.5f, false));
                else if (t.name.EndsWith("Sign") && !HasAncestorEndingSign(t)) items.Add((t, 2f / 3f, false));
            }
        foreach (var (t, f, floor) in items)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer)).ToList();
            if (rs.Count == 0) { okN++; continue; }
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            // where the visuals were before the shrink (shrink was about t.position): undo
            var pivot = t.position;
            var fullCenter = pivot + (b.center - pivot) / f;
            var fullSize = b.size / f;
            if ((fullCenter - pivot).magnitude <= fullSize.magnitude * 0.75f + 0.5f) { okN++; continue; }
            // redo the shrink about the visuals' centre (bottom centre for floor props)
            var anchor = floor ? fullCenter - Vector3.up * fullSize.y * 0.5f : fullCenter;
            // current visuals centre = pivot + f*(fullCenter - pivot); wanted = anchor + f*(fullCenter - anchor)
            var shift = (anchor + f * (fullCenter - anchor)) - (pivot + f * (fullCenter - pivot));
            t.position += shift; fixedN++;
            sb.AppendLine($"  re-centred {t.parent?.name}/{t.name}: moved {shift.magnitude:0.0} m to {anchor:0.0}");
        }
        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(MapT.gameObject.scene);
        return $"pivot check: {okN} props fine, {fixedN} re-centred\n" + sb + ClearProtected();
    }

    static bool HasAncestorEndingSign(Transform t) { for (var p = t.parent; p != null; p = p.parent) if (p.name.EndsWith("Sign")) return true; return false; }

    static Material Mat(Transform t) => t.GetComponent<Renderer>().sharedMaterial;

    static GameObject Slab(string name, Transform parent, Vector3 min, Vector3 max, Material mat)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.position = (min + max) * 0.5f;
        var ps = parent.lossyScale; var sz = max - min;
        g.transform.localScale = new Vector3(sz.x / ps.x, sz.y / ps.y, sz.z / ps.z); // world size = max - min under a scaled parent too
        g.GetComponent<Renderer>().sharedMaterial = mat; g.layer = 0; Static(g);
        return g;
    }

    /// One-shot repair for the Tunnel 1 mouth slabs built before Slab() accounted for the scaled parent.
    public static string FixMouth()
    {
        var t1 = MapT.Find("Tunnel 1"); var s = new StringBuilder();
        foreach (Transform c in t1)
            if (c.name.StartsWith("Wall S (Hub Mouth"))
            {
                var r = c.GetComponent<Renderer>();
                if (r.bounds.size.x > 12f || r.bounds.size.z > 2f) { c.localScale /= K; }
                Physics.SyncTransforms();
                s.AppendLine($"{c.name}: {r.bounds.min:0.0} .. {r.bounds.max:0.0}");
            }
        EditorSceneManager.MarkSceneDirty(t1.gameObject.scene);
        return s.ToString();
    }

    static string Junctions()
    {
        var s = new StringBuilder();
        // (a) Tunnel 1 mouth: the 3x tunnel ends at the Hub's north wall; close everything around the Hub door.
        var t1 = MapT.Find("Tunnel 1");
        var wallMat = Mat(t1.Find("Wall W"));
        var tb = Union(Pieces(t1));
        float x0 = tb.min.x, x1 = tb.max.x, y0 = tb.min.y, y1 = tb.max.y, z0 = 6.0f, z1 = 6.0f + 1.2f;
        const float dL = 0.4f, dR = 2.8f, dT = 1.72f, fy = -0.88f;
        Slab("Wall S (Hub Mouth L)", t1, new Vector3(x0, fy, z0), new Vector3(dL, y1, z1), wallMat);
        Slab("Wall S (Hub Mouth R)", t1, new Vector3(dR, fy, z0), new Vector3(x1, y1, z1), wallMat);
        Slab("Wall S (Hub Mouth Above)", t1, new Vector3(dL, dT, z0), new Vector3(dR, y1, z1), wallMat);
        s.AppendLine($"Tunnel 1 mouth capped around the Hub door (tunnel now x {x0:0.0}..{x1:0.0}, up to y {y1:0.0})");

        // (b) East: Hub's east opening (x 6) -> scaled arrival hall (whose west wall used to be the Hub's east wall).
        var con = new GameObject("Hub East Connector").transform; con.SetParent(MapT, false);
        var hubStone = Mat(MapT.Find("Hub Room/Wall W"));
        var hubFloor = Mat(MapT.Find("Hub Room/Floor"));
        float hx = 6.0f, ex = Aff(new Vector3(5.6f, 0, 0)).x;              // inner face of the old Hub east wall, scaled
        float oz0 = -2.0f, oz1 = 4.9f, oy = 2.1f;                          // Hub east opening
        Slab("Floor", con, new Vector3(hx, -1.28f, oz0 - 0.4f), new Vector3(ex, fy, oz1 + 0.4f), hubFloor);
        Slab("Ceiling", con, new Vector3(hx, oy, oz0 - 0.4f), new Vector3(ex, oy + 0.4f, oz1 + 0.4f), hubStone);
        Slab("Wall S", con, new Vector3(hx, fy, oz0 - 0.4f), new Vector3(ex, oy, oz0), hubStone);
        Slab("Wall N", con, new Vector3(hx, fy, oz1), new Vector3(ex, oy, oz1 + 0.4f), hubStone);
        // the scaled hall's missing west wall (was the Hub's east wall), with a doorway matching the connector
        var hall0 = Aff(new Vector3(5.6f, -1.28f, -2.8f)); var hall1 = Aff(new Vector3(6.0f, 3.02f, 6.0f));
        float wx0 = ex, wx1 = hall1.x;
        Slab("Hall West Wall S", con, new Vector3(wx0, hall0.y, hall0.z), new Vector3(wx1, hall1.y, oz0), hubStone);
        Slab("Hall West Wall N", con, new Vector3(wx0, hall0.y, oz1), new Vector3(wx1, hall1.y, hall1.z), hubStone);
        Slab("Hall West Wall Above", con, new Vector3(wx0, oy, oz0), new Vector3(wx1, hall1.y, oz1), hubStone);
        Slab("Hall West Wall Below", con, new Vector3(wx0, hall0.y, oz0), new Vector3(wx1, -1.28f, oz1), hubStone);
        // floor from the doorway to the scaled balcony floor
        var balc = GameObject.Find("Zipline Network/Zipline Station/Balcony Floor");
        if (balc != null)
        {
            var bb = balc.GetComponent<Collider>().bounds;
            if (bb.min.x > wx1 + 0.01f) Slab("Floor (to balcony)", con, new Vector3(wx1, -1.28f, oz0 - 0.4f), new Vector3(bb.min.x + 0.2f, fy, oz1 + 0.4f), hubFloor);
            s.AppendLine($"balcony floor top {bb.max.y:0.00} (hub floor {fy})");
        }
        s.AppendLine($"east connector x {hx}..{ex:0.0} + hall west wall x {wx0:0.0}..{wx1:0.0} (y {hall0.y:0.0}..{hall1.y:0.0}, z {hall0.z:0.0}..{hall1.z:0.0})");
        return s.ToString();
    }

    static Bounds Union(IEnumerable<Transform> ts)
    {
        bool f = false; Bounds b = default;
        foreach (var t in ts) { var r = t.GetComponent<Renderer>(); if (r == null) continue; if (!f) { b = r.bounds; f = true; } else b.Encapsulate(r.bounds); }
        return b;
    }

    static Bounds[] Protected()
    {
        var hub = new Bounds(); hub.SetMinMax(new Vector3(-2.8f, -1.3f, -2.8f), new Vector3(6.0f, 3.05f, 6.0f));
        var ws = new Bounds(); ws.SetMinMax(new Vector3(-4.4f, -1.3f, -9.4f), new Vector3(4.4f, 2.85f, -2.8f));
        var con = new Bounds(); con.SetMinMax(new Vector3(6.0f, -1.3f, -2.4f), new Vector3(Aff(new Vector3(6.0f, 0, 0)).x, 2.5f, 5.3f));
        return new[] { hub, ws, con };
    }

    static string ClearProtected()
    {
        Physics.SyncTransforms();
        var prot = Protected(); int removed = 0; var keep = new List<string>();
        foreach (var root in ScaledRoots().ToList())
            foreach (var r in root.GetComponentsInChildren<Renderer>(true).ToList())
            {
                if (r == null || r is ParticleSystemRenderer) continue;
                var b = r.bounds; b.Expand(-0.05f);
                if (!prot.Any(p => p.Intersects(b))) continue;
                if (r.transform.parent != null && r.transform.parent.name == "Hub East Connector") continue;
                if (IsDecorName(r.name) && r.transform.childCount == 0) { Object.DestroyImmediate(r.gameObject); removed++; }
                else keep.Add(r.transform.parent.name + "/" + r.name);
            }
        return $"removed {removed} decor pieces pushed into the Hub/Workshop/connector" + (keep.Count > 0 ? "; NOT removed (check): " + string.Join(", ", keep.Distinct().Take(12)) : "");
    }

    static string SwapCubeRocks()
    {
        LoadMeshes();
        int nr = 0, nd = 0, ns = 0; var rnd = new Random(7);
        foreach (var root in ScaledRoots())
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.sharedMesh.name != "Cube") continue;
                var n = mf.name;
                if (n.StartsWith("Dirt Chunk") || n.StartsWith("Dirt Clump")) { mf.sharedMesh = dirt[rnd.Next(dirt.Length)]; nd++; }
                else if (n == "Stalactite" || n.StartsWith("Stalactite ")) { mf.sharedMesh = spikes[rnd.Next(spikes.Length)]; ns++; }
                else if (n == "Rock" || n == "Boulder" || n.StartsWith("Rock ") || n.StartsWith("Boulder") || n == "Rim Rock" || n == "Balcony Rock" || n.StartsWith("Stalagmite"))
                { mf.sharedMesh = rocks[rnd.Next(rocks.Length)]; nr++; }
            }
        return $"cube decor -> rock meshes: {nr} rocks, {nd} dirt chunks, {ns} stalactites (box colliders kept)";
    }

    /// Platforms, pillars, ledges and shelves: irregular low-jag rock meshes with matching convex colliders so their
    /// walkable tops stay true to the visuals (instead of clean cubes).
    public static string Platforms()
    {
        EnsureDir();
        var ledge = new Mesh[5];
        for (int i = 0; i < ledge.Length; i++)
            ledge[i] = SaveMesh(MakeLedge(300 + i, "Ledge Rock " + i), $"{MeshDir}/Ledge Rock {i}.asset");
        var parents = new[] { "Ledges & Pillars", "Platforms", "High Crystal Ledge", "Vault", "Drop Shaft", "Zone 4 Geode Shelf", "Zone 5 Geode Shelf" };
        var rnd = new Random(11); int n = 0;
        foreach (var root in ScaledRoots())
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.sharedMesh.name != "Cube" || IsStructural(mf.transform)) continue;
                var par = mf.transform.parent; if (par == null) continue;
                bool hit = parents.Contains(par.name) || mf.name == "Event Platform";
                if (mf.sharedMesh.name.StartsWith("Ledge Rock")) { var mc0 = mf.GetComponent<MeshCollider>(); mf.sharedMesh = ledge[rnd.Next(ledge.Length)]; if (mc0) mc0.sharedMesh = mf.sharedMesh; n++; continue; }
                if (!hit || mf.name.Contains("Band") || mf.name.Contains("Crystal") || mf.name.Contains("Glow")) continue;
                var bc = mf.GetComponent<BoxCollider>(); if (bc == null || bc.isTrigger) continue;
                mf.sharedMesh = ledge[rnd.Next(ledge.Length)];
                Object.DestroyImmediate(bc);
                var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; mc.convex = true;
                n++;
            }
        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(MapT.gameObject.scene);
        return $"{n} platform / pillar / ledge / shelf blocks -> irregular rock with exact convex colliders";
    }

    // ===================================================================================================== SKIN
    class Face
    {
        public Transform piece, group; public Vector3 c, n, a, b; public float La, Lb; public int kind; // 0 floor 1 wall 2 ceiling
    }

    static Face FaceOf(Transform piece, Vector3 roomCenter)
    {
        var s = piece.lossyScale; var ax = new[] { piece.right, piece.up, piece.forward }; var len = new[] { Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z) };
        int thin = len[0] <= len[1] && len[0] <= len[2] ? 0 : len[1] <= len[2] ? 1 : 2;
        var dir = ax[thin]; float sign = Mathf.Sign(Vector3.Dot(roomCenter - piece.position, dir)); if (sign == 0) sign = 1;
        var n = dir * sign;
        int ia = (thin + 1) % 3, ib = (thin + 2) % 3;
        var f = new Face { piece = piece, n = n, c = piece.position + n * len[thin] * 0.5f, a = ax[ia], b = ax[ib], La = len[ia], Lb = len[ib] };
        f.kind = n.y > 0.7f ? 0 : n.y < -0.7f ? 2 : 1;
        return f;
    }

    static Vector2 UV(Vector3 p, Vector3 n)
    {
        var an = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
        if (an.y >= an.x && an.y >= an.z) return new Vector2(p.x, p.z);
        if (an.x >= an.z) return new Vector2(p.z, p.y);
        return new Vector2(p.x, p.y);
    }

    static float Fbm(float u, float v, float wl, int oct)
    {
        float s = 0, amp = 1, tot = 0, f = 1f / wl;
        for (int i = 0; i < oct; i++) { s += Mathf.PerlinNoise(u * f + 31.7f * i, v * f - 17.3f * i) * amp; tot += amp; amp *= 0.5f; f *= 2.03f; }
        return s / tot;
    }

    /// Inward displacement (metres) of the rock surface at world point p on a face.
    static float Height(Vector3 p, Face f)
    {
        var uv = UV(p, f.n); float u = uv.x, v = uv.y;
        float baseN = Fbm(u + 500, v + 900, 7f, 4);
        if (f.kind == 0) // floor: gentle, walkable undulation with a few humps
            return 0.5f * Mathf.Clamp01(0.15f + 0.7f * baseN + 0.6f * Smooth(0.62f, 0.9f, Mathf.PerlinNoise(u / 9f + 70, v / 9f + 40)) - 0.2f);
        float flutes = 1f - Mathf.Abs(2f * Mathf.PerlinNoise(u / 2.6f + 300, v / 8.5f + 120) - 1f);          // vertical ribs / flutes
        float lumps = Smooth(0.5f, 0.88f, Mathf.PerlinNoise(u / 10f + 211, v / 10f + 377));                    // big bulges
        float strata = Smooth(0.55f, 0.95f, Mathf.PerlinNoise(u / 14f + 15, v / 1.8f + 615));                  // ledgy bands
        float h = Mathf.Clamp01(0.12f + 0.5f * baseN + 0.22f * flutes + 0.45f * lumps + 0.18f * strata);
        return (f.kind == 2 ? 2.1f : 1.7f) * h;
    }

    static List<Bounds> Masks(IEnumerable<Transform> groups, HashSet<Transform> structural)
    {
        var masks = new List<Bounds>();
        void Add(Bounds b) { if (b.size.sqrMagnitude > 1e-4f) { b.Expand(0.6f); masks.Add(b); } }
        var roots = ScaledRoots().ToList();
        foreach (var root in roots)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || structural.Contains(r.transform) || IsDecorName(r.name) || IsDecorName(r.transform.parent ? r.transform.parent.name : "")) continue;
                if (r.name.StartsWith("Skin ") || r.transform.IsChildOf(MapT.Find("Zone Atmosphere"))) continue;
                Add(r.bounds);
            }
            foreach (var c in root.GetComponentsInChildren<Collider>(true))
            {
                if (structural.Contains(c.transform) || c.GetComponent<Renderer>() != null || IsDecorName(c.name)) continue;
                if (c.isTrigger && c.GetComponent<ZoneDiscoveryTrigger>() != null) continue; // doorway triggers: don't flatten whole doorways
                Add(c.bounds);
            }
        }
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.GetComponent<CrystalGlowLight>() == null && roots.Any(r => l.transform.IsChildOf(r))) Add(new Bounds(l.transform.position, Vector3.one * 0.4f));
        return masks;
    }

    public static string Skin()
    {
        sb = new StringBuilder(); EnsureDir();
        var groups = Groups();
        var structural = new HashSet<Transform>(groups.SelectMany(Pieces));
        var masks = Masks(groups, structural);
        int nFaces = 0, nTris = 0;
        // remove previous skins
        foreach (var g in groups) { var old = g.Find("Rock Skin"); if (old != null) Object.DestroyImmediate(old.gameObject); }
        foreach (var path in AssetDatabase.FindAssets("t:Mesh", new[] { MeshDir + "/Skins" }).Select(AssetDatabase.GUIDToAssetPath)) AssetDatabase.DeleteAsset(path);
        const float res = 1.25f;
        int idx = 0;
        foreach (var g in groups)
        {
            var pieces = Pieces(g); if (pieces.Count == 0) continue;
            var center = Union(pieces).center;
            var skinRoot = new GameObject("Rock Skin").transform; skinRoot.SetParent(g, false); skinRoot.position = Vector3.zero; skinRoot.rotation = Quaternion.identity; skinRoot.localScale = Vector3.one;
            if (g.lossyScale != Vector3.one) { skinRoot.SetParent(null, true); skinRoot.localScale = Vector3.one; skinRoot.SetParent(g, true); }
            foreach (var piece in pieces)
            {
                var f = FaceOf(piece, center);
                if (f.La < 0.6f || f.Lb < 0.6f) continue;
                var near = masks.Where(m => { var rect = new Bounds(f.c, f.a * f.La + f.b * f.Lb); rect.size = new Vector3(Mathf.Abs(rect.size.x), Mathf.Abs(rect.size.y), Mathf.Abs(rect.size.z)) + Vector3.one * 0.05f; rect.Expand(5f); return m.Intersects(rect); }).ToList();
                int na = Mathf.Max(1, Mathf.CeilToInt(f.La / res)), nb = Mathf.Max(1, Mathf.CeilToInt(f.Lb / res));
                var grid = new Vector3[na + 1, nb + 1];
                for (int i = 0; i <= na; i++)
                    for (int j = 0; j <= nb; j++)
                    {
                        float ta = i / (float)na - 0.5f, tb2 = j / (float)nb - 0.5f;
                        var p = f.c + f.a * (ta * f.La) + f.b * (tb2 * f.Lb);
                        bool edge = i == 0 || j == 0 || i == na || j == nb;
                        if (!edge)
                        { // organic tessellation: jitter in-plane (deterministic from world position)
                            var uv = UV(p, f.n);
                            p += f.a * ((Mathf.PerlinNoise(uv.x * 1.3f + 7, uv.y * 1.3f) - 0.5f) * 0.5f * f.La / na)
                               + f.b * ((Mathf.PerlinNoise(uv.x * 1.3f, uv.y * 1.3f + 11) - 0.5f) * 0.5f * f.Lb / nb);
                        }
                        float ea = (0.5f - Mathf.Abs(ta)) * f.La, eb = (0.5f - Mathf.Abs(tb2)) * f.Lb;
                        float taper = Mathf.Lerp(0.3f, 1f, Smooth(0f, 2.5f, Mathf.Min(ea, eb)));
                        float m = 1f;
                        foreach (var mb in near) { float d = Mathf.Sqrt(mb.SqrDistance(p)); if (d < 1.6f) m = Mathf.Min(m, Smooth(0f, 1.6f, d)); }
                        grid[i, j] = p + f.n * (0.03f + Height(p, f) * taper * m);
                    }
                var verts = new List<Vector3>(); var tris = new List<int>();
                for (int i = 0; i < na; i++)
                    for (int j = 0; j < nb; j++)
                    {
                        if (((i + j) & 1) == 0) AddQuad(verts, tris, grid[i, j], grid[i + 1, j], grid[i + 1, j + 1], grid[i, j + 1], f.n);
                        else AddQuad(verts, tris, grid[i + 1, j], grid[i + 1, j + 1], grid[i, j + 1], grid[i, j], f.n);
                    }
                var uvs = verts.Select(v => UV(v, f.n) / 3f).ToList();
                var mesh = Finish(verts, tris, $"Skin {g.name} {piece.name}", uvs);
                mesh = SaveMesh(mesh, $"{MeshDir}/Skins/Skin {idx++:000} {Sanitize(g.name)} {Sanitize(piece.name)}.asset");
                var go = new GameObject("Skin " + piece.name); go.transform.SetParent(skinRoot, true);
                go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.identity; SetWorldScaleOne(go.transform);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = Mat(piece);
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                go.layer = 0; Static(go);
                nFaces++; nTris += tris.Count / 3;
            }
        }
        AssetDatabase.SaveAssets();
        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(MapT.gameObject.scene);
        return $"rock skins: {nFaces} faces over {groups.Count} rooms/tunnels/shafts, {nTris} triangles, {masks.Count} flatten masks around gameplay props";
    }

    static string Sanitize(string s) => new string(s.Where(ch => char.IsLetterOrDigit(ch) || ch == ' ' || ch == '-').ToArray());
    static void SetWorldScaleOne(Transform t) { var ls = t.lossyScale; var l = t.localScale; t.localScale = new Vector3(l.x / ls.x, l.y / ls.y, l.z / ls.z); }

    // ===================================================================================================== FEATURES
    class Room
    {
        public Transform g; public Bounds box; public float floor, ceil; public Material wall, floorMat, ceilMat, crystal; public Color glow;
        public HashSet<Collider> own = new HashSet<Collider>();
    }

    static HashSet<Collider> ignorable;

    static Room RoomOf(Transform g)
    {
        var pieces = Pieces(g); if (pieces.Count == 0) return null;
        var r = new Room { g = g };
        var center = Union(pieces).center;
        float floor = float.MinValue, ceil = float.MaxValue; Bounds box = default; bool fb = false;
        foreach (var p in pieces)
        {
            var f = FaceOf(p, center); var pb = p.GetComponent<Renderer>().bounds;
            if (f.kind == 0) { floor = Mathf.Max(floor, pb.max.y); r.floorMat = Mat(p); }
            else if (f.kind == 2) { ceil = Mathf.Min(ceil, pb.min.y); r.ceilMat = Mat(p); }
            else r.wall = r.wall ?? Mat(p);
            if (!fb) { box = pb; fb = true; } else box.Encapsulate(pb);
        }
        r.floor = floor == float.MinValue ? box.min.y : floor; r.ceil = ceil == float.MaxValue ? box.max.y : ceil;
        r.wall = r.wall ?? r.floorMat; r.floorMat = r.floorMat ?? r.wall; r.ceilMat = r.ceilMat ?? r.wall;
        box.Expand(new Vector3(-2.4f, 0, -2.4f)); r.box = box;
        foreach (var p in pieces) r.own.Add(p.GetComponent<Collider>());
        var skin = g.Find("Rock Skin"); if (skin != null) foreach (var c in skin.GetComponentsInChildren<Collider>()) r.own.Add(c);
        // crystal material + glow colour: the room's own wall crystals, else any crystal under it
        var cr = g.GetComponentsInChildren<Renderer>(true).FirstOrDefault(x => x.name.Contains("Crystal") && x.sharedMaterial != null && x.sharedMaterial.IsKeywordEnabled("_EMISSION"));
        r.crystal = cr != null ? cr.sharedMaterial : AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/Glowing Crystal.mat");
        var ec = r.crystal.HasProperty("_EmissionColor") ? r.crystal.GetColor("_EmissionColor") : Color.cyan;
        float mx = Mathf.Max(ec.r, ec.g, ec.b, 0.01f); r.glow = new Color(ec.r / mx, ec.g / mx, ec.b / mx);
        return r;
    }

    static bool HitOwn(Room r, Vector3 o, Vector3 d, float dist, out RaycastHit hit)
    {
        if (!Physics.Raycast(o, d, out hit, dist, ~0, QueryTriggerInteraction.Ignore)) return false;
        return r.own.Contains(hit.collider);
    }

    static bool Clear(Vector3 c, float radius)
    {
        foreach (var col in Physics.OverlapSphere(c, radius, ~0, QueryTriggerInteraction.Collide))
            if (!ignorable.Contains(col)) return false;
        return true;
    }

    static GameObject Feature(string name, Transform parent, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3 scale, bool collide)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, true);
        g.transform.SetPositionAndRotation(pos, rot); SetWorldScaleOne(g.transform);
        g.transform.localScale = Vector3.Scale(g.transform.localScale, scale);
        g.AddComponent<MeshFilter>().sharedMesh = mesh; g.AddComponent<MeshRenderer>().sharedMaterial = mat;
        if (collide) { var mc = g.AddComponent<MeshCollider>(); mc.sharedMesh = mesh; mc.convex = true; ignorable.Add(mc); }
        g.layer = 0; Static(g);
        return g;
    }

    static float R(Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

    public static string Features()
    {
        sb = new StringBuilder(); LoadMeshes(); Physics.SyncTransforms();
        var groups = Groups();
        // ignorable for clearance checks: all room structure + skins + decor; everything else is gameplay to keep clear of
        ignorable = new HashSet<Collider>();
        foreach (var g in groups) { var old = g.Find("Rock Features"); if (old != null) Object.DestroyImmediate(old.gameObject); }
        Physics.SyncTransforms();
        foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
        {
            if (c.isTrigger && c.GetComponent<ZoneDiscoveryTrigger>() == null && c.GetComponent<DamageZone>() == null) { ignorable.Add(c); continue; }
            if (IsStructural(c.transform) || c.name.StartsWith("Skin ") || (!c.isTrigger && IsDecorName(c.name))) ignorable.Add(c);
        }
        var totals = new Dictionary<string, int>();
        void Count(string k) => totals[k] = totals.TryGetValue(k, out var v) ? v + 1 : 1;
        int seed = 1;
        foreach (var g in groups)
        {
            var room = RoomOf(g); if (room == null) continue;
            var rnd = new Random(seed++ * 7919);
            var root = new GameObject("Rock Features").transform; root.SetParent(g, true); SetWorldScaleOne(root);
            float H = room.ceil - room.floor;
            bool isZone = g.name.StartsWith("Zone ");
            var box = room.box; var c = box.center;
            var sides = new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };

            // wall probe: from inside the room toward a side; requires the room's own wall at the centre and +-spread
            bool Wall(Vector3 dir, float t, float y, float spread, out RaycastHit hit)
            {
                var tan = Vector3.Cross(Vector3.up, dir);
                float inward = Mathf.Min(4f, Mathf.Abs(Vector3.Dot(box.extents, dir)));
                var basePt = new Vector3(c.x, y, c.z) + tan * t + dir * (Mathf.Abs(Vector3.Dot(box.extents, dir)) - inward);
                if (!HitOwn(room, basePt, dir, inward + 4.5f, out hit) || Vector3.Dot(hit.normal, -dir) < 0.35f) return false;
                foreach (var s in new[] { -spread, spread })
                    if (!HitOwn(room, basePt + tan * s, dir, inward + 4.5f, out var h2) || Mathf.Abs(h2.distance - hit.distance) > 2.8f) return false;
                return true;
            }
            // something solid (wall, skin or old rock) close behind at doorway height - i.e. not an opening
            bool SolidLow(Vector3 dir, float t, float midDist)
            {
                var tan = Vector3.Cross(Vector3.up, dir);
                float inward = Mathf.Min(4f, Mathf.Abs(Vector3.Dot(box.extents, dir)));
                var basePt = new Vector3(c.x, room.floor + 1.0f, c.z) + tan * t + dir * (Mathf.Abs(Vector3.Dot(box.extents, dir)) - inward);
                foreach (var s in new[] { -0.9f, 0f, 0.9f })
                {
                    if (!Physics.Raycast(basePt + tan * s, dir, out var h, inward + 4.5f, ~0, QueryTriggerInteraction.Ignore)) return false;
                    if (!room.own.Contains(h.collider) && !ignorable.Contains(h.collider)) return false;
                    if (h.distance > midDist + 2.5f) return false;
                }
                return true;
            }
            bool Down(Vector3 p, out RaycastHit hit)
            {
                hit = default;
                var o = new Vector3(p.x, room.floor + 2.6f, p.z);
                foreach (var h in Physics.RaycastAll(o, Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore).OrderBy(x => x.distance))
                {
                    if (!room.own.Contains(h.collider)) { if (ignorable.Contains(h.collider)) continue; return false; }
                    if (h.normal.y < 0.45f) continue; // side of a wall bulge: look further down
                    hit = h; return true;
                }
                return false;
            }
            bool Up(Vector3 p, out RaycastHit hit) => HitOwn(room, new Vector3(p.x, room.floor + 1.0f, p.z), Vector3.up, H + 1.5f, out hit) && hit.normal.y < -0.4f;

            foreach (var dir in sides)
            {
                var tan = Vector3.Cross(Vector3.up, dir);
                float half = Mathf.Abs(Vector3.Dot(box.extents, tan));
                // 1) boulders along the floor-wall seam
                for (float t = -half + 1f; t <= half - 1f; t += R(rnd, 2.2f, 3.4f))
                {
                    if (!Wall(dir, t, room.floor + 1.4f, 2.0f, out var h)) continue;
                    float sz = R(rnd, 1.6f, isZone ? 3.4f : 2.4f);
                    var pos = h.point - dir * sz * 0.22f; pos.y = room.floor + sz * 0.22f;
                    if (!Down(pos, out var fh)) continue; pos.y = fh.point.y + sz * 0.18f;
                    if (!Clear(pos, sz * 0.55f + 0.8f)) continue;
                    Feature("Seam Boulder", root, rocks[rnd.Next(rocks.Length)], room.wall, pos, Quaternion.Euler(R(rnd, -15, 15), R(rnd, 0, 360), R(rnd, -15, 15)), new Vector3(sz * R(rnd, 0.8f, 1.2f), sz * R(rnd, 0.55f, 0.85f), sz * R(rnd, 0.8f, 1.2f)), true);
                    Count("seam boulders");
                }
                // 2) hanging rocks along the ceiling-wall seam
                for (float t = -half + 1.5f; t <= half - 1.5f; t += R(rnd, 3.5f, 5.5f))
                {
                    if (!Wall(dir, t, room.ceil - 1.4f, 1.6f, out var h)) continue;
                    float sz = R(rnd, 1.4f, 2.6f);
                    var pos = h.point - dir * sz * 0.2f; pos.y = room.ceil - sz * 0.15f;
                    if (!Clear(pos, sz * 0.5f + 0.5f)) continue;
                    Feature("Ceiling Seam Rock", root, rocks[rnd.Next(rocks.Length)], room.ceilMat, pos, Quaternion.Euler(R(rnd, -20, 20), R(rnd, 0, 360), R(rnd, -20, 20)), new Vector3(sz, sz * R(rnd, 0.5f, 0.8f), sz * R(rnd, 0.8f, 1.2f)), true);
                    Count("ceiling seam rocks");
                }
                // 3) rock ribs (vertical columns hugging the wall)
                if (H > 4f)
                    for (float t = -half + R(rnd, 2f, 4f); t <= half - 2f; t += R(rnd, 5.5f, 8.5f))
                    {
                        if (!Wall(dir, t, room.floor + H * 0.45f, 1.4f, out var h)) continue;
                        if (!SolidLow(dir, t, h.distance)) continue; // never in front of a doorway below
                        float ht = H * R(rnd, 0.5f, 0.9f), w = R(rnd, 0.9f, 1.6f);
                        var pos = h.point - dir * w * 0.25f; pos.y = room.floor + ht * 0.5f - 0.2f;
                        if (!Clear(pos, 0.6f) || !Clear(pos + Vector3.up * ht * 0.35f, 0.6f) || !Clear(pos - Vector3.up * ht * 0.35f, 0.6f)) continue;
                        Feature("Rock Rib", root, rocks[rnd.Next(rocks.Length)], room.wall, pos, Quaternion.LookRotation(-dir) * Quaternion.Euler(R(rnd, -6, 6), R(rnd, -10, 10), R(rnd, -5, 5)), new Vector3(w, ht, w * R(rnd, 0.7f, 1.1f)), true);
                        Count("rock ribs");
                    }
                // 4) cliff shelves (climbable ledges)
                if (isZone && H > 6f)
                {
                    int shelves = rnd.Next(1, 3);
                    for (int k = 0; k < shelves; k++)
                    {
                        float t = R(rnd, -half + 3f, half - 3f), y = room.floor + H * R(rnd, 0.3f, 0.62f);
                        float w = R(rnd, 2.6f, 4.4f), dpt = R(rnd, 1.5f, 2.3f), th = R(rnd, 0.5f, 0.8f);
                        if (!Wall(dir, t, y, w * 0.5f, out var h)) continue;
                        var pos = h.point - dir * dpt * 0.38f; pos.y = y;
                        if (!Clear(pos, Mathf.Max(w, dpt) * 0.55f + 0.6f)) continue;
                        Feature("Cliff Shelf", root, rocks[rnd.Next(rocks.Length)], room.wall, pos, Quaternion.LookRotation(-dir) * Quaternion.Euler(R(rnd, -4, 4), R(rnd, -8, 8), R(rnd, -4, 4)), new Vector3(w, th, dpt), true);
                        // a few chunky rocks under the lip so it reads as a broken cliff, not a plank
                        for (int q = 0; q < 2; q++)
                        {
                            float s2 = R(rnd, 0.8f, 1.4f);
                            var p2 = pos + Vector3.Cross(Vector3.up, dir) * R(rnd, -w * 0.35f, w * 0.35f) + dir * dpt * 0.1f - Vector3.up * (th * 0.5f + s2 * 0.25f);
                            Feature("Shelf Underside", root, rocks[rnd.Next(rocks.Length)], room.wall, p2, Quaternion.Euler(R(rnd, 0, 360), R(rnd, 0, 360), R(rnd, 0, 360)), new Vector3(s2, s2 * 0.7f, s2), false);
                        }
                        Count("cliff shelves");
                    }
                }
                // 5) crystal veins (zigzag lines of embedded glowing shards + one budgeted glow light)
                int veins = isZone ? rnd.Next(1, 3) : (rnd.NextDouble() < 0.35 ? 1 : 0);
                for (int k = 0; k < veins; k++)
                {
                    float t = R(rnd, -half + 2f, half - 2f), y = room.floor + R(rnd, 1.2f, Mathf.Max(1.3f, H * 0.7f));
                    float slope = R(rnd, -0.7f, 0.7f); int shards = rnd.Next(5, 9); var placed = new List<Vector3>();
                    var vroot = new GameObject("Crystal Vein").transform; vroot.SetParent(root, true); SetWorldScaleOne(vroot);
                    for (int q = 0; q < shards; q++)
                    {
                        float tt = t + q * 0.55f + R(rnd, -0.15f, 0.15f), yy = y + q * 0.55f * slope + R(rnd, -0.25f, 0.25f);
                        if (!Wall(dir, tt, yy, 0.4f, out var h)) continue;
                        float len = R(rnd, 0.5f, 1.15f), rad = R(rnd, 0.12f, 0.28f);
                        var outDir = (h.normal + Vector3.up * R(rnd, -0.3f, 0.5f) + Vector3.Cross(Vector3.up, dir) * R(rnd, -0.4f, 0.4f)).normalized;
                        var pos = h.point + outDir * len * 0.2f;
                        var sh = Feature("Vein Crystal", vroot, spikes[rnd.Next(spikes.Length)], room.crystal, pos, Quaternion.FromToRotation(Vector3.down, outDir) * Quaternion.Euler(0, R(rnd, 0, 360), 0), new Vector3(rad, len, rad), false);
                        placed.Add(pos);
                    }
                    if (placed.Count < 3) { Object.DestroyImmediate(vroot.gameObject); continue; }
                    var mid = placed.Aggregate(Vector3.zero, (a, b) => a + b) / placed.Count;
                    var lg = new GameObject("Vein Glow"); lg.transform.SetParent(vroot, true); lg.transform.position = mid + (-dir) * 0.7f;
                    var light = lg.AddComponent<Light>(); light.type = LightType.Point; light.color = room.glow; light.range = 6.5f; light.intensity = 1.3f; light.shadows = LightShadows.None;
                    lg.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
                    var cg = lg.AddComponent<CrystalGlowLight>();
                    var so = new SerializedObject(cg); so.FindProperty("baseIntensity").floatValue = 1.3f; so.ApplyModifiedPropertiesWithoutUndo();
                    Count("crystal veins");
                }
            }

            // 6) stalactites over the ceiling, 7) stalagmites near the walls
            float area = Mathf.Max(1f, box.size.x * box.size.z);
            int nTites = Mathf.RoundToInt(area / (isZone ? 13f : 18f));
            for (int k = 0; k < nTites; k++)
            {
                var p = new Vector3(R(rnd, box.min.x, box.max.x), 0, R(rnd, box.min.z, box.max.z));
                if (!Up(p, out var h)) continue;
                float len = R(rnd, 1.0f, Mathf.Min(isZone ? 4.2f : 2.4f, H - 3.2f)); if (len < 0.8f) continue;
                float rad = len * R(rnd, 0.22f, 0.36f);
                var pos = h.point + Vector3.up * 0.35f - Vector3.up * len * 0.5f;
                if (!Clear(pos, rad + 0.4f) || !Clear(pos - Vector3.up * len * 0.45f, rad + 0.6f)) continue;
                Feature("Stalactite", root, spikes[rnd.Next(spikes.Length)], room.ceilMat, pos, Quaternion.Euler(R(rnd, -6, 6), R(rnd, 0, 360), R(rnd, -6, 6)), new Vector3(rad * 2f, len, rad * 2f), true);
                Count("stalactites");
                if (rnd.NextDouble() < 0.35) // drip-fed twin cluster
                {
                    float l2 = len * R(rnd, 0.35f, 0.6f); var p2 = pos + new Vector3(R(rnd, -0.6f, 0.6f), (len - l2) * 0.5f, R(rnd, -0.6f, 0.6f));
                    if (Clear(p2, rad)) { Feature("Stalactite", root, spikes[rnd.Next(spikes.Length)], room.ceilMat, p2, Quaternion.Euler(R(rnd, -8, 8), R(rnd, 0, 360), R(rnd, -8, 8)), new Vector3(rad * 1.2f, l2, rad * 1.2f), true); Count("stalactites"); }
                }
            }
            foreach (var dir in sides)
            {
                var tan = Vector3.Cross(Vector3.up, dir); float half = Mathf.Abs(Vector3.Dot(box.extents, tan));
                for (float t = -half + 1.5f; t <= half - 1.5f; t += R(rnd, 3.8f, 6.5f))
                {
                    if (!Wall(dir, t, room.floor + 1.2f, 2.4f, out var h)) continue;
                    var p = h.point - dir * R(rnd, 1.8f, 3.6f);
                    if (!Down(p, out var fh)) continue;
                    float ht = R(rnd, 0.8f, isZone ? 2.6f : 1.4f), rad = ht * R(rnd, 0.28f, 0.42f);
                    var pos = fh.point + Vector3.up * (ht * 0.5f - 0.15f);
                    if (!Clear(pos, rad + 1.6f)) continue;
                    Feature("Stalagmite", root, spikes[rnd.Next(spikes.Length)], room.floorMat, pos, Quaternion.Euler(180f + R(rnd, -6, 6), R(rnd, 0, 360), R(rnd, -6, 6)), new Vector3(rad * 2f, ht, rad * 2f), true);
                    Count("stalagmites");
                }
            }
        }
        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(MapT.gameObject.scene);
        return "features: " + string.Join(", ", totals.Select(kv => $"{kv.Value} {kv.Key}"));
    }

    // ===================================================================================================== SNAP
    public static string Snap()
    {
        sb = new StringBuilder(); Physics.SyncTransforms();
        var groups = Groups();
        var skinCols = new HashSet<Collider>(groups.SelectMany(g => g.GetComponentsInChildren<Collider>().Where(c => c.name.StartsWith("Skin ") || IsStructural(c.transform))));
        bool Ground(Collider c) => skinCols.Contains(c) || (!c.isTrigger && (IsStructural(c.transform) || c.transform.parent?.name == "Rock Features"));
        int nN = 0, nG = 0, nE = 0, nW = 0, nC = 0, nL = 0;

        RaycastHit? Cast(Vector3 o, Vector3 d, float dist, Transform self)
        {
            var hits = Physics.RaycastAll(o, d, dist, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance);
            foreach (var h in hits) { if (self != null && h.collider.transform.IsChildOf(self)) continue; if (Ground(h.collider)) return h; }
            return null;
        }
        // floor props
        foreach (var n in Object.FindObjectsByType<OreNode>(FindObjectsSortMode.None)) { var h = Cast(n.transform.position + Vector3.up * 2.5f, Vector3.down, 6f, n.transform); if (h.HasValue) { n.transform.position = h.Value.point - Vector3.up * 0.04f; nN++; } }
        foreach (var g in Object.FindObjectsByType<LaunchGeyser>(FindObjectsSortMode.None)) { var h = Cast(g.transform.position + Vector3.up * 2.5f, Vector3.down, 6f, g.transform); if (h.HasValue) { g.transform.position = h.Value.point - Vector3.up * 0.05f; nG++; } }
        var ev = GameObject.Find("Cave Events");
        foreach (Transform grp in ev.transform)
            if (grp.name.Contains("Spawn Points"))
                foreach (Transform p in grp) { var h = Cast(p.position + Vector3.up * 3f, Vector3.down, 8f, null); if (h.HasValue && Mathf.Abs(h.Value.point.y - p.position.y) < 3.5f) { p.position = h.Value.point; nE++; } }

        // decor crystals buried by the bumpy walls: push each cluster out to the new surface along the wall normal
        var glowLights = Object.FindObjectsByType<CrystalGlowLight>(FindObjectsSortMode.None).Where(l => l.transform.parent != null && l.transform.parent.name != "Crystal Vein").Select(l => l.transform).ToList();
        var moved = new List<(Vector3 from, Vector3 delta)>();
        foreach (var g in groups)
        {
            var pieces = Pieces(g); if (pieces.Count == 0) continue;
            var center = Union(pieces).center;
            var faces = pieces.Select(p => FaceOf(p, center)).ToList();
            foreach (var t in g.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Crystal Cluster" || t.name == "Hanging Cluster" || t.name == "Crack" || t.name == "Ledge Crystal").ToList())
            {
                var pos = t.position;
                // nearest face
                Face best = null; float bd = float.MaxValue;
                foreach (var f in faces)
                {
                    float d = Mathf.Abs(Vector3.Dot(pos - f.c, f.n));
                    var rel = pos - f.c; if (Mathf.Abs(Vector3.Dot(rel, f.a)) > f.La * 0.5f + 0.5f || Mathf.Abs(Vector3.Dot(rel, f.b)) > f.Lb * 0.5f + 0.5f) continue;
                    if (d < bd) { bd = d; best = f; }
                }
                if (best == null || bd > 2.5f) continue;
                var h = Cast(pos + best.n * 4f, -best.n, 8f, t);
                if (!h.HasValue) continue;
                float push = Vector3.Dot(h.Value.point - pos, best.n);
                if (push <= 0.02f) continue;
                var delta = best.n * (push + 0.03f);
                t.position += delta; moved.Add((pos, delta));
                if (t.name == "Crack") nC++; else nW++;
            }
        }
        foreach (var l in glowLights)
        {
            var near = moved.Where(m => (m.from - l.position).sqrMagnitude < 2.5f * 2.5f).OrderBy(m => (m.from - l.position).sqrMagnitude).FirstOrDefault();
            if (near.delta != Vector3.zero) { l.position += near.delta; nL++; }
        }
        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(MapT.gameObject.scene);
        return $"snapped: {nN} ore nodes, {nG} geysers, {nE} event points onto the rock; pushed {nW} crystal clusters + {nC} glowing cracks out of the bumpy walls/floors (+{nL} glow lights with them)";
    }

    // ===================================================================================================== LIGHTING
    public static string Lighting()
    {
        sb = new StringBuilder();
        // darker ambient + fog in Zones 1-6 (Hub keeps its warm profile); exp^2 fog tuned for 3x distances
        var hl = Object.FindFirstObjectByType<HeadlampController>(FindObjectsInactive.Include);
        var so = new SerializedObject(hl); var zs = so.FindProperty("zones");
        for (int i = 0; i < zs.arraySize; i++)
        {
            var z = zs.GetArrayElementAtIndex(i); var name = z.FindPropertyRelative("name").stringValue;
            if (name == "Hub Room") continue;
            var amb = z.FindPropertyRelative("ambient"); amb.colorValue = amb.colorValue * 0.55f;
            var fc = z.FindPropertyRelative("fogColor"); fc.colorValue = fc.colorValue * 0.7f;
            var fd = z.FindPropertyRelative("fogDensity"); fd.floatValue *= 0.8f;
            sb.AppendLine($"{name}: ambient {amb.colorValue.r:0.000}/{amb.colorValue.g:0.000}/{amb.colorValue.b:0.000}, fog density {fd.floatValue:0.000}");
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        RenderSettings.fogMode = FogMode.ExponentialSquared;

        // atmosphere particles: fill the 3x rooms, denser + a bit bigger, more particle lights
        var atm = MapT.Find("Zone Atmosphere");
        Light lightTemplate = null; Material sporeMat = null;
        foreach (var ps in atm.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (ps.name.EndsWith("Spores")) continue;
            var sh = ps.shape; if (sh.scale.x < 20f) sh.scale *= K * 0.92f;
            var m = ps.main; m.maxParticles = Mathf.Min(m.maxParticles * 4, 1400);
            m.startSize = Mul(m.startSize, 1.5f);
            var em = ps.emission; em.rateOverTime = Mul(em.rateOverTime, 4f);
            var lm = ps.lights; if (lm.enabled) { lm.maxLights = Mathf.Max(lm.maxLights, 6); lm.rangeMultiplier *= 1.6f; lightTemplate = lightTemplate ?? lm.light; }
            sporeMat = sporeMat ?? ps.GetComponent<ParticleSystemRenderer>().sharedMaterial;
        }
        lightTemplate = lightTemplate ?? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/FX/Particle Glow Light.prefab")?.GetComponent<Light>();
        // glowing spores drifting up from every zone floor
        var themes = new (string zone, Color col)[]
        {
            ("Zone 1", new Color(1f, 0.78f, 0.45f)), ("Zone 2", new Color(0.35f, 0.9f, 1f)), ("Zone 3", new Color(0.78f, 0.45f, 1f)),
            ("Zone 4", new Color(1f, 0.45f, 0.12f)), ("Zone 5", new Color(0.9f, 0.3f, 1f)), ("Zone 6", new Color(1f, 0.85f, 0.4f)),
        };
        int nSp = 0;
        foreach (var (zone, col) in themes)
        {
            var g = MapT.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith(zone + " ")); if (g == null) continue;
            var room = RoomOf(g); if (room == null) continue;
            var name = zone + " Glowing Spores";
            var old = atm.Find(name); if (old != null) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject(name); go.transform.SetParent(atm, true);
            go.transform.position = new Vector3(room.box.center.x, room.floor + (room.ceil - room.floor) * 0.35f, room.box.center.z);
            SetWorldScaleOne(go.transform);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main; main.loop = true; main.prewarm = true; main.startLifetime = new ParticleSystem.MinMaxCurve(9f, 15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f); main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
            main.startColor = new ParticleSystem.MinMaxGradient(col, Color.Lerp(col, Color.white, 0.4f));
            main.maxParticles = 220; main.simulationSpace = ParticleSystemSimulationSpace.World; main.gravityModifier = -0.01f;
            var em = ps.emission; em.rateOverTime = 16f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(room.box.size.x + 2f, (room.ceil - room.floor) * 0.6f, room.box.size.z + 2f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.25f; noise.frequency = 0.25f; noise.scrollSpeed = 0.1f;
            var col2 = ps.colorOverLifetime; col2.enabled = true;
            var grad = new Gradient(); grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.2f), new GradientAlphaKey(1, 0.75f), new GradientAlphaKey(0, 1) });
            col2.color = grad;
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.6f), new Keyframe(0.5f, 1f), new Keyframe(1, 0.4f)));
            if (lightTemplate != null)
            {
                var lm = ps.lights; lm.enabled = true; lm.light = lightTemplate; lm.ratio = 0.04f; lm.maxLights = 5; lm.useParticleColor = true;
                lm.rangeMultiplier = 2.2f; lm.intensityMultiplier = 1.2f; lm.sizeAffectsRange = false;
            }
            var rend = go.GetComponent<ParticleSystemRenderer>(); rend.sharedMaterial = sporeMat; rend.renderMode = ParticleSystemRenderMode.Billboard;
            nSp++;
        }
        sb.AppendLine($"atmosphere particles resized to the 3x rooms (x4 density); {nSp} glowing spore systems with particle lights");

        // cave acoustics
        int nRv = 0;
        foreach (var g in Groups())
        {
            if (g.name == "Drop Shaft" || g.name == "Hub East Connector") continue;
            var room = RoomOf(g); if (room == null) continue;
            var old = g.Find("Cave Reverb"); if (old != null) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject("Cave Reverb"); go.transform.SetParent(g, true); go.transform.position = new Vector3(room.box.center.x, (room.floor + room.ceil) * 0.5f, room.box.center.z);
            var z = go.AddComponent<AudioReverbZone>();
            bool zone = g.name.StartsWith("Zone ");
            z.reverbPreset = zone ? AudioReverbPreset.Cave : AudioReverbPreset.StoneCorridor;
            var ext = room.box.extents; float minE = Mathf.Min(ext.x, ext.z) + 2.4f, maxE = new Vector2(ext.x + 2.4f, ext.z + 2.4f).magnitude;
            z.minDistance = minE * 0.85f; z.maxDistance = maxE;
            nRv++;
        }
        sb.AppendLine($"{nRv} cave AudioReverbZones (Cave in zones, StoneCorridor in tunnels)");
        EditorSceneManager.MarkSceneDirty(MapT.gameObject.scene);
        return sb.ToString();
    }

    static ParticleSystem.MinMaxCurve Mul(ParticleSystem.MinMaxCurve c, float k)
    {
        switch (c.mode)
        {
            case ParticleSystemCurveMode.Constant: c.constant *= k; break;
            case ParticleSystemCurveMode.TwoConstants: c.constantMin *= k; c.constantMax *= k; break;
            default: c.curveMultiplier *= k; break;
        }
        return c;
    }

    // ===================================================================================================== VERIFY
    static bool ok;
    static void Check(bool c, string what) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + what); }

    /// Rays in 300 directions from each room's centre: any that hit nothing escaped the cave into the void.
    public static string Leaks()
    {
        sb = new StringBuilder(); Physics.SyncTransforms();
        int total = 0;
        foreach (var g in Groups())
        {
            var pieces = Pieces(g); if (pieces.Count == 0) continue;
            var b = Union(pieces); var c = b.center; int miss = 0;
            for (int i = 0; i < 300; i++)
            {
                float y = 1f - 2f * (i + 0.5f) / 300f, r = Mathf.Sqrt(1 - y * y), th = i * 2.39996f;
                var d = new Vector3(Mathf.Cos(th) * r, y, Mathf.Sin(th) * r);
                if (!Physics.Raycast(c, d, 2000f, ~0, QueryTriggerInteraction.Ignore)) miss++;
            }
            total += miss;
            if (miss > 0) sb.AppendLine($"  {g.name}: {miss}/300 rays escape");
        }
        return $"escaping rays total {total}\n" + sb;
    }

    public static string Verify()
    {
        sb = new StringBuilder(); ok = true; Physics.SyncTransforms();
        var player = Object.FindFirstObjectByType<GorillaLocomotion.Player>(); int mask = player.locomotionEnabledLayers.value;
        var groups = Groups();
        var rooms = groups.Select(RoomOf).Where(r => r != null).ToList();

        // 1) sizes
        foreach (var r in rooms.Where(r => r.g.name.StartsWith("Zone ")))
            sb.AppendLine($"     {r.g.name}: {r.box.size.x + 2.4f:0} x {r.box.size.z + 2.4f:0} m floor, {r.ceil - r.floor:0} m high");

        // 2) walkable layers
        var caveCols = groups.SelectMany(g => g.GetComponentsInChildren<Collider>(true)).Where(c => !c.isTrigger).ToList();
        Check(caveCols.All(c => (mask & (1 << c.gameObject.layer)) != 0), $"all {caveCols.Count} solid cave colliders are on GorillaLocomotion layers (mask {mask})");
        var skins = groups.SelectMany(g => g.GetComponentsInChildren<MeshCollider>(true)).Where(c => c.name.StartsWith("Skin ")).ToList();
        Check(skins.Count > 0 && skins.All(s => s.sharedMesh != null && !s.convex), $"{skins.Count} rock-skin mesh colliders");
        var feats = groups.SelectMany(g => g.GetComponentsInChildren<MeshCollider>(true)).Where(c => c.transform.parent != null && c.transform.parent.name == "Rock Features").ToList();
        Check(feats.Count > 0 && feats.All(f => f.convex), $"{feats.Count} climbable boulder/stalactite/stalagmite/shelf colliders");

        // 3) triggers
        var zt = Object.FindObjectsByType<ZoneDiscoveryTrigger>(FindObjectsSortMode.None);
        Check(zt.Length > 0 && zt.All(t => t.GetComponents<Collider>().All(c => c.isTrigger)), $"{zt.Length} zone discovery triggers keep Is Trigger = true");
        foreach (var t in zt)
        {
            var b = t.GetComponent<Collider>().bounds;
            Check(rooms.Any(r => { var rb = r.box; rb.Expand(new Vector3(6f, 4f, 6f)); return rb.Contains(b.center); }), $"{t.name} sits inside the expanded caves ({b.center:0.0}, size {b.size:0.0})");
        }

        // 4) floors everywhere (no holes to fall through) - every 2 m inside each room
        int holes = 0, probes = 0; var holeList = new List<string>();
        foreach (var r in rooms)
            for (float x = r.box.min.x + 0.5f; x <= r.box.max.x - 0.5f; x += 2f)
                for (float z = r.box.min.z + 0.5f; z <= r.box.max.z - 0.5f; z += 2f)
                {
                    var o = new Vector3(x, r.ceil - 0.6f, z);
                    if (Physics.CheckSphere(o, 0.1f, ~0, QueryTriggerInteraction.Ignore)) continue; // inside rock
                    probes++;
                    if (!Physics.Raycast(o, Vector3.down, 200f, ~0, QueryTriggerInteraction.Ignore)) { holes++; if (holeList.Count < 6) holeList.Add($"{r.g.name} {o:0}"); }
                }
        Check(holes == 0, $"{probes} floor probes: {holes} bottomless" + (holeList.Count > 0 ? " -> " + string.Join(", ", holeList) : ""));

        // 5) kill height + safety net cover every cave
        var net = Object.FindFirstObjectByType<ChasmSafetyNet>(); var nso = new SerializedObject(net); float kill = nso.FindProperty("killHeight").floatValue;
        float lowest = rooms.Min(r => r.floor);
        Check(kill < lowest - 5f, $"kill height {kill:0.0} is below the lowest cave floor ({lowest:0.0})");
        var nb = net.GetComponent<Collider>().bounds;
        var zoneRooms = rooms.Where(r => r.g.name.StartsWith("Zone ")).ToList();
        Check(zoneRooms.All(r => r.box.center.x > nb.min.x && r.box.center.x < nb.max.x && r.box.center.z > nb.min.z && r.box.center.z < nb.max.z), $"safety net ({nb.min.x:0}..{nb.max.x:0}, {nb.min.z:0}..{nb.max.z:0}) spans every zone");

        // 6) nothing floating: ore nodes / geysers / geodes rest on rock
        foreach (var n in Object.FindObjectsByType<OreNode>(FindObjectsSortMode.None))
        {
            bool hit = Physics.Raycast(n.transform.position + Vector3.up * 0.3f, Vector3.down, out var h, 0.8f, ~0, QueryTriggerInteraction.Ignore) || Physics.Raycast(n.transform.position + Vector3.up * 0.3f, Vector3.down, out h, 0.8f, ~0, QueryTriggerInteraction.Ignore);
            var hits = Physics.RaycastAll(n.transform.position + Vector3.up * 0.4f, Vector3.down, 0.9f, ~0, QueryTriggerInteraction.Ignore).Where(x => !x.collider.transform.IsChildOf(n.transform)).ToList();
            Check(hits.Count > 0, $"ore node {n.name} rests on rock at {n.transform.position:0.0}");
        }
        foreach (var g in Object.FindObjectsByType<MegaGeode>(FindObjectsSortMode.None))
        {
            var hits = Physics.RaycastAll(g.transform.position + Vector3.up * 0.5f, Vector3.down, 1.2f, ~0, QueryTriggerInteraction.Ignore).Where(x => !x.collider.transform.IsChildOf(g.transform)).ToList();
            Check(hits.Count > 0, $"{g.name} rests on its shelf at {g.transform.position:0.0}");
        }
        foreach (var g in Object.FindObjectsByType<LaunchGeyser>(FindObjectsSortMode.None))
        {
            var hits = Physics.RaycastAll(g.transform.position + Vector3.up * 0.5f, Vector3.down, 1.2f, ~0, QueryTriggerInteraction.Ignore).Where(x => !x.collider.transform.IsChildOf(g.transform)).ToList();
            Check(hits.Count > 0, $"{g.name} sits on the floor at {g.transform.position:0.0}");
        }

        // 7) lift path stays clear of the new rock
        var el = Object.FindFirstObjectByType<ShaftElevator>(); var eso = new SerializedObject(el); var path = eso.FindProperty("path");
        var skinSet = new HashSet<Collider>(skins.Cast<Collider>().Concat(feats));
        int blocked = 0;
        for (int i = 0; i < path.arraySize - 1; i++)
        {
            var a = path.GetArrayElementAtIndex(i).vector3Value; var b = path.GetArrayElementAtIndex(i + 1).vector3Value;
            foreach (var h in Physics.SphereCastAll(a, 0.8f, (b - a).normalized, (b - a).magnitude, ~0, QueryTriggerInteraction.Ignore)) if (skinSet.Contains(h.collider)) blocked++;
        }
        Check(blocked == 0, $"lift car path ({path.arraySize} points) clear of rock skins/features ({blocked} hits)");

        // 8) connectivity: flood from the Hub door through the caves (gates + doors count as open)
        sb.AppendLine(Flood(rooms));
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }

    static string Flood(List<Room> rooms)
    {
        const float cell = 1.0f, rad = 0.4f;
        var passable = new HashSet<Collider>(Object.FindObjectsByType<BreakableGate>(FindObjectsSortMode.None).SelectMany(g => g.GetComponentsInChildren<Collider>()));
        var allowed = rooms.Select(r => { var b = r.box; b.Expand(new Vector3(5f, 0, 5f)); b.SetMinMax(new Vector3(b.min.x, r.floor - 1f, b.min.z), new Vector3(b.max.x, r.ceil + 1f, b.max.z)); return b; }).ToList();
        var con = new Bounds(); con.SetMinMax(new Vector3(-0.5f, -1.2f, 5f), new Vector3(4f, 2f, 8f)); allowed.Add(con);
        bool Free(Vector3 p)
        {
            foreach (var c in Physics.OverlapSphere(p, rad, ~0, QueryTriggerInteraction.Ignore)) if (!passable.Contains(c)) return false;
            return true;
        }
        var start = new Vector3(1.6f, 0.2f, 6.6f);
        var seen = new HashSet<Vector3Int>(); var q = new Queue<Vector3Int>();
        Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x / cell), Mathf.RoundToInt(p.y / cell), Mathf.RoundToInt(p.z / cell));
        Vector3 Pos(Vector3Int k) => new Vector3(k.x * cell, k.y * cell, k.z * cell);
        var s0 = Key(start); seen.Add(s0); q.Enqueue(s0);
        var dirs = new[] { Vector3Int.right, Vector3Int.left, Vector3Int.up, Vector3Int.down, new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1) };
        int limit = 1500000;
        while (q.Count > 0 && seen.Count < limit)
        {
            var k = q.Dequeue();
            foreach (var d in dirs)
            {
                var n = k + d; if (seen.Contains(n)) continue;
                var p = Pos(n); if (!allowed.Any(a => a.Contains(p))) continue;
                seen.Add(n); if (Free(p)) q.Enqueue(n);
            }
        }
        var reached = new HashSet<Vector3Int>(seen.Where(k => Free(Pos(k))));
        var s = new StringBuilder();
        foreach (var r in rooms.Where(r => r.g.name.StartsWith("Zone ")))
        {
            var b = r.box; bool any = reached.Any(k => { var p = Pos(k); return p.x > b.min.x && p.x < b.max.x && p.z > b.min.z && p.z < b.max.z && p.y > r.floor && p.y < r.ceil; });
            Check(any, $"{r.g.name} reachable on foot/climbing from the Hub door");
        }
        s.AppendLine($"     flood: {reached.Count} open 1 m cells reached");
        return s.ToString();
    }

    public static string Save()
    {
        var s = EditorSceneManager.GetActiveScene();
        return $"saved {s.path}: {EditorSceneManager.SaveScene(s)}";
    }
}
