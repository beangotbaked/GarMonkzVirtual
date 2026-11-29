using System.Collections.Generic;
using System.Linq;
using System.Text;
using GarMonkz.Mining;
using GarMonkz.Shop;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Lift single cable + carriage, backpack hinged lid, drone front-facing button. Run Build(), then Save().
public static class BuildCarriage
{
    const float Ceiling = 1.38f, Wall = 1.0f, CableR = 0.012f, WheelR = 0.045f;

    static Material Mat(string name)
    {
        foreach (var g in AssetDatabase.FindAssets(name + " t:Material"))
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            if (System.IO.Path.GetFileNameWithoutExtension(p) == name) return AssetDatabase.LoadAssetAtPath<Material>(p);
        }
        return null;
    }

    static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Material m, bool world = true)
    {
        var go = GameObject.CreatePrimitive(type); go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        if (world) go.transform.SetPositionAndRotation(pos, rot); else { go.transform.localPosition = pos; go.transform.localRotation = rot; }
        go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.layer = parent.gameObject.layer;
        return go;
    }

    static void Rod(Transform parent, string name, Vector3 a, Vector3 b, float thickness, Material m)
    {
        var d = b - a; if (d.magnitude < 0.005f) return;
        Part(PrimitiveType.Cylinder, name, parent, (a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, d.normalized), new Vector3(thickness, d.magnitude * 0.5f, thickness), m);
    }

    // ------------------------------------------------------------------ lift
    static string BuildLift(StringBuilder sb)
    {
        var el = Object.FindFirstObjectByType<ShaftElevator>(FindObjectsInactive.Include);
        var sys = el.transform;
        var shaft = sys.Find("Lift Shaft (dirt)");
        var rails = shaft.Cast<Transform>().Where(t => t.name == "Guide Rail").ToList();
        foreach (var r in rails) Object.DestroyImmediate(r.gameObject);
        sb.AppendLine($"removed {rails.Count} loose guide-rail bars");

        var old = sys.Find("Lift Cable"); if (old != null) Object.DestroyImmediate(old.gameObject);
        var root = new GameObject("Lift Cable").transform; root.SetParent(sys, false);
        var steel = Mat("Zipline Steel"); var iron = Mat("Door Iron"); var dark = Mat("Drone Dark") ?? iron;

        var path = el.PathPoints;
        var q = LiftCable.BuildCable(path, Ceiling, Wall, out _);

        // ---- the cable: one continuous line, each run drawn once (station spurs go in and back out the same way)
        var cableRoot = new GameObject("Steel Cable").transform; cableRoot.SetParent(root, false);
        var done = new HashSet<string>();
        string Key(Vector3 a, Vector3 b) { string ka = Vector3Int.RoundToInt(a * 20f).ToString(), kb = Vector3Int.RoundToInt(b * 20f).ToString(); return string.CompareOrdinal(ka, kb) < 0 ? ka + kb : kb + ka; }
        int runs = 0;
        for (int i = 1; i < q.Length; i++)
        {
            if ((q[i] - q[i - 1]).magnitude < 0.01f || !done.Add(Key(q[i - 1], q[i]))) continue;
            var d = (q[i] - q[i - 1]).normalized;
            Rod(cableRoot, "Cable Run", q[i - 1] - d * CableR, q[i] + d * CableR, CableR * 2f, steel);
            runs++;
        }

        // ---- bends: sheave wheel on an axle bracket to the rock; ends / spur ends: anchor plate
        Physics.SyncTransforms();
        var hw = new GameObject("Sheaves + Anchors").transform; hw.SetParent(root, false);
        var placed = new List<Vector3>();
        int sheaves = 0, anchors = 0;
        Vector3? Wall2(Vector3 from, Vector3 dir, float max)
        {
            var hits = Physics.RaycastAll(from, dir, max, ~0, QueryTriggerInteraction.Ignore).Where(h => !h.collider.transform.IsChildOf(el.Car)).OrderBy(h => h.distance);
            foreach (var h in hits) return h.point;
            return null;
        }
        for (int i = 0; i < q.Length; i++)
        {
            if (placed.Any(p => (p - q[i]).sqrMagnitude < 0.0025f)) continue;
            Vector3? din = i > 0 && (q[i] - q[i - 1]).sqrMagnitude > 1e-4f ? (q[i] - q[i - 1]).normalized : (Vector3?)null;
            Vector3? dout = i < q.Length - 1 && (q[i + 1] - q[i]).sqrMagnitude > 1e-4f ? (q[i + 1] - q[i]).normalized : (Vector3?)null;
            bool end = !din.HasValue || !dout.HasValue || Vector3.Angle(din.Value, dout.Value) > 172f;
            if (end)
            {
                var along = din ?? -dout.Value;
                Part(PrimitiveType.Cube, "Cable Anchor Plate", hw, q[i] + along * 0.03f, Quaternion.LookRotation(along), new Vector3(0.12f, 0.12f, 0.03f), iron);
                Part(PrimitiveType.Sphere, "Cable Clamp", hw, q[i], Quaternion.identity, Vector3.one * 0.04f, dark);
                var w = Wall2(q[i], along, 3f);
                if (w.HasValue) Rod(hw, "Anchor Bolt", q[i] + along * 0.04f, w.Value + along * 0.05f, 0.03f, iron);
                anchors++; placed.Add(q[i]);
                continue;
            }
            float ang = Vector3.Angle(din.Value, dout.Value);
            Part(PrimitiveType.Sphere, "Cable Joint", hw, q[i], Quaternion.identity, Vector3.one * CableR * 2.2f, steel); // keeps the bend continuous
            if (ang < 8f) { placed.Add(q[i]); continue; }
            var axle = Vector3.Cross(din.Value, dout.Value).normalized;
            var inner = (dout.Value - din.Value).normalized;
            const float r = 0.08f;
            var c = q[i] + inner * (r + CableR);
            Part(PrimitiveType.Cylinder, "Sheave", hw, c, Quaternion.FromToRotation(Vector3.up, axle), new Vector3(r * 2f, 0.012f, r * 2f), dark);
            Part(PrimitiveType.Cylinder, "Sheave Hub", hw, c, Quaternion.FromToRotation(Vector3.up, axle), new Vector3(0.05f, 0.03f, 0.05f), iron);
            // axle bracket out to whichever side wall / ceiling is nearer
            var w1 = Wall2(c, axle, 2f); var w2 = Wall2(c, -axle, 2f);
            Vector3? wall = w1.HasValue && (!w2.HasValue || (w1.Value - c).sqrMagnitude < (w2.Value - c).sqrMagnitude) ? w1 : w2;
            if (wall.HasValue) Rod(hw, "Sheave Bracket", c, wall.Value + (wall.Value - c).normalized * 0.05f, 0.035f, iron);
            sheaves++; placed.Add(q[i]);
        }

        // ---- carriage: +Z along the cable, -Y toward the car; wheels ride on top of the cable between two side plates
        var carriage = new GameObject("Lift Carriage").transform; carriage.SetParent(root, false);
        carriage.SetPositionAndRotation(q[0], Quaternion.LookRotation((q[1] - q[0]).normalized, Vector3.up));
        float wy = CableR + WheelR;
        var wheels = new List<Transform>();
        foreach (var z in new[] { -0.08f, 0.08f })
        {
            var wheel = Part(PrimitiveType.Cylinder, "Pulley Wheel", carriage, new Vector3(0f, wy, z), Quaternion.Euler(0f, 0f, 90f), new Vector3(WheelR * 2f, 0.011f, WheelR * 2f), dark, false);
            Part(PrimitiveType.Cube, "Wheel Spoke", wheel.transform, new Vector3(0f, 1.1f, 0f), Quaternion.identity, new Vector3(0.9f, 0.6f, 0.18f), iron, false); // shows the roll
            wheels.Add(wheel.transform);
            Part(PrimitiveType.Cylinder, "Axle", carriage, new Vector3(0f, wy, z), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.014f, 0.032f, 0.014f), iron, false);
        }
        foreach (var x in new[] { -0.024f, 0.024f })
            Part(PrimitiveType.Cube, "Side Plate", carriage, new Vector3(x, -0.01f, 0f), Quaternion.identity, new Vector3(0.008f, 0.15f, 0.25f), iron, false);
        Part(PrimitiveType.Cube, "Hanger Block", carriage, new Vector3(0f, -0.085f, 0f), Quaternion.identity, new Vector3(0.08f, 0.05f, 0.13f), iron, false);

        var strut = Part(PrimitiveType.Cylinder, "Carriage Strut", root, q[0], Quaternion.identity, new Vector3(0.06f, 0.1f, 0.06f), iron);
        var foot = Part(PrimitiveType.Cube, "Strut Mount Plate", root, q[0], Quaternion.identity, new Vector3(0.16f, 0.03f, 0.16f), dark);

        var lc = root.gameObject.AddComponent<LiftCable>();
        var so = new SerializedObject(lc);
        so.FindProperty("elevator").objectReferenceValue = el;
        so.FindProperty("carriage").objectReferenceValue = carriage;
        so.FindProperty("strut").objectReferenceValue = strut.transform;
        so.FindProperty("strutFoot").objectReferenceValue = foot.transform;
        var wp = so.FindProperty("wheels"); wp.arraySize = wheels.Count;
        for (int i = 0; i < wheels.Count; i++) wp.GetArrayElementAtIndex(i).objectReferenceValue = wheels[i];
        so.FindProperty("ceilingOffset").floatValue = Ceiling; so.FindProperty("wallOffset").floatValue = Wall;
        so.FindProperty("wheelRadius").floatValue = WheelR;
        so.ApplyModifiedPropertiesWithoutUndo();
        return $"cable: {runs} runs, {sheaves} bend sheaves, {anchors} end anchors, carriage + strut wired";
    }

    // ------------------------------------------------------------------ backpack lid
    static string BuildBackpack()
    {
        var inv = Object.FindFirstObjectByType<BackpackInventory>(FindObjectsInactive.Include);
        var mesh = inv.transform.Find("Backpack Mesh");
        var flap = mesh.Find("Flap"); var bag = mesh.Find("Bag");
        var lidMat = flap != null ? flap.GetComponent<Renderer>().sharedMaterial : bag.GetComponent<Renderer>().sharedMaterial;
        if (flap != null) Object.DestroyImmediate(flap.gameObject);
        foreach (var n in new[] { "Lid Hinge", "Opening" }) { var o = mesh.Find(n); if (o != null) Object.DestroyImmediate(o.gameObject); }

        // dark inside of the bag, seen when the lid swings up
        var insidePath = "Assets/Materials/Mining/Backpack Inside.mat";
        var inside = AssetDatabase.LoadAssetAtPath<Material>(insidePath);
        if (inside == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials/Mining")) AssetDatabase.CreateFolder("Assets/Materials", "Mining");
            inside = new Material(Shader.Find("Universal Render Pipeline/Lit")); inside.SetColor("_BaseColor", new Color(0.06f, 0.045f, 0.035f)); inside.SetFloat("_Smoothness", 0.1f);
            AssetDatabase.CreateAsset(inside, insidePath);
        }
        // bag: centre (0,0,-0.02), size 0.26 x 0.32 x 0.12 -> top at y 0.16, body side at z +0.04, outer side at z -0.08
        Part(PrimitiveType.Cube, "Opening", mesh, new Vector3(0f, 0.158f, -0.02f), Quaternion.identity, new Vector3(0.22f, 0.006f, 0.095f), inside, false);
        var hinge = new GameObject("Lid Hinge").transform; hinge.SetParent(mesh, false);
        hinge.localPosition = new Vector3(0f, 0.162f, 0.042f); hinge.gameObject.layer = mesh.gameObject.layer;
        Part(PrimitiveType.Cube, "Lid", hinge, new Vector3(0f, 0.012f, -0.064f), Quaternion.identity, new Vector3(0.275f, 0.024f, 0.134f), lidMat, false);
        Part(PrimitiveType.Cube, "Lid Lip", hinge, new Vector3(0f, -0.012f, -0.128f), Quaternion.identity, new Vector3(0.2f, 0.045f, 0.012f), lidMat, false);
        Part(PrimitiveType.Cube, "Strap Buckle", hinge, new Vector3(0f, -0.03f, -0.136f), Quaternion.identity, new Vector3(0.05f, 0.03f, 0.008f), Mat("Door Iron"), false);

        var so = new SerializedObject(inv);
        so.FindProperty("lidHinge").objectReferenceValue = hinge;
        so.FindProperty("mouthLocal").vector3Value = mesh.localPosition + new Vector3(0f, 0.17f, -0.02f);
        so.ApplyModifiedPropertiesWithoutUndo();
        return "backpack: hinged lid (+ lip + buckle) on the body-side top edge, dark opening, wired to BackpackInventory";
    }

    // ------------------------------------------------------------------ drone front panel
    static string BuildDrone()
    {
        var drone = Object.FindFirstObjectByType<CompanionDrone>(FindObjectsInactive.Include);
        var vis = drone.transform.Find("Visual");
        var screen = vis.Find("Screen"); var counter = vis.Find("Counter"); var button = vis.Find("Deposit Button");
        // front (+Z) faces the player now: screen up top, red arrow button right below it, both facing you
        screen.localPosition = new Vector3(0f, 0.034f, 0.07f); screen.localRotation = Quaternion.identity; screen.localScale = new Vector3(0.075f, 0.042f, 0.008f);
        counter.localPosition = new Vector3(0f, 0.034f, 0.0755f); counter.localRotation = Quaternion.Euler(0f, 180f, 0f);
        button.localPosition = new Vector3(0f, -0.028f, 0.074f);
        button.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward); // button faces +Z, its arrow points up (fly off)
        var pb = button.GetComponent<PhysicalButton>();
        var so = new SerializedObject(pb); so.FindProperty("ignoreHandsHoldingItems").boolValue = true; so.ApplyModifiedPropertiesWithoutUndo();
        return "drone: screen + counter + red deposit button moved to the front (facing you); button ignores hands holding items";
    }

    public static string LiftOnly()
    {
        var sb = new StringBuilder();
        sb.AppendLine(BuildLift(sb));
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return sb.ToString();
    }

    public static string Build()
    {
        var sb = new StringBuilder();
        sb.AppendLine(BuildLift(sb));
        sb.AppendLine(BuildBackpack());
        sb.AppendLine(BuildDrone());
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return sb.ToString();
    }

    public static string Save() { AssetDatabase.SaveAssets(); var s = UnityEngine.SceneManagement.SceneManager.GetActiveScene(); return "saved " + s.path + " " + EditorSceneManager.SaveScene(s); }
}
