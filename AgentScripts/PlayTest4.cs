using System.Linq; using System.Text; using System.Threading.Tasks; using GarMonkz.Mining; using UnityEditor; using UnityEngine;
public static class PlayTest4 {
  static async Task Seconds(float s){ float e=Time.realtimeSinceStartup+s; while(Time.realtimeSinceStartup<e) await Task.Yield(); }
  public static async Task<string> Run(){
    var sm=Object.FindFirstObjectByType<GeodeSmelter>(); var hop=sm.transform.TransformPoint(new Vector3(0,1.35f,0));
    for(int i=0;i<4;i++) Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(i%2==0?"Assets/Prefabs/Mining/Ore Chunk.prefab":"Assets/Prefabs/Mining/Glowing Crystal Chunk.prefab"), hop+Random.insideUnitSphere*0.05f, Random.rotation);
    float t0=Time.time; while(Time.time-t0<14f && (sm.IsBusy || sm.TotalRefined==0)) await Task.Yield(); await Seconds(1.5f);
    var tray=GameObject.Find("Mining Shop/Geode Crusher & Forge/Body/Output Tray/Tray Floor").GetComponent<Collider>().bounds;
    var outs=Object.FindObjectsByType<OreChunk>(FindObjectsSortMode.None).Where(c=>ChunkInfo.IsRefined(c.Type)).ToArray();
    var sb=new StringBuilder($"refined {sm.TotalRefined}; outputs: ");
    foreach(var c in outs){ var p=c.transform.position; bool inTray=p.x>tray.min.x-0.05f&&p.x<tray.max.x+0.05f&&p.z>tray.min.z-0.05f&&p.z<tray.max.z+0.05f&&p.y<tray.max.y+0.15f; sb.Append(ChunkInfo.DisplayName(c.Type)+"@"+p.ToString("0.00")+(inTray?" [tray] ":" [NOT in tray] ")); }
    return sb.ToString();
  }
}
