using System.Collections.Generic;
using System.Linq;
using System.Text;
using GarMonkz.Mining;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Replaces the zipline lifts with one interconnected cave lift: a single dirt shaft routed (3D A*) through every
/// station in order Hub - Z1 - Z2 - Z3 - Z4 - Z5 - Z6, a cage car (ShaftElevator) with call buttons + queue,
/// landing doors at every station, jagged dirt walls with walkable colliders and invisible backing.
public static class BuildElevator
{
    // ------------------------------------------------------------------ volumes (as in BuildShafts)
    abstract class Vol { public abstract bool Inside(Vector3 p, float grow); }
    class BoxVol : Vol
    {
        public Vector3 c; public Quaternion r; public Vector3 h;
        public BoxVol(Vector3 c, Quaternion r, Vector3 h) { this.c = c; this.r = r; this.h = h; }
        public override bool Inside(Vector3 p, float g) { var l = Quaternion.Inverse(r) * (p - c); return Mathf.Abs(l.x) < h.x + g && Mathf.Abs(l.y) < h.y + g && Mathf.Abs(l.z) < h.z + g; }
    }
    class SegVol : Vol
    {
        public Vector3 a, d, right, up; public float len, W, H;
        public SegVol(Vector3 a0, Vector3 b0, float w, float hHoriz)
        {
            d = (b0 - a0).normalized; len = (b0 - a0).magnitude; a = a0;
            if (Mathf.Abs(d.y) > 0.95f) { right = Vector3.right; up = Vector3.Cross(d, right).normalized; W = w; H = w; }
            else { right = Vector3.Cross(Vector3.up, d).normalized; up = Vector3.Cross(d, right).normalized; W = w; H = hHoriz; }
        }
        public override bool Inside(Vector3 p, float g)
        {
            float t = Vector3.Dot(p - a, d); if (t < -W - g || t > len + W + g) return false;
            var q = p - (a + d * Mathf.Clamp(t, 0, len));
            return Mathf.Abs(Vector3.Dot(q, right)) < W + g && Mathf.Abs(Vector3.Dot(q, up)) < H + g;
        }
    }

    const float W = 1.15f, Hh = 1.55f;          // shaft interior half sizes (car 1.6 x 2.4 x 1.6)
    const float CarHalfY = 1.2f;
    static readonly List<Vol> shaftVols = new List<Vol>();
    static readonly List<Vol> roomVols = new List<Vol>();
    static System.Random rnd;
    static float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
    static Material[] dirtMats; static Material rootMat, pebbleMat, timber, iron, lanternMat, steel;
    static int chunks, backing;
    static Transform Map => GameObject.Find("Cave Map").transform;

