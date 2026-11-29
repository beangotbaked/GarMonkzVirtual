using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Vertical cave reshape: lowers Zones 2-6 (and everything that belongs to them) and turns the far end of each
/// gate tunnel into a climbable drop shaft so every zone sits clearly deeper than the previous one.
public static class Reshape
{
    // Vertical offset per zone (Zone 1 = shallow starter cave, stays at Hub level).
    public static readonly float[] ZoneDelta = { 0f, 0f, -3f, -6.5f, -8.5f, -11.5f, -19f }; // index = zone number

    static readonly (string tunnel, int fromZone, int toZone, bool alongX)[] Tunnels =
    {
        ("Tunnel 3 - Tier Gate", 1, 2, false),   // Descent (Zone 1 level) -> Zone 2
        ("Tunnel 4 - Tier 3 Gate", 2, 3, false),
        ("Tunnel 5 - Tier 4 Gate", 3, 4, true),
        ("Tunnel 6 - Tier 5 Gate", 4, 5, false),
        ("Tunnel 7 - Tier 6 Gate", 5, 6, false),
    };

    static readonly string[] ZoneRoots = { null, "Zone 1 - Shallow Cave", "Zone 2 - Deep Crystal Cavern", "Zone 3 - Amethyst Geode Rift", "Zone 4 - Molten Magma Chasm", "Zone 5 - Void Crystal Abyss", "Zone 6 - Core Titan Vault" };

    const float ShaftLength = 1.4f;
    const float Slab = 0.4f;

    static Transform Map => GameObject.Find("Cave Map").transform;

    static int ZoneFromName(string n)
    {
        var m = Regex.Match(n, @"Zone (\d)");
        return m.Success ? int.Parse(m.Groups[1].Value) : 0;
    }

    static void MoveY(Transform t, float dy) { if (dy != 0f) t.position += Vector3.up * dy; }

    static GameObject Box(string name, Transform parent, Vector3 min, Vector3 max, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = (min + max) * 0.5f;
        go.transform.localScale = max - min;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        go.isStatic = true;
        return go;
    }

