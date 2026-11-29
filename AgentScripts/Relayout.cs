using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// "Great Shaft" relayout: the zones are re-arranged into a U that rings a big open cave shaft beside the Hub, each
/// one deeper than the last, so every zone faces the shaft (and the Hub's Zipline Station).
///   West side (going down):  Zone 1 -> Tier-2 tunnel -> Zone 2 -> Tier-3 tunnel -> Zone 3
///   North side:              Zone 3 -> Tier-4 tunnel -> Rift Gallery corridor -> Zone 4 (lava room)
///   East side (going down):  Zone 4 -> Tier-5 tunnel -> Zone 5 -> Tier-6 tunnel -> Zone 6   (turned 180 deg)
/// Room interiors are untouched; only doorways move (Zone 1 now exits north, Zone 4 exits south over its Event
/// Ledge) and the old Tunnel 2 / Descent detour is removed.
public static class Relayout
{
    // Zone 1's new north doorway is centred here (x); Zone 2/3 follow it.
    const float C1 = 2.1f;
    const float Gallery = 10f;                        // length of the new Rift Gallery corridor
    static readonly Vector3 TA = new Vector3(C1 - 12.6f, 1.5f, 17.8f - 19.4f);      // Tier-2 tunnel .. Tier-4 tunnel
    static readonly Vector3 TB = new Vector3(C1 - 12.6f + Gallery, 1.5f, 17.8f - 19.4f); // Zone 4
    static readonly Vector3 PivotC = new Vector3(29.35f, 0f, 40f);                   // Zone 4 north exit -> south exit
    static readonly Quaternion R180 = Quaternion.Euler(0f, 180f, 0f);

    static Transform Map => GameObject.Find("Cave Map").transform;

    static int ZoneOf(string n) { var m = Regex.Match(n, @"Zone (\d)"); return m.Success ? int.Parse(m.Groups[1].Value) : 0; }

    static void Move(Transform t, Vector3 d) => t.position += d;
    static void MoveC(Transform t) { t.SetPositionAndRotation(R180 * (t.position - PivotC) + PivotC + TB, R180 * t.rotation); }
    static void ApplyZone(Transform t, int zone)
    {
        if (zone == 2 || zone == 3) Move(t, TA);
        else if (zone == 4) Move(t, TB);
        else if (zone == 5 || zone == 6) MoveC(t);
    }

    static GameObject Box(string name, Transform parent, Vector3 min, Vector3 max, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name; go.transform.SetParent(parent, true);
        go.transform.position = (min + max) * 0.5f; go.transform.localScale = max - min;
        go.transform.rotation = Quaternion.identity;
        if (parent.lossyScale != Vector3.one) go.transform.localScale = Vector3.Scale(max - min, new Vector3(1f / parent.lossyScale.x, 1f / parent.lossyScale.y, 1f / parent.lossyScale.z));
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        go.isStatic = true;
        return go;
    }

    static void CutOpening(Transform wall, int along, float a0, float a1, float y0, float y1)
    {
        var b = wall.GetComponent<Renderer>().bounds;
        var mat = wall.GetComponent<MeshRenderer>().sharedMaterial;
        var parent = wall.parent; string n = wall.name;
        Vector3 Mn(float a, float y) { var v = b.min; v[along] = a; v.y = y; return v; }
        Vector3 Mx(float a, float y) { var v = b.max; v[along] = a; v.y = y; return v; }
        if (a0 > b.min[along] + 0.01f) Box(n + " L", parent, Mn(b.min[along], b.min.y), Mx(a0, b.max.y), mat);
        if (a1 < b.max[along] - 0.01f) Box(n + " R", parent, Mn(a1, b.min.y), Mx(b.max[along], b.max.y), mat);
        if (y1 < b.max.y - 0.01f) Box(n + " Above", parent, Mn(a0, y1), Mx(a1, b.max.y), mat);
        if (y0 > b.min.y + 0.01f) Box(n + " Below", parent, Mn(a0, b.min.y), Mx(a1, y0), mat);
        Object.DestroyImmediate(wall.gameObject);
    }

    static Bounds RB(Transform t) => t.GetComponent<Renderer>().bounds;

