using System.Linq; using UnityEngine; using UnityEditor; using UnityEditor.SceneManagement;
public static class FixUp {
  public static string Run(){
    var s="";
    var z1=GameObject.Find("Cave Map/Zone 1 - Shallow Cave").transform;
    if (z1.Find("Wall E L")!=null){
      var mat=z1.Find("Wall E L").GetComponent<MeshRenderer>().sharedMaterial;
      var b=z1.Find("Wall E L").GetComponent<Renderer>().bounds; b.Encapsulate(z1.Find("Wall E R").GetComponent<Renderer>().bounds); b.Encapsulate(z1.Find("Wall E Above").GetComponent<Renderer>().bounds);
      foreach(var n in new[]{"Wall E L","Wall E R","Wall E Above","Wall E (sealed)"}) { var t=z1.Find(n); if(t) Object.DestroyImmediate(t.gameObject); }
      var go=GameObject.CreatePrimitive(PrimitiveType.Cube); go.name="Wall E"; go.transform.SetParent(z1,true); go.transform.position=b.center; go.transform.rotation=Quaternion.identity; go.transform.localScale=b.size; go.GetComponent<MeshRenderer>().sharedMaterial=mat; go.isStatic=true;
      s+="Zone 1 east wall merged "+b.min.ToString("0.0")+".."+b.max.ToString("0.0")+"\n";
    }
    var node=GameObject.Find("Cave Map/Zone 3 - Amethyst Geode Rift/Emerald Nodes/EmeraldClusterNode 2").transform;
    var before=node.position; node.position+=new Vector3(-1.6f,0f,0.2f); Physics.SyncTransforms();
    var col=node.GetComponentInChildren<Collider>();
    var hits=Physics.OverlapBox(col.bounds.center, col.bounds.extents*0.9f, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore).Where(c=>!c.transform.IsChildOf(node) && c.name!="Floor").Select(c=>c.name).ToArray();
    s+="Emerald node 2 moved "+before.ToString("0.0")+" -> "+node.position.ToString("0.0")+" overlaps: "+(hits.Length==0?"none":string.Join(",",hits))+"\n";
    EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
    s+="saved "+EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
    return s;
  }
}