    public static string Run()
    {
        var sb = new StringBuilder();
        if (Map.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Shaft Lower Floor"))
            return "Already reshaped - skipped.";

        // ---- 1. Zone rooms ----
        for (int z = 2; z <= 6; z++) MoveY(Map.Find(ZoneRoots[z]), ZoneDelta[z]);

        // ---- 2. Tunnels move with the zone they leave from, then get a drop shaft at the far end ----
        foreach (var (name, from, to, alongX) in Tunnels)
        {
            var t = Map.Find(name);
            float dA = ZoneDelta[from], dB = ZoneDelta[to], s = dA - dB;
            MoveY(t, dA);
            sb.AppendLine(BuildShaft(t, alongX, s));
        }

        // ---- 3. Things outside the zone roots that belong to a zone ----
        var hz = Map.Find("Cave Hazards");
        foreach (Transform group in hz)
            foreach (Transform h in group)
            {
                int z = ZoneFromName(h.name);
                if (z == 0) z = ZoneFromName(group.name);
                if (z == 0 && group.name.Contains("Magma")) z = 4;
                if (z == 0) { sb.AppendLine("  ?? hazard without zone: " + h.name); continue; }
                MoveY(h, ZoneDelta[z]);
            }
        foreach (Transform a in Map.Find("Zone Atmosphere")) MoveY(a, ZoneDelta[ZoneFromName(a.name)]);
        foreach (Transform g in GameObject.Find("Cave Events").transform)
            if (g.name.Contains("Spawn Points"))
                foreach (Transform p in g) MoveY(p, ZoneDelta[ZoneFromName(p.name)]);

        // ---- 4. Zone bounds (deepest-zone tracking + headlamp zone lighting) ----
        var pp = Object.FindFirstObjectByType<GarMonkz.Mining.PlayerProgress>();
        var so = new SerializedObject(pp);
        var zb = so.FindProperty("zoneBounds");
        for (int i = 0; i < zb.arraySize; i++)
        {
            var p = zb.GetArrayElementAtIndex(i); var b = p.boundsValue; b.center += Vector3.up * ZoneDelta[i + 1]; p.boundsValue = b;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        var lamp = Object.FindFirstObjectByType<GarMonkz.Shop.HeadlampController>();
        so = new SerializedObject(lamp);
        var zones = so.FindProperty("zones");
        for (int i = 0; i < zones.arraySize; i++)
        {
            var e = zones.GetArrayElementAtIndex(i);
            int z = ZoneFromName(e.FindPropertyRelative("name").stringValue);
            if (z == 0) continue;
            var bp = e.FindPropertyRelative("bounds"); var b = bp.boundsValue; b.center += Vector3.up * ZoneDelta[z]; bp.boundsValue = b;
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        sb.AppendLine("Saved: " + EditorSceneManager.SaveScene(scene));
        return sb.ToString();
    }

    /// Turns the last ShaftLength metres of a tunnel into a vertical shaft dropping s metres to the next zone's entrance.
    static string BuildShaft(Transform tunnel, bool alongX, float s)
    {
        var floor = tunnel.Find("Floor");
        var fb = floor.GetComponent<Renderer>().bounds;
        var wallMat = tunnel.GetComponentsInChildren<MeshRenderer>().First(r => r.name.StartsWith("Wall")).sharedMaterial;
        var floorMat = floor.GetComponent<MeshRenderer>().sharedMaterial;
        int ax = alongX ? 0 : 2, wx = alongX ? 2 : 0;
        float L0 = fb.min[ax], L1 = fb.max[ax], W0 = fb.min[wx], W1 = fb.max[wx];
        float topA = fb.max.y, topB = topA - s;
        float ceilTop = tunnel.Find("Ceiling").GetComponent<Renderer>().bounds.max.y;
        float openTopB = tunnel.Find("Ceiling").GetComponent<Renderer>().bounds.min.y - s; // next zone's opening top (same size as tunnel)
        float cut = L1 - ShaftLength;

        Vector3 V(float a, float y, float w) { var v = new Vector3(); v[ax] = a; v.y = y; v[wx] = w; return v; }

        // Make room for the shaft: slide the gate barrier + its sign back toward the tunnel entrance if needed.
        var gate = tunnel.GetComponentInChildren<GarMonkz.Mining.BreakableGate>();
        float gateMax = gate.GetComponent<BoxCollider>().bounds.max[ax];
        float shift = Mathf.Min(0f, (cut - 0.15f) - gateMax);
        if (shift < 0f)
        {
            foreach (Transform c in tunnel)
                if (c.GetComponent<GarMonkz.Mining.BreakableGate>() != null || c.name.EndsWith("Sign"))
                { var p = c.position; p[ax] += shift; c.position = p; }
        }

        // Props (rocks, crystals, torches) that sat on the part of the floor that is now the shaft drop with it.
        int droppedProps = 0;
        foreach (Transform group in tunnel)
        {
            if (group.GetComponent<Renderer>() != null || group.GetComponent<GarMonkz.Mining.BreakableGate>() != null || group.name.EndsWith("Sign")) continue;
            foreach (Transform prop in group.Cast<Transform>().ToArray())
            {
                var rs = prop.GetComponentsInChildren<Renderer>();
                var lights = prop.GetComponentsInChildren<Light>();
                Vector3 c = rs.Length > 0 ? rs.Aggregate(rs[0].bounds, (b, r) => { b.Encapsulate(r.bounds); return b; }).center : prop.position;
                if (c[ax] > cut - 0.05f) { MoveY(prop, -s); droppedProps++; }
            }
        }

        // Upper floor now stops at the shaft edge.
        var fs = floor.localScale; var fp = floor.position;
        fs[ax] = cut - L0; fp[ax] = (L0 + cut) * 0.5f;
        floor.localScale = fs; floor.position = fp;

        var shaft = new GameObject("Drop Shaft").transform;
        shaft.SetParent(tunnel, false);
        Box("Shaft Back Wall", shaft, V(cut - Slab, topB - Slab, W0), V(cut, topA - Slab, W1), wallMat);
        Box("Shaft Lower Floor", shaft, V(cut - Slab, topB - Slab, W0), V(L1, topB, W1), floorMat);
        Box("Shaft Cap", shaft, V(L1, openTopB, W0), V(L1 + Slab, ceilTop, W1), wallMat);
        foreach (Transform w in tunnel)
        {
            if (!w.name.StartsWith("Wall")) continue;
            var b = w.GetComponent<Renderer>().bounds;
            Box("Shaft " + w.name, shaft, V(cut - Slab, topB - Slab, b.min[wx]), V(L1, topA, b.max[wx]), wallMat);
        }
        int ledges = 0;
        for (float h = 1.6f; h <= s - 0.6f; h += 1.6f, ledges++)
            Box("Climb Ledge " + (ledges + 1), shaft, V(cut, topB + h - 0.25f, W0 + Slab), V(cut + 0.35f, topB + h, W1 - Slab), wallMat);

        return $"  {tunnel.name}: shaft drop {s:0.0} m, gate moved {shift:0.00} m, props dropped {droppedProps}, ledges {ledges}";
    }
}
