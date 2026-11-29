using System.Collections.Generic; using System.Linq; using UnityEngine; using GarMonkz.Mining;
public static class Cleanup {
  static bool InBox(Vector3 c, Quaternion r, Vector3 h, Vector3 p){ var l=Quaternion.Inverse(r)*(p-c); return Mathf.Abs(l.x)<h.x&&Mathf.Abs(l.y)<h.y&&Mathf.Abs(l.z)<h.z; }
  public static string Run(){
    var boxes=new List<(Vector3 c,Quaternion r,Vector3 h)>();
    // hall interior above the floor
    boxes.Add((new Vector3(8.125f,1.06f+0.06f,1.45f),Quaternion.identity,new Vector3(2.1f,1.88f,3.83f)));
    // station chambers above their floors (same maths as BuildShafts)
    foreach(var z in Object.FindObjectsByType<CaveZipline>(FindObjectsSortMode.None)){
      var land=z.transform.Cast<Transform>().First(t=>t.name.StartsWith("Landing"));
      var slab=land.Find("Ledge Slab"); var rot=slab.rotation; var n=rot*Vector3.forward; var lc=slab.position+Vector3.up*0.25f;
      float T=land.Find("Connector Tunnel/Floor").localScale.z; var doorOuter=lc-n*(T+1.6f);
      float n0=T<1.5f?0f:T-0.1f, n1=T+3.2f+0.2f;
      boxes.Add((doorOuter+n*((n0+n1)*0.5f)+Vector3.up*(2.15f+0.1f), rot, new Vector3(1.78f,2.05f,(n1-n0)*0.5f-0.02f)));
    }
    int removed=0;
    foreach(var tube in GameObject.Find("Zipline Network/Lift Shafts").GetComponentsInChildren<Transform>().Where(t=>t.name=="Dirt Tube").ToArray())
      foreach(Transform ch in tube.Cast<Transform>().ToArray()){
        if(!ch.name.StartsWith("Dirt Chunk")) continue;
        var half=ch.localScale*0.5f; bool hit=false;
        for(int i=0;i<9&&!hit;i++){ var o=i==0?Vector3.zero:new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1); var p=ch.position+ch.rotation*Vector3.Scale(o,half*0.85f);
          foreach(var b in boxes) if(InBox(b.c,b.r,b.h,p)){ hit=true; break; } }
        if(hit){ Object.DestroyImmediate(ch.gameObject); removed++; }
      }
    Physics.SyncTransforms();
    return "removed "+removed+" tube chunks poking into the hall / station chambers";
  }
}
