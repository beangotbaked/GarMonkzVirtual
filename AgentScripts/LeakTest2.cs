using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using GarMonkz.Mining;
using UnityEditor;
using UnityEngine;

/// Leak test for the lift shaft: rays fired outward from points all along the route (and from the hall); a ray that
/// gets out of every known interior without hitting a collider is a hole. Patch() plugs holes with dirt chunks.
public static class LeakTest2
{
    const float W = 1.15f, Hh = 1.55f;
    static List<(Vector3 a, Vector3 b)> segs;
    static List<(Vector3 c, Quaternion r, Vector3 h)> boxes;

    static bool InSeg((Vector3 a, Vector3 b) s, Vector3 p)
    {
        var d = (s.b - s.a); float len = d.magnitude; if (len < 0.01f) return false; d /= len;
        float t = Vector3.Dot(p - s.a, d); if (t < -W || t > len + W) return false;
        var q = p - (s.a + d * Mathf.Clamp(t, 0, len));
        if (Mathf.Abs(d.y) > 0.95f) return Mathf.Abs(q.x) < W + 0.05f && Mathf.Abs(q.z) < W + 0.05f;
        var r = Vector3.Cross(Vector3.up, d).normalized; var u = Vector3.Cross(d, r);
        return Mathf.Abs(Vector3.Dot(q, r)) < W + 0.05f && Mathf.Abs(Vector3.Dot(q, u)) < Hh + 0.05f;
    }
    static bool InBox((Vector3 c, Quaternion r, Vector3 h) b, Vector3 p) { var l = Quaternion.Inverse(b.r) * (p - b.c); return Mathf.Abs(l.x) < b.h.x && Mathf.Abs(l.y) < b.h.y && Mathf.Abs(l.z) < b.h.z; }
    static bool Legit(Vector3 p) => segs.Any(s => InSeg(s, p)) || boxes.Any(b => InBox(b, p));

    static void Collect()
    {
        var elev = Object.FindFirstObjectByType<ShaftElevator>();
        var path = (Vector3[])typeof(ShaftElevator).GetField("path", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(elev);
        segs = new List<(Vector3, Vector3)>(); for (int i = 0; i + 1 < path.Length; i++) segs.Add((path[i], path[i + 1]));
        boxes = new List<(Vector3, Quaternion, Vector3)> { (new Vector3(8.125f, 1.06f, 1.45f), Quaternion.identity, new Vector3(2.2f, 2.0f, 3.9f)), (new Vector3(1.6f, 0.87f, 1.6f), Quaternion.identity, new Vector3(4.4f, 2.2f, 4.4f)) };
        var zb = new SerializedObject(Object.FindFirstObjectByType<PlayerProgress>()).FindProperty("zoneBounds");
        for (int i = 0; i < zb.arraySize; i++) { var b = zb.GetArrayElementAtIndex(i).boundsValue; boxes.Add((b.center, Quaternion.identity, b.extents + Vector3.one * 0.5f)); }
        foreach (Transform t in GameObject.Find("Cave Map").transform)
            if (t.name.StartsWith("Tunnel")) { var rs = t.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); boxes.Add((b.center, Quaternion.identity, b.extents)); }
        foreach (var ct in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(x => x.name == "Connector Tunnel"))
        { var rs = ct.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) continue; var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); boxes.Add((b.center, Quaternion.identity, b.extents + Vector3.one * 0.3f)); }
    }

    static int Pass(bool patch, StringBuilder log)
    {
        Physics.SyncTransforms(); Collect();
        var parent = GameObject.Find("Zipline Network/Lift System/Lift Shaft (dirt)").transform;
        var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Shaft/Dirt Loam Dark.mat");
        int leaks = 0, total = 0;
        var origins = new List<Vector3>();
        foreach (var s in segs) { float len = (s.b - s.a).magnitude; for (float t = 0; t <= len; t += 0.5f) origins.Add(Vector3.Lerp(s.a, s.b, len > 0 ? t / len : 0)); }
        origins.Add(new Vector3(8.1f, 1f, 1.45f)); origins.Add(new Vector3(8.1f, 1f, -1.2f)); origins.Add(new Vector3(8.1f, 1f, 4.2f));
        foreach (var o in origins)
            for (int i = 0; i < 26; i++)
            {
                float y = 1f - 2f * (i + 0.5f) / 26f, rad = Mathf.Sqrt(1 - y * y), th = i * 2.39996f; var dir = new Vector3(Mathf.Cos(th) * rad, y, Mathf.Sin(th) * rad);
                total++;
                if (Physics.Raycast(o, dir, 5f, 1, QueryTriggerInteraction.Ignore)) continue;
                bool leak = false; float e = 0.3f;
                for (; e <= 5f; e += 0.2f) { var q = o + dir * e; if (Physics.CheckSphere(q, 0.05f, 1, QueryTriggerInteraction.Ignore)) break; if (!Legit(q)) { leak = true; break; } }
                if (!leak) continue;
                leaks++;
                if (patch)
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = "Dirt Chunk (seam filler)"; go.transform.SetParent(parent, false);
                    go.transform.SetPositionAndRotation(o + dir * (e + 0.35f), Quaternion.LookRotation(dir) * Quaternion.Euler(Random.Range(-8f, 8f), Random.Range(-8f, 8f), 0));
                    go.transform.localScale = new Vector3(1.5f, 1.5f, 0.8f); go.GetComponent<MeshRenderer>().sharedMaterial = mat; go.isStatic = true; Physics.SyncTransforms();
                }
            }
        log.AppendLine($"{(patch ? "patch" : "check")}: {leaks} leaks / {total} rays");
        return leaks;
    }

    public static string Patch() { var sb = new StringBuilder(); for (int i = 0; i < 5; i++) if (Pass(true, sb) == 0) break; Pass(false, sb); return sb.ToString(); }
}
