using System.Collections.Generic;
using System.Linq;
using System.Text;
using GarMonkz.Mining;
using GarMonkz.Survival;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Builds the Hub Zipline Station and one zipline per zone. Each cable runs from the station (inside the Hub, out
/// through a window in its east wall) across the open Great Chasm to a railed landing ledge; a short connector tunnel
/// leads from the ledge through a doorway into the zone. Ledge/tunnel spots are found by searching every wall of
/// the zone and checking cable, rider and tunnel clearance with physics queries; each built zipline becomes an
/// obstacle for the next. Also builds lock barriers, Zone Discovery triggers and the chasm safety net.
/// Build() does NOT save: inspect, then call Save() (or Revert() to reload the scene from disk).
public static class Ziplines
{
    static readonly string[] ZoneRoots = { null, "Zone 1 - Shallow Cave", "Zone 2 - Deep Crystal Cavern", "Zone 3 - Amethyst Geode Rift", "Zone 4 - Molten Magma Chasm", "Zone 5 - Void Crystal Abyss", "Zone 6 - Core Titan Vault" };
    static readonly string[] ZoneNames = { null, "Shallow Cave", "Deep Crystal Cavern", "Amethyst Geode Rift", "Molten Magma Chasm", "Void Crystal Abyss", "Core Titan Vault" };
    static readonly Color[] ZoneColors = { Color.white, new Color(0.55f, 0.85f, 1f), new Color(0.6f, 0.75f, 1f), new Color(0.8f, 0.5f, 1f), new Color(1f, 0.55f, 0.2f), new Color(0.7f, 0.35f, 1f), new Color(1f, 0.92f, 0.6f) };
    // The passage each zone is entered through on foot, and the walking direction at its far end.
    static readonly (string tunnel, Vector3 dir)[] Entrances = { default, ("Tunnel 1", Vector3.forward), ("Tunnel 3 - Tier Gate", Vector3.forward), ("Tunnel 4 - Tier 3 Gate", Vector3.forward), ("Tunnel 5b - Rift Gallery", Vector3.right), ("Tunnel 6 - Tier 5 Gate", Vector3.back), ("Tunnel 7 - Tier 6 Gate", Vector3.back) };

    const float AnchorX = 9.0f, AnchorY = 1.45f, HangLength = 0.6f, BalconyX = 9.6f, HubFloor = -0.88f;
    // Handles hang in a row from the gantry at the edge of the Zipline Station balcony, out over the Great Shaft.
    static readonly Vector3[] AnchorSlots =
    {
        new Vector3(AnchorX, AnchorY, -1.6f), new Vector3(AnchorX, AnchorY, -0.75f), new Vector3(AnchorX, AnchorY, 0.1f),
        new Vector3(AnchorX, AnchorY, 0.95f), new Vector3(AnchorX, AnchorY, 1.8f), new Vector3(AnchorX, AnchorY, 2.65f),
        new Vector3(AnchorX, AnchorY, 3.5f), new Vector3(AnchorX, AnchorY, 4.35f),
    };
    static bool NorthRow(Vector3 anchor) => false;
    static readonly Rect EastWindowZY = Rect.MinMaxRect(-2.0f, -0.5f, 4.9f, 2.05f);   // hub wall x = 5.6..6.0
    static readonly Rect NorthWindowXY = Rect.MinMaxRect(3.85f, 0.35f, 5.25f, 2.1f);  // hub wall z = 5.6..6.0

    static readonly string[] DecorWords = { "Rocks", "Crystals", "Cracks", "Boulders", "Stalag", "Pebbles", "Light Shafts" };

    /// Decorative rocks / crystals inside a zone (safe to clear out of a new doorway). Never ore nodes, ledges or hazards.
    static bool IsDecor(Transform t)
    {
        if (t.GetComponentInParent<IMineable>() != null) return false;
        var a = t;
        while (a.parent != null && !(a.parent.name.StartsWith("Zone ") && a.parent.parent != null && a.parent.parent.name == "Cave Map")) a = a.parent;
        if (a.parent == null || a.name.Contains("Ledge")) return false;
        return DecorWords.Any(w => a.name.Contains(w));
    }

    static bool Blocked(Vector3 center, Vector3 half, Quaternion rot, params Transform[] ignore) =>
        Physics.OverlapBox(center, half, rot, ~0, QueryTriggerInteraction.Ignore).Any(h => !ignore.Contains(h.transform) && !IsDecor(h.transform));

    /// Removes decorative rocks/crystals (with or without colliders) whose bounds intersect a box.
    static int ClearDecor(Vector3 center, Vector3 half, Quaternion rot)
    {
        var obb = new Bounds(center, Vector3.zero);
        foreach (var sx in new[] { -1, 1 }) foreach (var sy in new[] { -1, 1 }) foreach (var sz in new[] { -1, 1 })
            obb.Encapsulate(center + rot * Vector3.Scale(half, new Vector3(sx, sy, sz)));
        int n = 0;
        foreach (var r in Map.GetComponentsInChildren<Renderer>(true).ToArray())
        {
            if (r == null || !IsDecor(r.transform) || !r.bounds.Intersects(obb)) continue;
            var local = Quaternion.Inverse(rot) * (r.bounds.center - center);
            if (Mathf.Abs(local.x) > half.x + r.bounds.extents.magnitude || Mathf.Abs(local.y) > half.y + r.bounds.extents.magnitude || Mathf.Abs(local.z) > half.z + r.bounds.extents.magnitude) continue;
            Object.DestroyImmediate(r.gameObject); n++;
        }
        return n;
    }

    const float TunnelW = 2.2f, Slab = 0.4f, Ledge = 3.2f;
    static float TunnelH = 3.0f; // 2.6 for Zone 4, whose landing opens into the (lower) Rift Gallery

    static Transform Map => GameObject.Find("Cave Map").transform;

    class Plan
    {
        public int zone; public Transform wall; public Vector3 n, doorOuter, top, bottom; public float c, T, floorTop, score; public string exit; public int along;
    }

    // ================================================================ entry points
    public static string Save()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        return "Saved: " + EditorSceneManager.SaveScene(scene);
    }

    public static string Revert()
    {
        var path = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
        EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        return "Reloaded " + path;
    }

    public static string Build()
    {
        var sb = new StringBuilder();
        if (GameObject.Find("Zipline Network") != null) return "Zipline Network already exists - skipped.";
        Physics.SyncTransforms();
        M.Load();

        var net = new GameObject("Zipline Network").transform;
        var station = new GameObject("Zipline Station").transform; station.SetParent(net, false);
        BuildHubWindows(station);
        // The station's own safety walls must not count as obstacles for the cables leaving it.
        var stationColliders = station.GetComponentsInChildren<Collider>().Where(c => c.enabled).ToArray();
        foreach (var c in stationColliders) c.enabled = false;
        Physics.SyncTransforms();

        var temp = new List<GameObject>();
        var plans = new List<Plan>();
        var usedAnchors = new HashSet<Vector3>();
        try
        {
            foreach (int z in new[] { 2, 3, 1, 4, 5, 6 })
            {
                var p = BestPlan(z, usedAnchors, sb);
                if (p == null) { sb.AppendLine($"!! Zone {z}: no route found - no zipline built"); continue; }
                usedAnchors.Add(p.top);
                string wallName = p.wall.name;
                BuildLanding(p, net);
                plans.Add(p);
                temp.Add(CableObstacle(p));
                Physics.SyncTransforms();
                sb.AppendLine($"Zone {z}: anchor {p.top.ToString("0.0")} ({p.exit}), cable {(p.bottom - p.top).magnitude:0.0} m (drop {p.top.y - p.bottom.y:0.0} m), ledge {p.bottom.ToString("0.0")}, tunnel {p.T:0.0} m into {wallName}");
            }
        }
        finally { foreach (var t in temp) Object.DestroyImmediate(t); foreach (var c in stationColliders) c.enabled = true; Physics.SyncTransforms(); }

        foreach (var p in plans) BuildZipline(p, net);
        BuildStationFrame(station, plans);
        BuildDiscoveryTriggers(sb);
        BuildChasm(net, plans);

        var cam = Object.FindFirstObjectByType<GorillaLocomotion.Player>().headCollider.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.008f, 0.007f, 0.012f, 1f);
        EditorUtility.SetDirty(cam);
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return sb.ToString();
    }

    // ================================================================ planning
    static Plan BestPlan(int zone, HashSet<Vector3> usedAnchors, StringBuilder log)
    {
        // Zone 4's floor is lava: its zipline lands in the Rift Gallery, right outside its entrance ledge.
        TunnelH = zone == 4 ? 2.6f : 3.0f;
        var root = zone == 4 ? Map.Find("Tunnel 5b - Rift Gallery") : Map.Find(ZoneRoots[zone]);
        var floorT = root.Find("Floor");
        var fb = floorT.GetComponent<Renderer>().bounds;
        float floorTop = fb.max.y; var center = fb.center;
        Plan best = null; int tried = 0; var reasons = new Dictionary<string, int>();
        void Rej(string r) { reasons[r] = reasons.TryGetValue(r, out var k) ? k + 1 : 1; }

        foreach (Transform w in root)
        {
            if (!(w.name.StartsWith("Wall") || w.name.StartsWith("Corridor Wall")) || w.GetComponent<MeshRenderer>() == null) continue;
            var wb = w.GetComponent<Renderer>().bounds;
            if (wb.min.y > floorTop + 0.05f || wb.max.y < floorTop + TunnelH - 0.01f) continue;
            bool thinX = wb.size.x < wb.size.z; int along = thinX ? 2 : 0, nAx = thinX ? 0 : 2;
            var n = thinX ? new Vector3(Mathf.Sign(wb.center.x - center.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(wb.center.z - center.z)); // outward
            float outer = n[nAx] > 0 ? wb.max[nAx] : wb.min[nAx];
            for (float c = wb.min[along] + TunnelW * 0.5f + 0.35f; c <= wb.max[along] - TunnelW * 0.5f - 0.35f; c += 0.35f)
            {
                var doorOuter = new Vector3(); doorOuter[along] = c; doorOuter[nAx] = outer; doorOuter.y = floorTop;
                // the doorway itself must be clear inside the zone (no rocks / nodes right behind the wall)
                var inside = doorOuter - n * (wb.size[nAx] + 0.65f); inside.y = floorTop + 1.3f;
                if (Blocked(inside, new Vector3(0.95f, 1.1f, 0.5f), Quaternion.LookRotation(n), w, floorT)) { Rej("doorway blocked inside"); continue; }

                for (float T = 0.5f; T <= 30f; T += 1.5f)
                {
                    tried++;
                    var rot = Quaternion.LookRotation(n);
                    var tc = doorOuter + n * (T * 0.5f + 0.02f); tc.y = floorTop + TunnelH * 0.5f;
                    if (Blocked(tc, new Vector3(TunnelW * 0.5f + Slab, TunnelH * 0.5f + Slab, T * 0.5f), rot)) { Rej("tunnel blocked"); break; }
                    var lc = doorOuter + n * (T + Ledge * 0.5f + 0.05f); lc.y = floorTop + 1.6f;
                    if (Blocked(lc, new Vector3(Ledge * 0.5f + 0.15f, 2.1f, Ledge * 0.5f + 0.1f), rot)) { Rej("ledge blocked"); continue; }

                    var ledgeCenter = doorOuter + n * (T + Ledge * 0.5f);
                    foreach (var top in AnchorSlots)
                    {
                        if (usedAnchors.Contains(top)) continue;
                        var f = new Vector3(ledgeCenter.x - top.x, 0, ledgeCenter.z - top.z).normalized;
                        var bottom = ledgeCenter + f * 0.8f;
                        bottom.y = zone == 1 ? Mathf.Min(floorTop + 2.55f, top.y - 0.4f) : floorTop + 2.6f;
                        if (bottom.y - floorTop < 1.85f) { Rej("no descent"); continue; }
                        var d = bottom - top; var dn = d.normalized;
                        string exit = "station balcony"; var exitPoint = top + dn * 0.6f;
                        var a = exitPoint + dn * 0.45f; var b = bottom - dn * 0.3f;
                        if (!Clear(a, b, 0.18f, 0f) || !Clear(a, b, 0.35f, 1.0f) || !Clear(a, b, 0.3f, 1.6f)) { Rej("cable blocked"); continue; }
                        float score = 0f;
                        foreach (var r in new[] { 0.6f, 0.9f, 1.2f }) if (Clear(a, b, r, 1.0f)) score = r; else break;
                        // north-bound cables take the north end of the gantry, east/south-bound ones the south end (no crossings)
                        float anchorN = Mathf.InverseLerp(AnchorSlots.Min(q => q.z), AnchorSlots.Max(q => q.z), top.z);
                        score -= Mathf.Abs(anchorN - Mathf.Clamp01(f.z)) * 0.8f;
                        score += -T * 0.25f + 0.3f * Vector3.Dot(f, -n) - Mathf.Abs(c - center[along]) * 0.01f - d.magnitude * 0.003f;
                        if (best == null || score > best.score)
                            best = new Plan { zone = zone, wall = w, n = n, doorOuter = doorOuter, top = top, bottom = bottom, c = c, T = T, floorTop = floorTop, score = score, exit = exit, along = along };
                    }
                }
            }
        }
        log.AppendLine($"Zone {zone}: {tried} spots tried; rejected " + string.Join(", ", reasons.Select(kv => kv.Key + " x" + kv.Value)));
        return best;
    }

    static float PlaneT(Vector3 a, Vector3 b, int axis, float coord) => Mathf.Abs(b[axis] - a[axis]) < 1e-4f ? -1f : (coord - a[axis]) / (b[axis] - a[axis]);
    static bool In(Rect r, float u, float v, float margin) => u > r.xMin + margin && u < r.xMax - margin && v > r.yMin + 0.1f && v < r.yMax - 0.1f;

    static string HubExit(Vector3 top, Vector3 bottom, out Vector3 point)
    {
        point = default;
        float t1 = PlaneT(top, bottom, 0, 6.0f), t0 = PlaneT(top, bottom, 0, 5.6f);
        if (t0 > 0f && t1 < 1f && t1 > t0)
        {
            var p0 = Vector3.Lerp(top, bottom, t0); point = Vector3.Lerp(top, bottom, t1);
            float tz = PlaneT(top, bottom, 2, 5.6f);
            if (In(EastWindowZY, p0.z, p0.y, 0.3f) && In(EastWindowZY, point.z, point.y, 0.3f) && (tz <= 0f || tz > t1)) return "east window";
        }
        t1 = PlaneT(top, bottom, 2, 6.0f); t0 = PlaneT(top, bottom, 2, 5.6f);
        if (t0 > 0f && t1 < 1f && t1 > t0)
        {
            var p0 = Vector3.Lerp(top, bottom, t0); point = Vector3.Lerp(top, bottom, t1);
            if (In(NorthWindowXY, p0.x, p0.y, 0.25f) && In(NorthWindowXY, point.x, point.y, 0.25f)) return "north window";
        }
        return null;
    }

    static bool Clear(Vector3 a, Vector3 b, float radius, float down)
    {
        a += Vector3.down * down; b += Vector3.down * down;
        var d = b - a;
        if (Physics.CheckSphere(a, radius, ~0, QueryTriggerInteraction.Ignore)) return false;
        return !Physics.SphereCast(a, radius, d.normalized, out _, d.magnitude, ~0, QueryTriggerInteraction.Ignore);
    }

    static GameObject CableObstacle(Plan p)
    {
        var go = new GameObject("tmp cable obstacle");
        var cap = go.AddComponent<CapsuleCollider>();
        var a = p.top; var b = p.bottom;
        // starts 5 m out from the station (where the cables have already fanned apart) and runs to the landing
        var dn = (b - a).normalized; var s0 = a + dn * 5f;
        go.transform.SetPositionAndRotation((s0 + b) * 0.5f + Vector3.down * 0.8f, Quaternion.FromToRotation(Vector3.up, b - s0));
        cap.direction = 1; cap.height = Mathf.Max(0.5f, (b - s0).magnitude); cap.radius = 0.9f;
        return go;
    }

    // ================================================================ building helpers
    static class M
    {
        public static Material steel, grip, yellow, grate, redGlow, redField, lava, signBoard, metal, tunnelRock, tunnelFloor, red;
        public static void Load()
        {
            const string dir = "Assets/Materials/Zipline";
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets/Materials", "Zipline");
            var lit = Shader.Find("Universal Render Pipeline/Lit"); var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            Material Make(string name, System.Func<Material> f) { var path = dir + "/" + name + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path); if (m == null) { m = f(); AssetDatabase.CreateAsset(m, path); } return m; }
            Material LitMat(Color c, float metal_, float smooth) { var m = new Material(lit); m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", metal_); m.SetFloat("_Smoothness", smooth); return m; }
            steel = Make("Zipline Steel", () => LitMat(new Color(0.62f, 0.65f, 0.7f), 0.9f, 0.72f));
            grip = Make("Zipline Grip", () => LitMat(new Color(0.08f, 0.08f, 0.09f), 0f, 0.25f));
            yellow = Make("Zipline Safety Yellow", () => LitMat(new Color(0.95f, 0.75f, 0.1f), 0.3f, 0.5f));
            grate = Make("Zipline Grate", () => LitMat(new Color(0.28f, 0.3f, 0.33f), 0.8f, 0.45f));
            redGlow = Make("Zipline Lock Glow", () => { var m = new Material(unlit); m.SetColor("_BaseColor", new Color(1f, 0.12f, 0.08f)); return m; });
            redField = Make("Zipline Lock Field", () => { var m = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/Ambient Particles (Alpha).mat")); m.SetTexture("_BaseMap", null); m.SetColor("_BaseColor", new Color(1f, 0.1f, 0.06f, 0.32f)); return m; });
            Material Mine(string n) => AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/" + n + ".mat");
            lava = Mine("Lava Surface"); signBoard = Mine("Sign Board"); metal = Mine("Barrier Metal"); tunnelRock = Mine("Cave Rock"); tunnelFloor = Mine("Cave Floor"); red = Mine("Dynamite Red");
        }
    }

    static GameObject Box(string name, Transform parent, Vector3 min, Vector3 max, Material mat, bool collider = true, bool isStatic = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name; go.transform.SetParent(parent, false);
        go.transform.position = (min + max) * 0.5f; go.transform.localScale = max - min;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.isStatic = isStatic;
        return go;
    }

    static GameObject OBox(string name, Transform parent, Vector3 center, Quaternion rot, Vector3 size, Material mat, bool collider = false, bool isStatic = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name; go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(center, rot); go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.isStatic = isStatic;
        return go;
    }

    static void Invisible(GameObject go) { Object.DestroyImmediate(go.GetComponent<MeshRenderer>()); Object.DestroyImmediate(go.GetComponent<MeshFilter>()); }

    static GameObject Rod(string name, Transform parent, Vector3 a, Vector3 b, float diameter, Material mat, bool isStatic = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name; go.transform.SetParent(parent, false);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, b - a));
        go.transform.localScale = new Vector3(diameter, (b - a).magnitude * 0.5f, diameter);
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.isStatic = isStatic;
        return go;
    }

    static TextMeshPro Text(string name, Transform parent, Vector3 pos, Quaternion rot, string text, float size, Color color, Vector2 rect)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, rot);
        var t = go.AddComponent<TextMeshPro>();
        t.text = text; t.fontSize = size; t.color = color; t.alignment = TextAlignmentOptions.Center;
        t.rectTransform.sizeDelta = rect; t.textWrappingMode = TextWrappingModes.Normal; t.fontStyle = FontStyles.Bold;
        return t;
    }

    /// Splits an axis-aligned wall box to cut an opening [a0,a1] along `along` x [y0,y1].
    static void CutOpening(Transform wall, int along, float a0, float a1, float y0, float y1)
    {
        var b = wall.GetComponent<Renderer>().bounds;
        var mat = wall.GetComponent<MeshRenderer>().sharedMaterial;
        var parent = wall.parent; string n = wall.name;
        Vector3 Mn(float a, float y) { var v = b.min; v[along] = a; v.y = y; return v; }
        Vector3 Mx(float a, float y) { var v = b.max; v[along] = a; v.y = y; return v; }
        if (a0 > b.min[along] + 0.01f) Box(n + " (Opening L)", parent, Mn(b.min[along], b.min.y), Mx(a0, b.max.y), mat);
        if (a1 < b.max[along] - 0.01f) Box(n + " (Opening R)", parent, Mn(a1, b.min.y), Mx(b.max[along], b.max.y), mat);
        if (y1 < b.max.y - 0.01f) Box(n + " (Opening Above)", parent, Mn(a0, y1), Mx(a1, b.max.y), mat);
        if (y0 > b.min.y + 0.01f) Box(n + " (Opening Below)", parent, Mn(a0, b.min.y), Mx(a1, y0), mat);
        Object.DestroyImmediate(wall.gameObject);
    }

    // ================================================================ building
    /// Wide doorway in the Hub's east wall onto the Zipline Station balcony, which juts out over the Great Shaft.
    static void BuildHubWindows(Transform station)
    {
        var hub = Map.Find("Hub Room");
        float zA = EastWindowZY.xMin, zB = EastWindowZY.xMax, top = EastWindowZY.yMax;
        var wallMat = hub.Find("Wall E").GetComponent<MeshRenderer>().sharedMaterial;
        var woodFloor = hub.Find("Floor").GetComponent<MeshRenderer>().sharedMaterial;
        var beamMat = hub.Find("Ceiling").GetComponent<MeshRenderer>().sharedMaterial;
        CutOpening(hub.Find("Wall E"), 2, zA, zB, HubFloor, top);
        var deco = hub.Find("Decor/Baseboard E"); if (deco != null) Object.DestroyImmediate(deco.gameObject);

        Box("Balcony Floor", station, new Vector3(6.0f, HubFloor - 0.4f, zA - 0.4f), new Vector3(BalconyX, HubFloor, zB + 0.4f), woodFloor);
        Box("Balcony Rock", station, new Vector3(5.6f, HubFloor - 4.5f, zA - 0.6f), new Vector3(BalconyX - 1.4f, HubFloor - 0.4f, zB + 0.6f), M.tunnelRock);
        Box("Balcony Beam", station, new Vector3(BalconyX - 0.3f, HubFloor - 0.7f, zA - 0.4f), new Vector3(BalconyX, HubFloor - 0.4f, zB + 0.4f), beamMat, false);
        // side rails (north + south) and a low curb on the open shaft edge
        foreach (var zr in new[] { zA - 0.3f, zB + 0.3f })
        {
            foreach (var h in new[] { 0.45f, 0.95f }) Box("Balcony Rail", station, new Vector3(6.0f, HubFloor + h, zr - 0.03f), new Vector3(BalconyX, HubFloor + h + 0.06f, zr + 0.03f), M.yellow, false);
            for (float xp = 6.2f; xp < BalconyX; xp += 1.1f) Box("Balcony Rail Post", station, new Vector3(xp, HubFloor, zr - 0.03f), new Vector3(xp + 0.06f, HubFloor + 1.01f, zr + 0.03f), M.yellow, false);
        }
        Box("Balcony Curb", station, new Vector3(BalconyX - 0.12f, HubFloor, zA - 0.4f), new Vector3(BalconyX, HubFloor + 0.12f, zB + 0.4f), M.yellow, false);
        // invisible walls + roof keep walkers on the balcony (riders pass through: they're carried kinematically)
        Invisible(Box("Balcony Blocker E", station, new Vector3(BalconyX, HubFloor, zA - 0.6f), new Vector3(BalconyX + 0.2f, HubFloor + 4.2f, zB + 0.6f), M.metal));
        Invisible(Box("Balcony Blocker S", station, new Vector3(6.0f, HubFloor, zA - 0.6f), new Vector3(BalconyX, HubFloor + 4.2f, zA - 0.4f), M.metal));
        Invisible(Box("Balcony Blocker N", station, new Vector3(6.0f, HubFloor, zB + 0.4f), new Vector3(BalconyX, HubFloor + 4.2f, zB + 0.6f), M.metal));
        Invisible(Box("Balcony Blocker Roof", station, new Vector3(6.0f, HubFloor + 4.2f, zA - 0.6f), new Vector3(BalconyX + 0.2f, HubFloor + 4.4f, zB + 0.6f), M.metal));
        // warm lantern so the station glows from deep down the shaft
        var lg = new GameObject("Station Lantern Light"); lg.transform.SetParent(station, false); lg.transform.position = new Vector3(7.4f, 2.1f, (zA + zB) * 0.5f);
        var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = new Color(1f, 0.78f, 0.5f); l.range = 7f; l.intensity = 2f; l.shadows = LightShadows.None;
    }

    static void BuildLanding(Plan p, Transform net)
    {
        TunnelH = p.zone == 4 ? 2.6f : 3.0f;
        var zl = new GameObject("Zipline - Zone " + p.zone).transform; zl.SetParent(net, false);
        var landing = new GameObject("Landing (Zone " + p.zone + ")").transform; landing.SetParent(zl, false);
        var rot = Quaternion.LookRotation(p.n);
        var right = rot * Vector3.right;
        float y0 = p.floorTop;

        var doorMid = p.doorOuter - p.n * 0.6f; doorMid.y = y0 + TunnelH * 0.5f;
        ClearDecor(doorMid, new Vector3(TunnelW * 0.5f, TunnelH * 0.5f, 1.5f), rot);
        var outMid = p.doorOuter + p.n * ((p.T + Ledge) * 0.5f); outMid.y = y0 + TunnelH * 0.5f;
        ClearDecor(outMid, new Vector3(Ledge * 0.5f + 0.3f, TunnelH * 0.5f + Slab, (p.T + Ledge) * 0.5f + 0.2f), rot);
        CutOpening(p.wall, p.along, p.c - TunnelW * 0.5f, p.c + TunnelW * 0.5f, y0, y0 + TunnelH);

        var tun = new GameObject("Connector Tunnel").transform; tun.SetParent(landing, false);
        var mid = p.doorOuter + p.n * (p.T * 0.5f); mid.y = y0;
        OBox("Floor", tun, mid + Vector3.down * (Slab * 0.5f), rot, new Vector3(TunnelW + 2 * Slab, Slab, p.T), M.tunnelFloor, true);
        OBox("Ceiling", tun, mid + Vector3.up * (TunnelH + Slab * 0.5f), rot, new Vector3(TunnelW + 2 * Slab, Slab, p.T), M.tunnelRock, true);
        foreach (var s in new[] { -1f, 1f })
            OBox("Wall", tun, mid + right * s * (TunnelW * 0.5f + Slab * 0.5f) + Vector3.up * (TunnelH * 0.5f), rot, new Vector3(Slab, TunnelH, p.T), M.tunnelRock, true);

        // ledge in the chasm: slab + grate, safety rails on 3 sides, invisible walls + roof (riders pass through)
        var lc = p.doorOuter + p.n * (p.T + Ledge * 0.5f); lc.y = y0;
        OBox("Ledge Slab", landing, lc + Vector3.down * 0.25f, rot, new Vector3(Ledge, 0.5f, Ledge), M.tunnelRock, true);
        OBox("Ledge Grate", landing, lc + Vector3.up * 0.02f, rot, new Vector3(Ledge - 0.2f, 0.04f, Ledge - 0.2f), M.grate, false);
        var sides = new[] { (lc + p.n * (Ledge * 0.5f), right), (lc + right * (Ledge * 0.5f), p.n), (lc - right * (Ledge * 0.5f), p.n) };
        foreach (var (pos, alongDir) in sides)
        {
            var rr = Quaternion.LookRotation(alongDir);
            foreach (var h in new[] { 0.45f, 0.95f }) OBox("Rail", landing, pos + Vector3.up * h, rr, new Vector3(0.05f, 0.05f, Ledge), M.yellow);
            foreach (var s in new[] { -1f, 0f, 1f }) OBox("Rail Post", landing, pos + alongDir * s * (Ledge * 0.48f) + Vector3.up * 0.48f, rr, new Vector3(0.06f, 0.96f, 0.06f), M.yellow);
            Invisible(OBox("Ledge Blocker", landing, pos + Vector3.up * 1.9f, rr, new Vector3(0.2f, 3.8f, Ledge + 0.2f), M.metal, true));
        }
        Invisible(OBox("Ledge Roof Blocker", landing, lc + Vector3.up * 3.9f, rot, new Vector3(Ledge + 0.2f, 0.2f, Ledge + 0.2f), M.metal, true));
        foreach (var s in new[] { -1f, 1f }) // seal the strip between the tunnel mouth and the ledge's side edges
            Invisible(OBox("Tunnel Mouth Blocker", landing, p.doorOuter + p.n * (p.T + 0.1f) + right * s * (TunnelW * 0.5f + (Ledge - TunnelW) * 0.25f) + Vector3.up * (y0 + 1.9f - p.doorOuter.y), rot, new Vector3((Ledge - TunnelW) * 0.5f, 3.8f, 0.2f), M.metal, true));

        var flat = new Vector3(p.bottom.x - p.top.x, 0, p.bottom.z - p.top.z).normalized; var dn = (p.bottom - p.top).normalized;
        var post = new Vector3(p.bottom.x, y0, p.bottom.z) + flat * 0.12f;
        Rod("Bottom Anchor Post", landing, post, post + Vector3.up * (p.bottom.y - y0 + 0.2f), 0.14f, M.yellow);
        OBox("Bottom Bracket", landing, p.bottom, Quaternion.LookRotation(flat), new Vector3(0.12f, 0.12f, 0.16f), M.steel);
        OBox("Cable Stopper", landing, p.bottom - dn * 0.62f, Quaternion.LookRotation(dn), new Vector3(0.08f, 0.08f, 0.1f), M.red != null ? M.red : M.yellow);

        var lightGo = new GameObject("Landing Beacon"); lightGo.transform.SetParent(landing, false);
        lightGo.transform.position = lc + Vector3.up * 2.9f;
        var l = lightGo.AddComponent<Light>(); l.type = LightType.Point; l.range = 6f; l.intensity = 1.6f; l.color = ZoneColors[p.zone]; l.shadows = LightShadows.None;
        var signPos = p.doorOuter + p.n * (p.T + 0.08f); signPos.y = y0 + TunnelH + 0.35f;
        Text("Landing Sign", landing, signPos, Quaternion.LookRotation(-p.n), "ZONE " + p.zone + " · " + ZoneNames[p.zone].ToUpper() + "\n<size=60%>Zipline Landing</size>", 1.0f, ZoneColors[p.zone], new Vector2(3f, 0.6f));
    }

    static void BuildZipline(Plan p, Transform net)
    {
        int z = p.zone;
        var zl = net.Find("Zipline - Zone " + z);
        var d = p.bottom - p.top; var dn = d.normalized; var flat = new Vector3(dn.x, 0, dn.z).normalized;

        var topA = new GameObject("Top Anchor").transform; topA.SetParent(zl, false); topA.position = p.top;
        var botA = new GameObject("Bottom Anchor").transform; botA.SetParent(zl, false); botA.position = p.bottom;
        Rod("Steel Cable", zl, p.top, p.bottom, 0.022f, M.steel);
        OBox("Top Bracket", zl, p.top + Vector3.up * 0.04f, Quaternion.LookRotation(flat), new Vector3(0.12f, 0.16f, 0.14f), M.steel);

        var pulley = new GameObject("Pulley").transform; pulley.SetParent(zl, false);
        pulley.SetPositionAndRotation(p.top + dn * 0.45f, Quaternion.LookRotation(dn));
        OBox("Pulley Housing", pulley, pulley.position + Vector3.down * 0.03f, pulley.rotation, new Vector3(0.07f, 0.12f, 0.2f), M.yellow, false, false);
        Rod("Pulley Wheel", pulley, pulley.position - pulley.right * 0.045f, pulley.position + pulley.right * 0.045f, 0.1f, M.steel, false);
        var handleGo = new GameObject("Zipline Handle"); handleGo.transform.SetParent(pulley, false);
        handleGo.transform.SetPositionAndRotation(pulley.position, Quaternion.LookRotation(flat));
        var ht = handleGo.transform; var right = Vector3.Cross(Vector3.up, flat).normalized; var gripC = ht.position + Vector3.down * HangLength;
        Rod("Hanger Strap", ht, ht.position + Vector3.down * 0.05f, gripC + Vector3.up * 0.02f, 0.025f, M.steel, false);
        Rod("T-Bar", ht, gripC - right * 0.28f, gripC + right * 0.28f, 0.035f, M.steel, false);
        Rod("Grip L", ht, gripC - right * 0.27f, gripC - right * 0.1f, 0.048f, M.grip, false);
        Rod("Grip R", ht, gripC + right * 0.1f, gripC + right * 0.27f, 0.048f, M.grip, false);
        var col = handleGo.AddComponent<BoxCollider>(); col.isTrigger = true; col.center = Vector3.down * HangLength; col.size = new Vector3(0.66f, 0.22f, 0.22f);
        var handle = handleGo.AddComponent<ZiplineHandle>();

        bool north = NorthRow(p.top);
        var face = north ? Quaternion.identity : Quaternion.Euler(0, 90, 0);   // readable from inside the Hub
        var toViewer = north ? Vector3.back : Vector3.left;
        var labelPos = p.top + Vector3.up * 0.36f + toViewer * 0.09f;
        OBox("Zone Label Board", zl, labelPos - toViewer * 0.035f, face, new Vector3(0.7f, 0.24f, 0.03f), M.signBoard);
        Text("Zone Label", zl, labelPos, face, "ZONE " + z + "\n<size=60%>" + ZoneNames[z].ToUpper() + "</size>", 0.9f, ZoneColors[z], new Vector2(0.68f, 0.24f));

        var lockRoot = new GameObject("Locked Barrier").transform; lockRoot.SetParent(zl, false);
        float gy = p.top.y + dn.y * 0.45f - HangLength;
        var rest = p.top + dn * 0.45f;
        var lmin = new Vector3(rest.x - 0.35f, gy - 0.5f, rest.z - 0.35f); var lmax = new Vector3(rest.x + 0.35f, AnchorY + 0.05f, rest.z + 0.35f);
        var field = Box("Red Energy Field", lockRoot, lmin, lmax, M.redField, true, false);
        field.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        foreach (var cz in new[] { lmin.z, lmax.z }) foreach (var cx in new[] { lmin.x, lmax.x })
            Box("Field Edge", lockRoot, new Vector3(cx - 0.015f, lmin.y, cz - 0.015f), new Vector3(cx + 0.015f, lmax.y, cz + 0.015f), M.redGlow, false, false);
        foreach (var cy in new[] { lmin.y, lmax.y })
            if (north) Box("Field Edge", lockRoot, new Vector3(lmin.x, cy - 0.015f, lmin.z - 0.015f), new Vector3(lmax.x, cy + 0.015f, lmin.z + 0.015f), M.redGlow, false, false);
            else Box("Field Edge", lockRoot, new Vector3(lmin.x - 0.015f, cy - 0.015f, lmin.z), new Vector3(lmin.x + 0.015f, cy + 0.015f, lmax.z), M.redGlow, false, false);
        var signPos = north ? new Vector3(rest.x, gy + 0.05f, lmin.z - 0.02f) : new Vector3(lmin.x - 0.02f, gy + 0.05f, rest.z);
        Text("Locked Sign", lockRoot, signPos, face,
            "<color=#FF5A4A>ZONE " + z + " LOCKED</color>\n<size=62%>Explore Zone on Foot First to Unlock Zipline</size>", 0.5f, Color.white, new Vector2(0.66f, 0.4f));

        var zip = zl.gameObject.AddComponent<CaveZipline>();
        var so = new SerializedObject(zip);
        so.FindProperty("zone").intValue = z;
        so.FindProperty("zoneName").stringValue = ZoneNames[z];
        so.FindProperty("topAnchor").objectReferenceValue = topA;
        so.FindProperty("bottomAnchor").objectReferenceValue = botA;
        so.FindProperty("pulley").objectReferenceValue = pulley;
        so.FindProperty("handle").objectReferenceValue = handle;
        so.FindProperty("lockedBarrier").objectReferenceValue = lockRoot.gameObject;
        so.ApplyModifiedPropertiesWithoutUndo();
        var hso = new SerializedObject(handle); hso.FindProperty("zipline").objectReferenceValue = zip; hso.ApplyModifiedPropertiesWithoutUndo();
    }

    static void BuildStationFrame(Transform station, List<Plan> plans)
    {
        if (plans.Count == 0) return;
        float zMin = AnchorSlots.Min(a => a.z) - 0.45f, zMax = AnchorSlots.Max(a => a.z) + 0.45f;
        Box("Gantry Beam", station, new Vector3(AnchorX - 0.07f, AnchorY + 0.06f, zMin), new Vector3(AnchorX + 0.07f, AnchorY + 0.2f, zMax), M.steel, false);
        foreach (var zh in new[] { zMin + 0.05f, zMax - 0.05f })
        {
            Rod("Gantry Post", station, new Vector3(AnchorX, HubFloor, zh), new Vector3(AnchorX, 2.45f, zh), 0.12f, M.yellow);
            Rod("Gantry Brace", station, new Vector3(AnchorX, HubFloor + 0.9f, zh), new Vector3(AnchorX - 0.9f, HubFloor, zh), 0.06f, M.yellow);
        }
        Box("Gantry Top Beam", station, new Vector3(AnchorX - 0.08f, 2.35f, zMin), new Vector3(AnchorX + 0.08f, 2.47f, zMax), M.yellow, false);
        float mid = (zMin + zMax) * 0.5f;
        Box("Station Sign Board", station, new Vector3(AnchorX - 0.06f, 1.98f, mid - 1.3f), new Vector3(AnchorX - 0.02f, 2.34f, mid + 1.3f), M.signBoard, false);
        Text("Station Sign Text", station, new Vector3(AnchorX - 0.07f, 2.16f, mid), Quaternion.Euler(0, 90, 0), "ZIPLINE STATION\n<size=55%>Grip a handle to drop into the Great Shaft</size>", 1.3f, new Color(1f, 0.85f, 0.4f), new Vector2(2.5f, 0.4f));
    }

    static void BuildDiscoveryTriggers(StringBuilder sb)
    {
        for (int z = 1; z <= 6; z++)
        {
            var (tn, d) = Entrances[z];
            var t = Map.Find(tn); var root = Map.Find(ZoneRoots[z]);
            var lowerT = t.Find("Drop Shaft/Shaft Lower Floor");
            var end = (lowerT != null ? lowerT : t.Find("Floor")).GetComponent<Renderer>().bounds;
            var tf = t.Find("Floor").GetComponent<Renderer>().bounds; var cb = t.Find("Ceiling").GetComponent<Renderer>().bounds;
            float openTop = cb.min.y - (tf.max.y - end.max.y);
            float zoneFloor = root.Find("Floor").GetComponent<Renderer>().bounds.max.y;
            int ax = Mathf.Abs(d.x) > 0.5f ? 0 : 2, wx = ax == 0 ? 2 : 0;
            float sgn = Mathf.Sign(d[ax]), e = sgn > 0 ? end.max[ax] : end.min[ax];
            float a0 = e + sgn * 0.45f, a1 = e + sgn * 2.2f;
            var min = new Vector3(); var max = new Vector3();
            min[ax] = Mathf.Min(a0, a1); max[ax] = Mathf.Max(a0, a1);
            min[wx] = tf.min[wx] + 0.4f; max[wx] = tf.max[wx] - 0.4f;
            min.y = zoneFloor; max.y = openTop;
            var trig = new GameObject("Zone " + z + " Discovery Trigger");
            trig.transform.SetParent(root, true); trig.transform.SetPositionAndRotation((min + max) * 0.5f, Quaternion.identity);
            var bc = trig.AddComponent<BoxCollider>(); bc.isTrigger = true; bc.size = max - min;
            var zt = trig.AddComponent<ZoneDiscoveryTrigger>();
            var tso = new SerializedObject(zt); tso.FindProperty("zone").intValue = z; tso.FindProperty("zoneName").stringValue = ZoneNames[z]; tso.FindProperty("bannerColor").colorValue = ZoneColors[z]; tso.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine($"Discovery trigger Zone {z}: {min.ToString("0.0")}..{max.ToString("0.0")}");
        }
    }

    static void BuildChasm(Transform net, List<Plan> plans)
    {
        var shaft = new GameObject("Great Shaft").transform; shaft.SetParent(net, false);
        var rs = Map.GetComponentsInChildren<Renderer>();
        var all = rs[0].bounds; foreach (var r in rs) all.Encapsulate(r.bounds);
        float x0 = all.min.x - 7f, x1 = all.max.x + 7f, z0 = all.min.z - 7f, z1 = all.max.z + 7f, yBot = -34f, yTop = 11f;
        var rock = M.tunnelRock; var rockAlt = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/Cave Rock Alt.mat") ?? rock;
        var shell = new GameObject("Shaft Shell").transform; shell.SetParent(shaft, false);
        Box("Shell Floor", shell, new Vector3(x0 - 2, yBot - 2, z0 - 2), new Vector3(x1 + 2, yBot, z1 + 2), rock);
        Box("Shell Roof", shell, new Vector3(x0 - 2, yTop - 2, z0 - 2), new Vector3(x1 + 2, yTop, z1 + 2), rock);
        Box("Shell Wall W", shell, new Vector3(x0 - 2, yBot, z0 - 2), new Vector3(x0, yTop, z1 + 2), rock);
        Box("Shell Wall E", shell, new Vector3(x1, yBot, z0 - 2), new Vector3(x1 + 2, yTop, z1 + 2), rock);
        Box("Shell Wall S", shell, new Vector3(x0, yBot, z0 - 2), new Vector3(x1, yTop, z0), rock);
        Box("Shell Wall N", shell, new Vector3(x0, yBot, z1), new Vector3(x1, yTop, z1 + 2), rock);
        var lavaGo = Box("Shaft Magma Pool", shaft, new Vector3(x0, yBot - 0.05f, z0), new Vector3(x1, yBot + 0.15f, z1), M.lava, false);
        lavaGo.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // Safety net just above the magma (well below the deepest room) - anyone who lets go is brought back to the Hub.
        var netGo = new GameObject("Shaft Safety Net"); netGo.transform.SetParent(shaft, false);
        netGo.transform.position = new Vector3((x0 + x1) * 0.5f, -28f, (z0 + z1) * 0.5f);
        var nbc = netGo.AddComponent<BoxCollider>(); nbc.isTrigger = true; nbc.size = new Vector3(x1 - x0, 6f, z1 - z0);
        var safety = netGo.AddComponent<ChasmSafetyNet>();
        var sso = new SerializedObject(safety); sso.FindProperty("respawnPoint").objectReferenceValue = Map.Find("Hub Room/Hub Respawn Point"); sso.FindProperty("killHeight").floatValue = yBot - 3f; sso.ApplyModifiedPropertiesWithoutUndo();

        var rnd = new System.Random(4242);
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        bool NearCable(Vector3 p, float clearance) => plans.Any(q => DistToSeg(p, q.top + Vector3.down * 0.9f, q.bottom + Vector3.down * 0.9f) < clearance);

        // Stalactites hanging from the roof (all above the station, so they never touch a cable).
        var deco = new GameObject("Stalactites").transform; deco.SetParent(shaft, false);
        for (int i = 0; i < 46; i++)
        {
            var top = new Vector3(R(x0, x1), yTop - 2f, R(z0, z1));
            float len = R(2f, 5.5f), w = R(0.5f, 1.4f);
            if (top.y - len < 3.6f) continue;
            OBox("Stalactite", deco, top + Vector3.down * len * 0.5f, Quaternion.Euler(R(-6, 6), R(0, 90), R(-6, 6)), new Vector3(w, len, w), i % 3 == 0 ? rockAlt : rock);
            OBox("Stalactite Tip", deco, top + Vector3.down * (len + 0.4f), Quaternion.Euler(45f, R(0, 90), 45f), new Vector3(w * 0.5f, w * 0.5f, w * 0.5f), rock);
        }
        // Stalagmites rising out of the magma (all far below the deepest landing).
        var mites = new GameObject("Stalagmites").transform; mites.SetParent(shaft, false);
        for (int i = 0; i < 34; i++)
        {
            var b = new Vector3(R(x0, x1), yBot, R(z0, z1));
            float len = R(3f, 9f), w = R(0.8f, 2.2f);
            OBox("Stalagmite", mites, b + Vector3.up * len * 0.5f, Quaternion.Euler(R(-5, 5), R(0, 90), R(-5, 5)), new Vector3(w, len, w), i % 3 == 0 ? rockAlt : rock);
        }

        // Glowing crystal clusters growing on the rock faces of the shaft, away from every cable and landing.
        string[] crystalMats = { "Glowing Crystal", "Deep Crystal", "Amethyst Crystal", "Void Glow", "Emerald", "Ruby" };
        var crystals = new GameObject("Shaft Crystals").transform; crystals.SetParent(shaft, false);
        int placed = 0;
        for (int tries = 0; tries < 900 && placed < 42; tries++)
        {
            var p = new Vector3(R(x0 + 1, x1 - 1), R(-22f, 0f), R(z0 + 1, z1 - 1));
            if (Physics.CheckSphere(p, 0.8f, ~0, QueryTriggerInteraction.Ignore)) continue;
            var dirs = new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back, Vector3.down };
            var dir = dirs[rnd.Next(dirs.Length)];
            if (!Physics.Raycast(p, dir, out var hit, 5f, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (hit.collider.transform.IsChildOf(net) && !hit.collider.transform.IsChildOf(shell)) continue; // not on ledges / tunnels we built
            if (NearCable(hit.point, 2.8f)) continue;
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/" + crystalMats[rnd.Next(crystalMats.Length)] + ".mat");
            var cl = new GameObject("Crystal Cluster").transform; cl.SetParent(crystals, false); cl.position = hit.point;
            int shards = rnd.Next(3, 6);
            for (int k = 0; k < shards; k++)
            {
                float len = R(0.35f, 1.1f), w = R(0.1f, 0.22f);
                var up = Quaternion.LookRotation(hit.normal) * Quaternion.Euler(90f + R(-35, 35), 0, R(-35, 35));
                OBox("Shard", cl, hit.point + up * Vector3.up * len * 0.45f + Random.insideUnitSphere * 0.08f, up * Quaternion.Euler(0, R(0, 90), 0), new Vector3(w, len, w), mat);
            }
            placed++;
        }
        // A few deep glows so the shaft reads as a huge, deep cave instead of a black void.
        var glows = new GameObject("Shaft Glow Lights").transform; glows.SetParent(shaft, false);
        void Glow(Vector3 pos, Color c, float range, float intensity)
        {
            var g = new GameObject("Glow"); g.transform.SetParent(glows, false); g.transform.position = pos;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None;
        }
        float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
        Glow(new Vector3(cx, yBot + 4f, cz), new Color(1f, 0.38f, 0.08f), 22f, 4f);
        Glow(new Vector3(cx - 8f, yBot + 4f, cz + 10f), new Color(1f, 0.3f, 0.05f), 18f, 3f);
        Glow(new Vector3(cx + 6f, yBot + 4f, cz - 10f), new Color(1f, 0.45f, 0.1f), 18f, 3f);
        Glow(new Vector3(13f, -6f, 20f), new Color(0.45f, 0.3f, 1f), 12f, 1.6f);
        Glow(new Vector3(13f, -14f, 12f), new Color(0.3f, 0.8f, 1f), 12f, 1.4f);
    }

    static float DistToSeg(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
        return (a + ab * t - p).magnitude;
    }
}
