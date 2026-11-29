using GarMonkz.Cosmetics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Local-only Room-Code &amp; Settings quick menu: "LocalOnlyUI" layer, scene object with QuickMenuGesture +
/// RoomSettingsPanel (never on the networked avatar), mirrors set to not draw the panel. Run Build(), then Save().
public static class BuildQuickMenu
{
    static int EnsureLayer(string name)
    {
        int existing = LayerMask.NameToLayer(name); if (existing >= 0) return existing;
        var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tm.FindProperty("layers");
        for (int i = 8; i < 32; i++)
        {
            var p = layers.GetArrayElementAtIndex(i);
            if (string.IsNullOrEmpty(p.stringValue)) { p.stringValue = name; tm.ApplyModifiedPropertiesWithoutUndo(); return i; }
        }
        return -1;
    }

    public static string Build()
    {
        int layer = EnsureLayer(RoomSettingsPanel.LayerName);
        var old = GameObject.Find("Quick Menu (Local Only)"); if (old != null) Object.DestroyImmediate(old);
        var go = new GameObject("Quick Menu (Local Only)"); go.layer = layer;
        var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Wildlife/Critter Glow Trail.mat");
        var panel = go.AddComponent<RoomSettingsPanel>();
        var so = new SerializedObject(panel); so.FindProperty("laserMaterial").objectReferenceValue = mat; so.ApplyModifiedPropertiesWithoutUndo();
        var gesture = go.AddComponent<QuickMenuGesture>();
        so = new SerializedObject(gesture); so.FindProperty("panel").objectReferenceValue = panel; so.FindProperty("ringMaterial").objectReferenceValue = mat; so.ApplyModifiedPropertiesWithoutUndo();
        int mirrors = 0;
        foreach (var m in Object.FindObjectsByType<MirrorSurface>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var mso = new SerializedObject(m); var cm = mso.FindProperty("cullingMask"); cm.intValue &= ~(1 << layer); mso.ApplyModifiedPropertiesWithoutUndo(); mirrors++;
        }
        var cam = Camera.main;
        string camInfo = cam != null ? $"VR camera draws layer {layer}: {(cam.cullingMask & (1 << layer)) != 0}" : "no main camera";
        EditorSceneManager.MarkSceneDirty(go.scene);
        return $"layer '{RoomSettingsPanel.LayerName}' = {layer}; Quick Menu (Local Only) created in the scene (not on NetworkPlayerPrefab); {mirrors} mirror(s) exclude it; {camInfo}";
    }

    public static string Save() { var s = EditorSceneManager.GetActiveScene(); return $"saved {s.path}: {EditorSceneManager.SaveScene(s)}"; }
}