    public static string Run()
    {
        var sb = new StringBuilder();
        if (Map.Find("Tunnel 5b - Rift Gallery") != null) return "Already relaid out - skipped.";
        if (Map.Find("Tunnel 3 - Tier Gate/Drop Shaft") == null) return "Run the vertical Reshape first.";

        var z1 = Map.Find("Zone 1 - Shallow Cave");
        var z4 = Map.Find("Zone 4 - Molten Magma Chasm");

        // ---- Zone 1: seal the old east doorway (Tunnel 2), open a north doorway for the Tier-2 tunnel ----
        var eL = RB(z1.Find("Wall E L")); var eAbove = RB(z1.Find("Wall E Above"));
        Box("Wall E (sealed)", z1, new Vector3(eL.min.x, eL.min.y, eL.max.z), new Vector3(eL.max.x, eAbove.min.y, eAbove.max.z), z1.Find("Wall E L").GetComponent<MeshRenderer>().sharedMaterial);
        float y1 = RB(z1.Find("Floor")).max.y;
        CutOpening(z1.Find("Wall N"), 0, C1 - 1.2f, C1 + 1.2f, y1, y1 + 2.6f);
        Object.DestroyImmediate(Map.Find("Tunnel 2").gameObject);
        Object.DestroyImmediate(Map.Find("Descent").gameObject);

        // ---- move the rooms + tunnels ----
        foreach (var n in new[] { "Tunnel 3 - Tier Gate", "Zone 2 - Deep Crystal Cavern", "Tunnel 4 - Tier 3 Gate", "Zone 3 - Amethyst Geode Rift", "Tunnel 5 - Tier 4 Gate" })
            Move(Map.Find(n), TA);
        Move(z4, TB);
        foreach (var n in new[] { "Tunnel 6 - Tier 5 Gate", "Zone 5 - Void Crystal Abyss", "Tunnel 7 - Tier 6 Gate", "Zone 6 - Core Titan Vault" })
            MoveC(Map.Find(n));
        Physics.SyncTransforms();

        // ---- Zone 4: seal the north exit, open a south exit above the Event Ledge (Tier-5 tunnel now leaves south) ----
        var nBelow = RB(z4.Find("Wall N Below")); var nAbove = RB(z4.Find("Wall N Above"));
        Box("Wall N (sealed)", z4, new Vector3(nBelow.min.x, nBelow.max.y, nBelow.min.z), new Vector3(nBelow.max.x, nAbove.min.y, nBelow.max.z), z4.Find("Wall N Below").GetComponent<MeshRenderer>().sharedMaterial);
        var t6Floor = RB(Map.Find("Tunnel 6 - Tier 5 Gate/Floor"));
        float sx0 = t6Floor.min.x + 0.4f, sx1 = t6Floor.max.x - 0.4f;
        CutOpening(z4.Find("Wall S"), 0, sx0, sx1, nBelow.max.y, nAbove.min.y);
        sb.AppendLine($"Zone 4 south exit x {sx0:0.0}..{sx1:0.0}, y {nBelow.max.y:0.00}..{nAbove.min.y:0.00}");

        // ---- Rift Gallery: corridor from the Tier-4 tunnel's lower end to Zone 4's west doorway ----
        var t5 = Map.Find("Tunnel 5 - Tier 4 Gate");
        var lower = RB(t5.Find("Drop Shaft/Shaft Lower Floor"));
        var t5Ceil = RB(t5.Find("Ceiling"));
        float x0 = lower.max.x, x1 = RB(z4.Find("Wall W Below")).min.x;
        float zA = lower.min.z, zB = lower.max.z, fy = lower.max.y, h = t5Ceil.min.y - RB(t5.Find("Floor")).max.y;
        var gallery = new GameObject("Tunnel 5b - Rift Gallery").transform; gallery.SetParent(Map, false);
        var rock = t5.Find("Wall S").GetComponent<MeshRenderer>().sharedMaterial; var flr = t5.Find("Floor").GetComponent<MeshRenderer>().sharedMaterial;
        Box("Floor", gallery, new Vector3(x0, fy - 0.4f, zA), new Vector3(x1, fy, zB), flr);
        Box("Ceiling", gallery, new Vector3(x0, fy + h, zA), new Vector3(x1, fy + h + 0.4f, zB), rock);
        Box("Corridor Wall S", gallery, new Vector3(x0, fy, zA), new Vector3(x1, fy + h, zA + 0.4f), rock);
        Box("Corridor Wall N", gallery, new Vector3(x0, fy, zB - 0.4f), new Vector3(x1, fy + h, zB), rock);
        var torch = Object.Instantiate(t5.Find("Torch").gameObject, gallery); torch.name = "Torch";
        var tc = torch.GetComponentsInChildren<Renderer>().Aggregate(new Bounds(torch.transform.position, Vector3.zero), (b, r) => { b.Encapsulate(r.bounds); return b; }).center;
        torch.transform.position += new Vector3((x0 + x1) * 0.5f - tc.x, fy + 1.9f - tc.y, (zB - 0.42f) - tc.z);
        sb.AppendLine($"Rift Gallery x {x0:0.0}..{x1:0.0}, z {zA:0.0}..{zB:0.0}, floor {fy:0.00}");

        // ---- things outside the zone roots that belong to a zone ----
        foreach (Transform group in Map.Find("Cave Hazards"))
            foreach (Transform hz in group)
            {
                int z = ZoneOf(hz.name); if (z == 0) z = ZoneOf(group.name); if (z == 0 && group.name.Contains("Magma")) z = 4;
                ApplyZone(hz, z);
            }
        foreach (Transform a in Map.Find("Zone Atmosphere")) ApplyZone(a, ZoneOf(a.name));
        foreach (Transform g in GameObject.Find("Cave Events").transform)
            if (g.name.Contains("Spawn Points")) foreach (Transform p in g) ApplyZone(p, ZoneOf(p.name));

        // ---- zone bounds (deepest-zone tracking + headlamp lighting): room interiors ----
        string[] roots = { null, "Zone 1 - Shallow Cave", "Zone 2 - Deep Crystal Cavern", "Zone 3 - Amethyst Geode Rift", "Zone 4 - Molten Magma Chasm", "Zone 5 - Void Crystal Abyss", "Zone 6 - Core Titan Vault" };
        var interiors = new Bounds[7];
        for (int z = 1; z <= 6; z++)
        {
            var r = Map.Find(roots[z]); var f = RB(r.Find("Floor")); var c = RB(r.Find("Ceiling"));
            var b = new Bounds(); b.SetMinMax(new Vector3(f.min.x + 0.4f, f.max.y, f.min.z + 0.4f), new Vector3(f.max.x - 0.4f, c.min.y, f.max.z - 0.4f));
            interiors[z] = b;
            sb.AppendLine($"Zone {z}: {b.min.ToString("0.0")}..{b.max.ToString("0.0")}");
        }
        var pp = Object.FindFirstObjectByType<GarMonkz.Mining.PlayerProgress>();
        var so = new SerializedObject(pp); var zb = so.FindProperty("zoneBounds");
        for (int i = 0; i < zb.arraySize && i < 6; i++) zb.GetArrayElementAtIndex(i).boundsValue = interiors[i + 1];
        so.ApplyModifiedPropertiesWithoutUndo();
        var lamp = Object.FindFirstObjectByType<GarMonkz.Shop.HeadlampController>();
        so = new SerializedObject(lamp); var zones = so.FindProperty("zones");
        for (int i = 0; i < zones.arraySize; i++)
        {
            var e = zones.GetArrayElementAtIndex(i); int z = ZoneOf(e.FindPropertyRelative("name").stringValue);
            if (z > 0) e.FindPropertyRelative("bounds").boundsValue = interiors[z];
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        // ---- sanity: rooms/tunnels must not overlap (except where they join) ----
        var parts = Map.Cast<Transform>().Where(t => t.name.StartsWith("Zone ") && t.name != "Zone Atmosphere" || t.name.StartsWith("Tunnel") || t.name == "Hub Room").ToArray();
        Bounds All(Transform t) { var rs = t.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds; foreach (var x in rs) b.Encapsulate(x.bounds); b.Expand(-0.5f); return b; }
        for (int i = 0; i < parts.Length; i++) for (int j = i + 1; j < parts.Length; j++)
            if (All(parts[i]).Intersects(All(parts[j]))) sb.AppendLine($"  overlap: {parts[i].name} <-> {parts[j].name}");

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return sb.ToString();
    }
}
