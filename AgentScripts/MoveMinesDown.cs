using System.Linq;
using System.Text;
using GarMonkz.Mining;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Moves the whole mine system straight down by WorldLayout.MinesOffsetY, plus every world-space position / zone that
/// belongs to it. Run Move(), then Save(). Refuses to run twice.
public static class MoveMinesDown
{
    static readonly string[] MineRoots =
    {
        "Cave Map", "Zipline Network", "Mining Shop", "Ore Nodes", "Ore Counter Sign", "Cube", "Co-Op Mega-Geodes",
        "Cave Events", "Cave Critters", "Cave Glow FX", "Cave Glow Lights", "Cave Glow Volume", "Companion Drone", "Audio Source (1)",
    };
    // the mines' extent before the move (with margin): data inside it belongs to the mines
    static readonly Bounds OldMines = new Bounds(new Vector3(46.9f, -35.7f, 74.5f), new Vector3(220f, 190f, 300f));

    static Transform[] Roots() => UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()
        .Where(g => MineRoots.Contains(g.name)).Select(g => g.transform).ToArray();

    static bool UnderMines(Component c) => MineRoots.Contains(c.transform.root.name);

    public static string Move()
    {
        var sb = new StringBuilder();
        var d = new Vector3(0f, WorldLayout.MinesOffsetY, 0f);
        var cave = GameObject.Find("Cave Map");
        if (cave == null) return "Cave Map not found";
        if (cave.transform.position.y < WorldLayout.MinesOffsetY * 0.5f) return "ALREADY MOVED (Cave Map at y " + cave.transform.position.y + ") - nothing done";

        // ---- 1. world-space data (shift BEFORE moving, while it still lines up with the old positions)
        int n;
        var el = Object.FindFirstObjectByType<ShaftElevator>(FindObjectsInactive.Include);
        { var so = new SerializedObject(el); var p = so.FindProperty("path"); for (int i = 0; i < p.arraySize; i++) p.GetArrayElementAtIndex(i).vector3Value += d; so.ApplyModifiedPropertiesWithoutUndo(); sb.AppendLine($"ShaftElevator.path: {p.arraySize} route points shifted"); }

        n = 0;
        foreach (var f in Object.FindObjectsByType<GarMonkz.Survival.FallingDripstone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        { var so = new SerializedObject(f); var b = so.FindProperty("roofBounds"); var v = b.boundsValue; if (v.size != Vector3.zero) { v.center += d; b.boundsValue = v; n++; } so.ApplyModifiedPropertiesWithoutUndo(); }
        sb.AppendLine($"FallingDripstone.roofBounds: {n} shifted");

        var prog = Object.FindFirstObjectByType<PlayerProgress>(FindObjectsInactive.Include);
        { var so = new SerializedObject(prog); var z = so.FindProperty("zoneBounds"); n = 0; for (int i = 0; i < z.arraySize; i++) { var e = z.GetArrayElementAtIndex(i); var v = e.boundsValue; if (OldMines.Contains(v.center)) { v.center += d; e.boundsValue = v; n++; } } so.ApplyModifiedPropertiesWithoutUndo(); sb.AppendLine($"PlayerProgress.zoneBounds: {n}/{z.arraySize} shifted"); }

        var lamp = Object.FindFirstObjectByType<GarMonkz.Shop.HeadlampController>(FindObjectsInactive.Include);
        if (lamp != null) { var so = new SerializedObject(lamp); var z = so.FindProperty("zones"); n = 0; for (int i = 0; i < z.arraySize; i++) { var e = z.GetArrayElementAtIndex(i).FindPropertyRelative("bounds"); var v = e.boundsValue; if (v.size != Vector3.zero && OldMines.Contains(v.center)) { v.center += d; e.boundsValue = v; n++; } } so.ApplyModifiedPropertiesWithoutUndo(); sb.AppendLine($"HeadlampController.zones: {n}/{z.arraySize} shifted"); }

        n = 0;
        foreach (var disp in Object.FindObjectsByType<GarMonkz.Shop.ShopDispenser>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        { if (!UnderMines(disp)) continue; var so = new SerializedObject(disp); var b = so.FindProperty("chuteBounds"); var v = b.boundsValue; if (v.size != Vector3.zero) { v.center += d; b.boundsValue = v; n++; } so.ApplyModifiedPropertiesWithoutUndo(); }
        sb.AppendLine($"ShopDispenser.chuteBounds: {n} shifted");

        n = 0;
        foreach (var net in Object.FindObjectsByType<GarMonkz.Survival.ChasmSafetyNet>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        { if (!UnderMines(net)) continue; var so = new SerializedObject(net); var k = so.FindProperty("killHeight"); k.floatValue += d.y; so.ApplyModifiedPropertiesWithoutUndo(); n++; }
        sb.AppendLine($"ChasmSafetyNet.killHeight: {n} shifted");

        // ---- 2. move the mine objects
        var roots = Roots();
        foreach (var r in roots) { r.position += d; EditorUtility.SetDirty(r); }
        sb.AppendLine($"moved {roots.Length} mine groups down {-d.y} m: {string.Join(", ", roots.Select(r => r.name))}");
        var missing = MineRoots.Except(roots.Select(r => r.name)).ToArray();
        if (missing.Length > 0) sb.AppendLine("  (not in scene: " + string.Join(", ", missing) + ")");

        // ---- 3. the outdoor-only hiding is no longer needed
        var atm = GameObject.Find("Overworld");
        foreach (var c in atm.GetComponents<MonoBehaviour>().Where(m => m != null && m.GetType().Name == "MinesVisibility").ToArray()) { Object.DestroyImmediate(c); sb.AppendLine("removed MinesVisibility component"); }

        // ---- 4. sanity: nothing of the mines left near the old spot, outdoor areas untouched
        var leftovers = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => OldMines.Contains(r.bounds.center) && r.bounds.size != Vector3.zero
            && r.transform.root.name != "Overworld" && r.transform.root.name != "Cosmetics Outpost" && r.transform.root.name != "Gorilla Rig" && r.transform.root.name != "Local Gorilla Avatar").Select(r => r.transform.root.name).Distinct().ToArray();
        sb.AppendLine("renderers still at the old mines spot: " + (leftovers.Length == 0 ? "none" : string.Join(", ", leftovers)));
        sb.AppendLine($"light probes in scene: {(LightmapSettings.lightProbes != null ? LightmapSettings.lightProbes.count : 0)}");
        EditorSceneManager.MarkSceneDirty(cave.scene);
        return sb.ToString();
    }

    public static string Save() { var s = UnityEngine.SceneManagement.SceneManager.GetActiveScene(); return "saved " + s.path + " " + EditorSceneManager.SaveScene(s); }
}
