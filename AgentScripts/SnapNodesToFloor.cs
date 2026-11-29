using System.Linq; using System.Text; using UnityEngine; using UnityEditor; using UnityEditor.SceneManagement; using GarMonkz.Mining;
public static class SnapNodesToFloor { public static string Run(){
  var sb=new StringBuilder(); Physics.SyncTransforms(); int moved=0;
  foreach(var n in Object.FindObjectsByType<OreNode>(FindObjectsInactive.Include,FindObjectsSortMode.None).OrderBy(n=>n.name)){
    var own=n.GetComponentsInChildren<Collider>(true);
    var hits=Physics.RaycastAll(n.transform.position+Vector3.up*1.5f,Vector3.down,4f,1,QueryTriggerInteraction.Ignore).Where(h=>!own.Contains(h.collider)).OrderBy(h=>h.distance).ToArray();
    if(hits.Length==0) continue; float off=n.transform.position.y-hits[0].point.y;
    if(off>=-0.1f&&off<=0.1f) continue;
    Undo.RecordObject(n.transform,"snap node"); var p=n.transform.position; p.y=hits[0].point.y-0.04f; n.transform.position=p; EditorUtility.SetDirty(n.transform); moved++;
    sb.AppendLine($"{n.name}: {(off>0?"was floating":"was buried")} {Mathf.Abs(off):0.00} m -> now on '{hits[0].collider.name}'");
  }
  EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
  var s=UnityEngine.SceneManagement.SceneManager.GetActiveScene(); bool saved=EditorSceneManager.SaveScene(s);
  sb.AppendLine($"moved {moved} nodes; scene saved={saved}"); return sb.ToString(); } }
