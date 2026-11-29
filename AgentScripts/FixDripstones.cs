using System.Linq; using System.Text; using UnityEngine; using UnityEditor; using UnityEditor.SceneManagement; using GarMonkz.Survival; using GarMonkz.Mining;
/// Dripstone roof zones from the real zone rooms + fresh valid roof placement. Run(), saves the scene.
public static class FixDripstones { public static string Run(){
  var sb=new StringBuilder(); Physics.SyncTransforms();
  var prog=Object.FindFirstObjectByType<PlayerProgress>(); var zb=new SerializedObject(prog).FindProperty("zoneBounds");
  int placed=0, total=0;
  foreach(var d in Object.FindObjectsByType<FallingDripstone>(FindObjectsInactive.Include,FindObjectsSortMode.None).OrderBy(x=>x.name)){
    total++; int zi=d.name.IndexOf("(Zone "); int zone=d.name[zi+6]-'0';
    var room=zb.GetArrayElementAtIndex(zone-1).boundsValue;
    var so=new SerializedObject(d); so.FindProperty("roofBounds").boundsValue=room; so.ApplyModifiedPropertiesWithoutUndo();
    Undo.RecordObject(d.transform,"place"); Undo.RecordObject(d,"place");
    Random.InitState(1000+total);
    bool ok=d.PlaceOnRandomRoofPoint(); if(ok) placed++;
    EditorUtility.SetDirty(d); EditorUtility.SetDirty(d.transform); EditorUtility.SetDirty(d.GetComponent<BoxCollider>());
    sb.AppendLine($"{d.name}: zone {zone} room {room.center:F0}/{room.size:F0} -> {(ok?$"placed at {d.transform.position:F0}, drop {d.FloorDistance:0.0} m":"NO VALID ROOF")}");
  }
  var s=UnityEngine.SceneManagement.SceneManager.GetActiveScene(); EditorSceneManager.MarkSceneDirty(s); bool saved=EditorSceneManager.SaveScene(s);
  sb.AppendLine($"placed {placed}/{total}; scene saved={saved}"); return sb.ToString(); } }