    static GameObject Prim(PrimitiveType t, string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Material mat, bool collider, bool isStatic = true)
    {
        var go = GameObject.CreatePrimitive(t); go.name = name; go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, rot); go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.isStatic = isStatic; return go;
    }
    static void Invisible(GameObject g) { Object.DestroyImmediate(g.GetComponent<MeshRenderer>()); Object.DestroyImmediate(g.GetComponent<MeshFilter>()); }

    static bool IntrudesRoom(Vector3 c, Quaternion r, Vector3 half)
    {
        for (int i = 0; i < 9; i++)
        {
            var o = i == 0 ? Vector3.zero : new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
            var p = c + r * Vector3.Scale(o, half * 0.8f);
            foreach (var v in roomVols) if (v.Inside(p, 0f)) return true;
        }
        return false;
    }
    static bool InOther(Vector3 p, Vol self, float g) { foreach (var v in shaftVols) if (v != self && v.Inside(p, g)) return true; return false; }
    static Quaternion Jit(Quaternion f, float deg) => f * Quaternion.Euler(R(-deg, deg), R(-deg, deg), R(-deg, deg));

    static void Chunk(Transform parent, Vector3 c, Quaternion r, Vector3 size, Vol self)
    {
        if (InOther(c, self, 0.15f) || IntrudesRoom(c, r, size * 0.5f)) return;
        Prim(PrimitiveType.Cube, "Dirt Chunk", parent, c, r, size, dirtMats[rnd.Next(dirtMats.Length)], true); chunks++;
    }
    static void Backing(Transform parent, Vector3 c, Quaternion r, Vector3 size, Vol self)
    {
        if (InOther(c, self, 0.6f) || IntrudesRoom(c, r, size * 0.5f)) return;
        Invisible(Prim(PrimitiveType.Cube, "Shaft Backing (invisible)", parent, c, r, size, dirtMats[0], true)); backing++;
    }

    static void BoxFace(Transform parent, BoxVol v, int axis, float sign)
    {
        int ua = (axis + 1) % 3, va = (axis + 2) % 3;
        for (float u = -v.h[ua] - 0.45f; u <= v.h[ua] + 0.46f; u += 1.1f)
            for (float w = -v.h[va] - 0.45f; w <= v.h[va] + 0.46f; w += 1.1f)
            {
                float th = R(0.7f, 1.0f); var l = new Vector3(); l[axis] = sign * (v.h[axis] + th * 0.5f + 0.05f); l[ua] = u + R(-0.15f, 0.15f); l[va] = w + R(-0.15f, 0.15f);
                var size = new Vector3(); size[axis] = th; size[ua] = R(1.3f, 1.65f); size[va] = R(1.3f, 1.65f);
                Chunk(parent, v.c + v.r * l, Jit(v.r, 9f), size, v);
            }
    }

    static void Lantern(Transform parent, Vector3 pos, Quaternion rot)
    {
        Prim(PrimitiveType.Cube, "Shaft Lantern", parent, pos, rot, new Vector3(0.12f, 0.16f, 0.12f), lanternMat, false);
        var lg = new GameObject("Shaft Light"); lg.transform.SetParent(parent, false); lg.transform.position = pos;
        var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = new Color(1f, 0.68f, 0.38f); l.range = 5.5f; l.intensity = 0.9f; l.shadows = LightShadows.None;
    }

    static void Tube(Transform parent, SegVol t)
    {
        var frame = Quaternion.LookRotation(t.d, t.up);
        int ring = 0;
        for (float s = -t.W; s <= t.len + t.W + 0.01f; s += 1.0f, ring++)
        {
            var c = t.a + t.d * s;
            for (float x = -t.W - 0.45f; x <= t.W + 0.46f; x += 1.0f)
                foreach (var sg in new[] { -1f, 1f })
                {
                    float th = R(0.7f, 1.0f);
                    Chunk(parent, c + t.right * (x + R(-0.12f, 0.12f)) + t.up * sg * (t.H + th * 0.5f + 0.05f) + t.d * R(-0.15f, 0.15f), Jit(frame, 10f), new Vector3(R(1.2f, 1.55f), th, R(1.3f, 1.65f)), t);
                }
            for (float y = -t.H + 0.2f; y <= t.H - 0.19f; y += 1.0f)
                foreach (var sg in new[] { -1f, 1f })
                {
                    float th = R(0.7f, 1.0f);
                    Chunk(parent, c + t.right * sg * (t.W + th * 0.5f + 0.05f) + t.up * (y + R(-0.12f, 0.12f)) + t.d * R(-0.15f, 0.15f), Jit(frame, 10f), new Vector3(th, R(1.2f, 1.55f), R(1.3f, 1.65f)), t);
                }
            if (ring % 2 == 0)
                foreach (var sg in new[] { -1f, 1f })
                {
                    Backing(parent, c + t.right * sg * (t.W + 1.2f), frame, new Vector3(0.3f, 2f * t.H + 2.8f, 2.3f), t);
                    Backing(parent, c + t.up * sg * (t.H + 1.2f), frame, new Vector3(2f * t.W + 2.8f, 0.3f, 2.3f), t);
                }
            if (!InOther(c, t, 0f) && s > 0.5f && s < t.len - 0.5f)
            {
                if (Mathf.Abs(t.d.y) < 0.95f)
                    Prim(PrimitiveType.Sphere, "Pebble", parent, c + t.right * R(-0.8f, 0.8f) - t.up * (t.H - 0.05f), Random.rotation, new Vector3(R(0.08f, 0.2f), R(0.06f, 0.14f), R(0.08f, 0.2f)), pebbleMat, false);
                if (ring % 2 == 1)
                {
                    float side = rnd.NextDouble() < 0.5 ? -1f : 1f;
                    var b = c + t.up * (t.H - 0.05f) + t.right * side * R(0.5f, 1.0f);
                    var tip = b - t.up * R(0.2f, 0.4f) - t.right * side * R(0.05f, 0.15f);
                    Prim(PrimitiveType.Cylinder, "Root", parent, (b + tip) * 0.5f, Quaternion.FromToRotation(Vector3.up, tip - b), new Vector3(R(0.025f, 0.05f), (tip - b).magnitude * 0.5f, R(0.025f, 0.05f)), rootMat, false);
                }
                if (ring % 8 == 4) Lantern(parent, c + t.right * (t.W - 0.2f) + t.up * (t.H - 0.3f), frame);
            }
        }
        // guide rails along the run
        foreach (var sg in new[] { -1f, 1f })
        {
            var a = t.a + t.right * sg * (t.W - 0.12f) - t.up * (Mathf.Abs(t.d.y) > 0.95f ? 0f : 0.3f);
            var g = Prim(PrimitiveType.Cylinder, "Guide Rail", parent, a + t.d * (t.len * 0.5f), Quaternion.FromToRotation(Vector3.up, t.d), new Vector3(0.05f, t.len * 0.5f + 0.3f, 0.05f), steel, false);
        }
    }

    // ------------------------------------------------------------------ A* (6-neighbour, 1 m grid)
    static Bounds region;
    static readonly Dictionary<Vector3Int, bool> freeCache = new Dictionary<Vector3Int, bool>();
    static readonly List<Vector3> blockedPts = new List<Vector3>();
    static Transform ignoreRoot;

    static bool Free(Vector3Int c)
    {
        if (freeCache.TryGetValue(c, out var f)) return f;
        var p = (Vector3)c;
        bool ok = region.Contains(p);
        if (ok)
            foreach (var h in Physics.OverlapBox(p, new Vector3(W, Hh, W), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                if (ignoreRoot == null || !h.transform.IsChildOf(ignoreRoot)) { ok = false; break; }
        freeCache[c] = ok; return ok;
    }

    static Vector3 allowGoal;
    static bool NearBlocked(Vector3 p, Vector3 allowNear)
    {
        if (Vector3.Distance(p, allowNear) < 3.2f || Vector3.Distance(p, allowGoal) < 3.2f) return false;
        foreach (var b in blockedPts) if ((b - p).sqrMagnitude < 2.6f * 2.6f) return true;
        return false;
    }

    static readonly Vector3Int[] Dirs = { Vector3Int.right, Vector3Int.left, Vector3Int.up, Vector3Int.down, new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1) };

    static List<Vector3Int> AStar(Vector3Int start, Vector3Int goal, Vector3 startPt)
    {
        var open = new SortedSet<(float f, int id, Vector3Int c, int dir)>(Comparer<(float, int, Vector3Int, int)>.Create((x, y) => x.Item1 != y.Item1 ? x.Item1.CompareTo(y.Item1) : x.Item2.CompareTo(y.Item2)));
        var g = new Dictionary<(Vector3Int, int), float>(); var from = new Dictionary<(Vector3Int, int), (Vector3Int, int)>();
        int id = 0;
        float Hf(Vector3Int c) => Mathf.Abs(c.x - goal.x) + Mathf.Abs(c.y - goal.y) + Mathf.Abs(c.z - goal.z);
        open.Add((Hf(start), id++, start, -1)); g[(start, -1)] = 0;
        int expanded = 0;
        while (open.Count > 0 && expanded < 400000)
        {
            var cur = open.Min; open.Remove(cur); expanded++;
            if (cur.c == goal)
            {
                var path = new List<Vector3Int>(); var k = (cur.c, cur.dir);
                while (true) { path.Add(k.Item1); if (!from.TryGetValue(k, out var prev)) break; k = prev; }
                path.Reverse(); return path;
            }
            float gc = g[(cur.c, cur.dir)];
            for (int di = 0; di < 6; di++)
            {
                var n = cur.c + Dirs[di];
                if (n != goal && (!Free(n) || NearBlocked(n, startPt))) continue;
                float cost = gc + 1f + (cur.dir >= 0 && cur.dir != di ? 2.5f : 0f);
                var key = (n, di);
                if (g.TryGetValue(key, out var old) && old <= cost) continue;
                g[key] = cost; from[key] = (cur.c, cur.dir);
                open.Add((cost + Hf(n), id++, n, di));
            }
        }
        return null;
    }

    static List<Vector3> Simplify(List<Vector3> pts)
    {
        var o = new List<Vector3> { pts[0] };
        for (int i = 1; i < pts.Count - 1; i++)
        {
            var d0 = (pts[i] - o[o.Count - 1]).normalized; var d1 = (pts[i + 1] - pts[i]).normalized;
            if (Vector3.Dot(d0, d1) < 0.999f) o.Add(pts[i]);
        }
        o.Add(pts[pts.Count - 1]);
        return o;
    }

    // ------------------------------------------------------------------ build
    public static string Save()
    {
        AssetDatabase.SaveAssets(); var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(sc); return "Saved: " + EditorSceneManager.SaveScene(sc);
    }

    /// Zone 5's zipline station sat on the far side of the room (needed for the old cable routes) - partly inside the
    /// Great Shaft's rock shell. Move it to the room's shaft-facing wall: seal the old doorway, cut a new one, rebuild
    /// the short connector tunnel there and move the landing door.
    static void RelocateZone5(StringBuilder sb)
    {
        var z5 = Map.Find("Zone 5 - Void Crystal Abyss");
        var oldL = z5.Find("Wall W (Opening L)"); if (oldL == null) return;
        var L = oldL.GetComponent<Renderer>().bounds; var Rr = z5.Find("Wall W (Opening R)").GetComponent<Renderer>().bounds; var A = z5.Find("Wall W (Opening Above)").GetComponent<Renderer>().bounds;
        var wallMat = oldL.GetComponent<MeshRenderer>().sharedMaterial;
        float floorY = z5.Find("Floor").GetComponent<Renderer>().bounds.max.y;
        var seal = Prim(PrimitiveType.Cube, "Wall W (sealed)", z5, new Vector3((L.min.x + L.max.x) * 0.5f, (floorY + A.min.y) * 0.5f, (L.max.z + Rr.min.z) * 0.5f), Quaternion.identity, new Vector3(L.size.x, A.min.y - floorY, Rr.min.z - L.max.z), wallMat, true);

        // new doorway in the shaft-facing wall
        var wall = z5.Find("Wall E"); var wb = wall.GetComponent<Renderer>().bounds;
        float c = (wb.min.z + wb.max.z) * 0.5f, h = 3.0f;
        foreach (var r in z5.GetComponentsInChildren<Renderer>().ToArray())
            if (r != null && r.transform.parent != null && (r.transform.parent.name.Contains("Rocks") || r.transform.parent.name.Contains("Crystals")) &&
                r.bounds.Intersects(new Bounds(new Vector3(wb.max.x + 1.2f, floorY + 1.5f, c), new Vector3(2.6f, 3.2f, 3.0f)))) Object.DestroyImmediate(r.gameObject);
        void Box(string n, Transform parent, Vector3 mn, Vector3 mx) => Prim(PrimitiveType.Cube, n, parent, (mn + mx) * 0.5f, Quaternion.identity, mx - mn, wallMat, true);
        Box("Wall E L", z5, new Vector3(wb.min.x, wb.min.y, wb.min.z), new Vector3(wb.max.x, wb.max.y, c - 1.1f));
        Box("Wall E R", z5, new Vector3(wb.min.x, wb.min.y, c + 1.1f), new Vector3(wb.max.x, wb.max.y, wb.max.z));
        Box("Wall E Above", z5, new Vector3(wb.min.x, floorY + h, c - 1.1f), new Vector3(wb.max.x, wb.max.y, c + 1.1f));
        Object.DestroyImmediate(wall.gameObject);

        var n = Vector3.left; var rot = Quaternion.LookRotation(n); const float T = 0.5f;
        var doorOuter = new Vector3(wb.min.x, floorY, c);
        var landing = GameObject.Find("Zipline Network/Zipline - Zone 5").transform.Cast<Transform>().First(t => t.name.StartsWith("Landing"));
        var tun = landing.Find("Connector Tunnel");
        var flo = tun.Find("Floor"); var cei = tun.Find("Ceiling");
        var mid = doorOuter + n * (T * 0.5f);
        flo.SetPositionAndRotation(mid + Vector3.down * 0.2f, rot); flo.localScale = new Vector3(3.0f, 0.4f, T);
        cei.SetPositionAndRotation(mid + Vector3.up * (h + 0.2f), rot); cei.localScale = new Vector3(3.0f, 0.4f, T);
        var walls = tun.Cast<Transform>().Where(t => t.name == "Wall").ToArray();
        for (int i = 0; i < walls.Length; i++) { walls[i].SetPositionAndRotation(mid + Vector3.forward * (i == 0 ? 1.3f : -1.3f) + Vector3.up * (h * 0.5f), rot); walls[i].localScale = new Vector3(0.4f, h, T); }
        var lc = doorOuter + n * (T + 1.6f);
        landing.Find("Ledge Slab").SetPositionAndRotation(lc + Vector3.down * 0.25f, rot);
        var lamp = landing.Find("Station Lamp"); if (lamp != null) lamp.position = lc + Vector3.up * 2.9f;
        var sign = landing.Find("Landing Sign"); if (sign != null) Object.DestroyImmediate(sign.gameObject);
        var door = GameObject.Find("Zipline Network/Lift Shafts/Lift Shaft - Zone 5/Shaft Entrance Door").transform;
        door.SetPositionAndRotation(doorOuter + n * 0.25f, rot);
        sb.AppendLine("Zone 5 station moved to its shaft-facing wall at z " + c.ToString("0.0"));
    }

    public static string Build()
    {
        var sb = new StringBuilder();
        var net = GameObject.Find("Zipline Network").transform;
        if (net.Find("Lift System") != null) return "Already built.";
        rnd = new System.Random(4711); chunks = backing = 0; shaftVols.Clear(); roomVols.Clear(); freeCache.Clear(); blockedPts.Clear();
        Material M(string n) => AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Shaft/" + n + ".mat");
        dirtMats = new[] { M("Dirt Soil"), M("Dirt Loam Dark"), M("Clay Rock"), M("Dirt Soil Red") };
        rootMat = M("Root Wood"); pebbleMat = M("Pebble Stone"); timber = M("Mine Timber"); iron = M("Door Iron");
        lanternMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/Hub Lantern.mat");
        steel = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Zipline/Zipline Steel.mat");

        RelocateZone5(sb);
        Physics.SyncTransforms();
        var lift = new GameObject("Lift System").transform; lift.SetParent(net, false);
        var landings = new GameObject("Landings").transform; landings.SetParent(lift, false);

        // ---------- harvest the stations from the zipline setup ----------
        var shafts = net.Find("Lift Shafts");
        var st = new List<(int zone, Vector3 stop, Vector3 n, float floorY, Transform door, float dh)>();
        foreach (var zip in net.GetComponentsInChildren<CaveZipline>().OrderBy(z => z.Zone))
        {
            var landing = zip.transform.Cast<Transform>().First(t => t.name.StartsWith("Landing"));
            var slab = landing.Find("Ledge Slab"); var rot = slab.rotation; var n = rot * Vector3.forward;
            float floorY = slab.position.y + 0.25f; var lc = slab.position + Vector3.up * 0.25f;
            float T = landing.Find("Connector Tunnel/Floor").localScale.z;
            var doorOuter = lc - n * (T + 1.6f);
            var stop = doorOuter + n * (T + 1.2f); stop.y = floorY + CarHalfY;
            var door = shafts.Find("Lift Shaft - Zone " + zip.Zone + "/Shaft Entrance Door");
            float dh = landing.Find("Connector Tunnel/Ceiling").position.y - 0.2f - floorY;
            door.SetParent(landings, true); door.name = "Landing Door - Zone " + zip.Zone;
            var station = new GameObject("Station - Zone " + zip.Zone).transform; station.SetParent(lift, false);
            landing.Find("Connector Tunnel").SetParent(station, true);
            foreach (var keep in new[] { "Station Lamp", "Landing Sign" }) { var k = landing.Find(keep); if (k != null) k.SetParent(station, true); }
            roomVols.Add(new BoxVol(doorOuter + n * (T * 0.5f + 0.3f) + Vector3.up * (dh * 0.5f), rot, new Vector3(1.1f, dh * 0.5f, T * 0.5f + 0.35f)));
            st.Add((zip.Zone, stop, n, floorY, door, dh));
        }
        var gate = shafts.Find("Arrival Gate"); gate.SetParent(landings, true); gate.name = "Landing Gate - Hub";
        var hubStop = new Vector3(11.45f, -0.88f + CarHalfY, 1.45f);

        // strip the old door logic (the lift drives the leaves now)
        foreach (var d in landings.GetComponentsInChildren<ShaftAutoDoor>()) Object.DestroyImmediate(d);
        foreach (var t in landings.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Exit Zone") || t.name.StartsWith("Shaft Threshold") || t.name.StartsWith("Shaft Side")).ToArray()) Object.DestroyImmediate(t.gameObject);

        // remove the zipline network (cables, pulleys, gantry, old dirt)
        Object.DestroyImmediate(shafts.gameObject);
        foreach (var zip in net.GetComponentsInChildren<CaveZipline>().ToArray()) Object.DestroyImmediate(zip.gameObject);
        var station0 = net.Find("Zipline Station");
        foreach (Transform c in station0.Cast<Transform>().ToArray()) if (c.name.StartsWith("Gantry")) Object.DestroyImmediate(c.gameObject);
        station0.Find("Station Sign Text").GetComponent<TMP_Text>().text = "CAVE LIFT · ARRIVALS\n<size=55%>Call the lift from any zone to ride back up</size>";
        station0.Find("Station Sign Text").position = new Vector3(9.95f, 2.3f, 1.45f); station0.Find("Station Sign Board").position = new Vector3(9.96f, 2.3f, 1.45f);
        Physics.SyncTransforms();

        // ---------- rooms the shaft must not cut into ----------
        var pp = Object.FindFirstObjectByType<PlayerProgress>(); var zb = new SerializedObject(pp).FindProperty("zoneBounds");
        for (int i = 0; i < zb.arraySize; i++) { var b = zb.GetArrayElementAtIndex(i).boundsValue; roomVols.Add(new BoxVol(b.center, Quaternion.identity, b.extents)); }
        roomVols.Add(new BoxVol(new Vector3(1.6f, 0.87f, 1.6f), Quaternion.identity, new Vector3(4.0f, 1.75f, 4.0f)));
        foreach (Transform t in Map)
            if (t.name.StartsWith("Tunnel"))
            {
                var rs = t.GetComponentsInChildren<Renderer>().Where(r => !(r is ParticleSystemRenderer)).ToArray();
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                roomVols.Add(new BoxVol(b.center, Quaternion.identity, b.extents - Vector3.one * 0.4f));
            }
        var hall = new BoxVol(new Vector3(8.125f, 1.06f, 1.45f), Quaternion.identity, new Vector3(2.125f, 1.94f, 3.85f));
        roomVols.Add(hall);   // the hall keeps its own walls; the shaft must not poke into it

        // ---------- route: Hub -> Z1 -> ... -> Z6, each stop entered from behind (spur) ----------
        var shell = GameObject.Find("Zipline Network/Great Shaft/Shaft Shell");
        var sb2 = shell.GetComponentsInChildren<Renderer>().Select(r => r.bounds).ToArray();
        var outer = sb2[0]; foreach (var b in sb2) outer.Encapsulate(b);
        region = new Bounds(outer.center, outer.size - new Vector3(8f, 8f, 8f));
        ignoreRoot = landings;
        // each stop is entered through a short spur from whichever side (not the door side) is clear
        Vector3 Access(Vector3 stop, Vector3 doorDir)
        {
            var away = -doorDir; var side = Vector3.Cross(Vector3.up, away).normalized;
            foreach (var d in new[] { away, side, -side, Vector3.up, Vector3.down })
            {
                bool ok = true;
                for (float t = 1.1f; t <= 3.3f && ok; t += 1.1f)
                    foreach (var h in Physics.OverlapBox(stop + d * t, new Vector3(W, Hh, W), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                        if (!h.transform.IsChildOf(landings)) { ok = false; break; }
                if (ok) return stop + d * 2.2f;
            }
            return stop + away * 2.2f;
        }
        var stops = new List<(Vector3 stop, Vector3 access)> { (hubStop, Access(hubStop, Vector3.left)) };
        foreach (var s in st) stops.Add((s.stop, Access(s.stop, -s.n)));
        foreach (var s in stops) { blockedPts.Add(s.stop); blockedPts.Add(s.access); }
        var route = new List<Vector3> { hubStop };
        var floorDist = new float[stops.Count];
        float total = 0f;
        void Append(Vector3 p) { total += Vector3.Distance(route[route.Count - 1], p); route.Add(p); }
        for (int i = 0; i < stops.Count - 1; i++)
        {
            var a = stops[i].access; var b = stops[i + 1].access;
            var ga = Vector3Int.RoundToInt(a); var gb = Vector3Int.RoundToInt(b);
            allowGoal = b;
            var cells = AStar(ga, gb, a);
            if (cells == null) return sb.AppendLine($"!! no route from stop {i} to {i + 1}").ToString();
            var pts = new List<Vector3> { a }; pts.AddRange(cells.Select(c => (Vector3)c)); pts.Add(b);
            pts = Simplify(pts);
            if (i == 0) Append(a);
            foreach (var p in pts.Skip(1)) { Append(p); blockedPts.Add(p); }
            for (int k = 0; k + 1 < pts.Count; k++) for (float t = 0; t < 1f; t += 0.25f) blockedPts.Add(Vector3.Lerp(pts[k], pts[k + 1], t));
            // spur into the next stop and back out
            Append(stops[i + 1].stop); floorDist[i + 1] = total;
            if (i + 1 < stops.Count - 1) Append(b);
            sb.AppendLine($"leg {i}->{i + 1}: {pts.Count - 1} straight runs");
        }
        sb.AppendLine($"route: {route.Count} points, {total:0.0} m");

        // ---------- dirt along the route ----------
        var segs = new List<SegVol>();
        for (int i = 0; i + 1 < route.Count; i++)
        {
            if ((route[i + 1] - route[i]).sqrMagnitude < 0.01f) continue;
            var sv = new SegVol(route[i], route[i + 1], W, Hh); segs.Add(sv); shaftVols.Add(sv);
        }
        var shaftRoot = new GameObject("Lift Shaft (dirt)").transform; shaftRoot.SetParent(lift, false);
        foreach (var sv in segs) Tube(shaftRoot, sv);
        // re-dig the arrival hall walls (they belonged to the old shafts)
        roomVols.Remove(hall); shaftVols.Add(hall);
        var hallT = new GameObject("Arrival Hall Dirt").transform; hallT.SetParent(lift, false);
        BoxFace(hallT, hall, 2, 1f); BoxFace(hallT, hall, 2, -1f); BoxFace(hallT, hall, 1, 1f); BoxFace(hallT, hall, 0, 1f);
        foreach (var x in new[] { 6.9f, 8.6f })
        {
            Prim(PrimitiveType.Cube, "Ceiling Timber", hallT, new Vector3(x, 2.85f, 1.45f), Quaternion.identity, new Vector3(0.22f, 0.22f, 7.8f), timber, false);
            foreach (var z in new[] { -2.3f, 5.2f }) Prim(PrimitiveType.Cube, "Timber Post", hallT, new Vector3(x, 0.98f, z), Quaternion.identity, new Vector3(0.22f, 3.8f, 0.22f), timber, true);
        }

        // ---------- stop cages: invisible walls around each stop except the door side ----------
        var cages = new GameObject("Stop Safety Walls (invisible)").transform; cages.SetParent(lift, false);
        var allStops = new List<(Vector3 stop, Vector3 doorDir)> { (hubStop, Vector3.left) };
        foreach (var s in st) allStops.Add((s.stop, -s.n));
        foreach (var (stop, doorDir) in allStops)
        {
            var rot = Quaternion.LookRotation(-doorDir);   // local +z = away from the door
            var half = new Vector3(0.95f, 1.3f, 0.95f);
            void Wall(Vector3 lc, Vector3 size) => Invisible(Prim(PrimitiveType.Cube, "Stop Wall", cages, stop + rot * lc, rot, size, dirtMats[0], true));
            Wall(new Vector3(0, 0, half.z + 0.1f), new Vector3(2.3f, 2.8f, 0.2f));
            Wall(new Vector3(half.x + 0.1f, 0, 0), new Vector3(0.2f, 2.8f, 2.1f));
            Wall(new Vector3(-half.x - 0.1f, 0, 0), new Vector3(0.2f, 2.8f, 2.1f));
            Wall(new Vector3(0, -CarHalfY - 0.25f, 0), new Vector3(2.3f, 0.2f, 2.3f));
            Wall(new Vector3(0, CarHalfY + 0.25f, 0), new Vector3(2.3f, 0.2f, 2.3f));
        }

        // ---------- the car ----------
        var car = new GameObject("Lift Car").transform; car.SetParent(lift, false); car.position = hubStop;
        var rb = car.gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.Interpolate;
        Prim(PrimitiveType.Cube, "Car Floor", car, car.TransformPoint(new Vector3(0, -CarHalfY + 0.06f, 0)), Quaternion.identity, new Vector3(1.6f, 0.12f, 1.6f), timber, true, false);
        Prim(PrimitiveType.Cube, "Car Roof", car, car.TransformPoint(new Vector3(0, CarHalfY - 0.05f, 0)), Quaternion.identity, new Vector3(1.6f, 0.1f, 1.6f), iron, true, false);
        foreach (var cx in new[] { -0.76f, 0.76f }) foreach (var cz in new[] { -0.76f, 0.76f })
            Prim(PrimitiveType.Cube, "Car Post", car, car.TransformPoint(new Vector3(cx, 0, cz)), Quaternion.identity, new Vector3(0.08f, 2.4f, 0.08f), iron, true, false);
        var gates = new Transform[4];
        var gateDirs = new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
        for (int gI = 0; gI < 4; gI++)
        {
            var gd = gateDirs[gI]; var grot = Quaternion.LookRotation(gd);
            var gt = new GameObject("Car Gate " + gd).transform; gt.SetParent(car, false); gt.localPosition = gd * 0.78f; gt.localRotation = grot;
            var col = gt.gameObject.AddComponent<BoxCollider>(); col.size = new Vector3(1.5f, 2.2f, 0.05f);
            for (float x = -0.65f; x <= 0.66f; x += 0.26f) Prim(PrimitiveType.Cube, "Gate Bar", gt, gt.TransformPoint(new Vector3(x, 0, 0)), grot, new Vector3(0.035f, 2.2f, 0.035f), iron, false, false);
            foreach (var y in new[] { -0.9f, 0f, 0.9f }) Prim(PrimitiveType.Cube, "Gate Rail", gt, gt.TransformPoint(new Vector3(0, y, 0)), grot, new Vector3(1.5f, 0.06f, 0.05f), timber, false, false);
            gates[gI] = gt;
        }
        var interior = new GameObject("Car Interior Zone (trigger)"); interior.transform.SetParent(car, false); interior.layer = 2;
        var ic = interior.AddComponent<BoxCollider>(); ic.isTrigger = true; ic.size = new Vector3(1.45f, 2.3f, 1.45f);
        var lampGo = new GameObject("Car Lamp"); lampGo.transform.SetParent(car, false); lampGo.transform.localPosition = new Vector3(0, CarHalfY - 0.25f, 0);
        var lamp = lampGo.AddComponent<Light>(); lamp.type = LightType.Point; lamp.color = new Color(1f, 0.75f, 0.45f); lamp.range = 4f; lamp.intensity = 1.1f; lamp.shadows = LightShadows.None;
        Prim(PrimitiveType.Cube, "Car Lamp Housing", car, lampGo.transform.position, Quaternion.identity, new Vector3(0.18f, 0.1f, 0.18f), lanternMat, false, false);
        var audio = car.gameObject.AddComponent<AudioSource>(); audio.spatialBlend = 1f; audio.minDistance = 1f; audio.maxDistance = 20f;

        // ---------- floors: landing leaves, doorway zones, call buttons, displays ----------
        int GateFor(Vector3 doorDir) { int best = 0; float bd = -2f; for (int i = 0; i < 4; i++) { float d = Vector3.Dot(gateDirs[i], doorDir); if (d > bd) { bd = d; best = i; } } return best; }
        var floorsData = new List<(string name, float dist, Transform leaf, Vector3 off, BoxCollider doorway, PhysicalButton btn, TMP_Text disp, int gate, Transform glide)>();
        {
            var leaf = gate.Find("Gate Leaf"); var dw = gate.Find("Doorway Zone (trigger)").GetComponent<BoxCollider>();
            var gl = gate.Find("Glide Target (hall)");
            var disp = MakeDisplay(gate, new Vector3(10.0f, 1.9f, -1.6f), Quaternion.Euler(0, 90, 0));
            floorsData.Add(("Hub", 0f, leaf, new Vector3(0, 3.9f, 0), dw, null, disp, GateFor(Vector3.left), gl));
        }
        for (int i = 0; i < st.Count; i++)
        {
            var s = st[i]; var door = s.door;
            var leaf = door.Find("Door Leaf"); var dw = door.Find("Doorway Zone (trigger)").GetComponent<BoxCollider>();
            var gl = door.Find("Glide Target (at handle)"); gl.name = "Glide Target (into the car)"; gl.position = new Vector3(s.stop.x, s.floorY + 1.4f, s.stop.z);
            // call button + display on the zone side of the door
            var panelPos = door.TransformPoint(new Vector3(-1.5f, 1.25f, -0.7f));
            Prim(PrimitiveType.Cube, "Call Panel", door, panelPos, door.rotation, new Vector3(0.36f, 0.5f, 0.05f), iron, false);
            var btnGo = new GameObject("Call Button"); btnGo.transform.SetParent(door, false);
            btnGo.transform.position = door.TransformPoint(new Vector3(-1.5f, 1.15f, -0.735f));
            btnGo.transform.rotation = door.rotation * Quaternion.Euler(-90, 0, 0);
            var cap = Prim(PrimitiveType.Cylinder, "Button Cap", btnGo.transform, btnGo.transform.TransformPoint(new Vector3(0, 0.015f, 0)), btnGo.transform.rotation, new Vector3(0.11f, 0.015f, 0.11f), AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/Button Cap.mat") ?? timber, false, false);
            var bcol = btnGo.AddComponent<SphereCollider>(); bcol.isTrigger = true; bcol.radius = 0.07f; bcol.center = new Vector3(0, 0.04f, 0); btnGo.layer = 2;
            var pb = btnGo.AddComponent<PhysicalButton>();
            var pso = new SerializedObject(pb); pso.FindProperty("cap").objectReferenceValue = cap.transform; pso.FindProperty("capRenderer").objectReferenceValue = cap.GetComponent<Renderer>(); pso.ApplyModifiedPropertiesWithoutUndo();
            var lbl = new GameObject("Call Label"); lbl.transform.SetParent(door, false); lbl.transform.localPosition = new Vector3(-1.5f, 1.43f, -0.74f);
            var lt = lbl.AddComponent<TextMeshPro>(); lt.text = "CALL LIFT\n<size=60%>▲ to the Hub</size>"; lt.fontSize = 0.55f; lt.alignment = TextAlignmentOptions.Center; lt.color = new Color(1f, 0.82f, 0.45f); lt.fontStyle = FontStyles.Bold; lt.rectTransform.sizeDelta = new Vector2(0.4f, 0.16f);
            var disp = MakeDisplay(door, door.TransformPoint(new Vector3(-1.5f, 0.85f, -0.74f)), door.rotation);
            floorsData.Add(("Zone " + s.zone, floorDist[i + 1], leaf, new Vector3(0, s.dh - 0.2f, 0), dw, pb, disp, GateFor(-s.n), gl));
        }

        var elev = lift.gameObject.AddComponent<ShaftElevator>();
        var so = new SerializedObject(elev);
        var pathP = so.FindProperty("path"); pathP.arraySize = route.Count; for (int i = 0; i < route.Count; i++) pathP.GetArrayElementAtIndex(i).vector3Value = route[i];
        var fl = so.FindProperty("floors"); fl.arraySize = floorsData.Count;
        for (int i = 0; i < floorsData.Count; i++)
        {
            var f = floorsData[i]; var e = fl.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("name").stringValue = f.name; e.FindPropertyRelative("distance").floatValue = f.dist;
            e.FindPropertyRelative("landingLeaf").objectReferenceValue = f.leaf; e.FindPropertyRelative("leafOpenOffset").vector3Value = f.off;
            e.FindPropertyRelative("doorway").objectReferenceValue = f.doorway; e.FindPropertyRelative("callButton").objectReferenceValue = f.btn;
            e.FindPropertyRelative("display").objectReferenceValue = f.disp; e.FindPropertyRelative("carGate").intValue = f.gate;
            e.FindPropertyRelative("glideTarget").objectReferenceValue = f.glide;
        }
        so.FindProperty("car").objectReferenceValue = car;
        var cg = so.FindProperty("carGates"); cg.arraySize = 4; for (int i = 0; i < 4; i++) cg.GetArrayElementAtIndex(i).objectReferenceValue = gates[i];
        so.FindProperty("carInterior").objectReferenceValue = ic; so.FindProperty("carAudio").objectReferenceValue = audio; so.FindProperty("carLamp").objectReferenceValue = lamp;
        so.ApplyModifiedPropertiesWithoutUndo();

        sb.AppendLine($"floor distances: {string.Join(", ", floorsData.Select(f => f.name + " " + f.dist.ToString("0.0")))}");
        sb.AppendLine($"dirt chunks {chunks}, invisible backing {backing}");
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return sb.ToString();
    }

    static TMP_Text MakeDisplay(Transform parent, Vector3 pos, Quaternion rot)
    {
        var g = new GameObject("Lift Display"); g.transform.SetParent(parent, true); g.transform.SetPositionAndRotation(pos, rot);
        var t = g.AddComponent<TextMeshPro>(); t.text = "LIFT: Hub"; t.fontSize = 0.5f; t.alignment = TextAlignmentOptions.Center; t.color = new Color(0.5f, 1f, 0.7f); t.fontStyle = FontStyles.Bold;
        t.rectTransform.sizeDelta = new Vector2(0.9f, 0.3f);
        return t;
    }
}
