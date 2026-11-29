using System.Collections.Generic; using System.Linq; using System.Text; using UnityEngine; using UnityEditor; using GarMonkz.Mining;
public static class LeakTest {
  class Tube { public Vector3 a,d,r,u; public float len; }
  static bool InTube(Tube t, Vector3 p){ float s=Vector3.Dot(p-t.a,t.d); if(s<-0.3f||s>t.len+0.3f) return false; var q=p-(t.a+t.d*Mathf.Clamp(s,0,t.len)); return Mathf.Abs(Vector3.Dot(q,t.r))<1.1f && Mathf.Abs(Vector3.Dot(q,t.u))<1.65f; }
  static bool InBox(Vector3 c, Quaternion r, Vector3 h, Vector3 p){ var l=Quaternion.Inverse(r)*(p-c); return Mathf.Abs(l.x)<h.x&&Mathf.Abs(l.y)<h.y&&Mathf.Abs(l.z)<h.z; }
  public static string Patch(){ var sb=new StringBuilder(); for(int pass=0;pass<4;pass++){ int n=Run(true, out string rep); sb.AppendLine("pass "+pass+": patched "+n); if(n==0) break; } Run(false,out string fin); sb.Append(fin); return sb.ToString(); }
  public static string Run(){ Run(false, out string rep); return rep; }

  /// Leak test from inside the arrival hall and every station chamber (rays in all directions); optionally patches.
  public static string Rooms(){ var sb=new StringBuilder(); for(int pass=0;pass<4;pass++){ int n=RoomPass(true); sb.AppendLine("room pass "+pass+": patched "+n); if(n==0) break; } return sb.ToString(); }
  static int RoomPass(bool patch){
    Physics.SyncTransforms(); Run(false, out _); // builds nothing, just reuse Legit via a fresh call below
    var origins=new List<(Vector3 p,string name, Transform parent)>();
    var shafts=GameObject.Find("Zipline Network/Lift Shafts").transform;
    origins.Add((new Vector3(8.1f,1.0f,1.45f),"hall",shafts.Find("Arrival Hall Dirt")));
    origins.Add((new Vector3(8.1f,1.0f,-1.2f),"hall",shafts.Find("Arrival Hall Dirt")));
    origins.Add((new Vector3(8.1f,1.0f,4.2f),"hall",shafts.Find("Arrival Hall Dirt")));
    foreach(var z in Object.FindObjectsByType<CaveZipline>(FindObjectsSortMode.None)){
      var slab=z.GetComponentsInChildren<Transform>().First(x=>x.name=="Ledge Slab");
      origins.Add((slab.position+Vector3.up*1.6f,"Z"+z.Zone, shafts.Find("Lift Shaft - Zone "+z.Zone+"/Station Chamber")));
      origins.Add((slab.position+Vector3.up*3.4f,"Z"+z.Zone, shafts.Find("Lift Shaft - Zone "+z.Zone+"/Station Chamber")));
    }
    int leaks=0;
    foreach(var o in origins)
      for(int i=0;i<160;i++){
        float y=1f-2f*(i+0.5f)/160f, rad=Mathf.Sqrt(1-y*y), th=i*2.39996f; var dir=new Vector3(Mathf.Cos(th)*rad,y,Mathf.Sin(th)*rad);
        if(Physics.Raycast(o.p,dir,7f,1,QueryTriggerInteraction.Ignore)) continue;
        bool leak=false; float e=0.4f; for(;e<=7f;e+=0.2f){ var q=o.p+dir*e; if(Physics.CheckSphere(q,0.05f,1,QueryTriggerInteraction.Ignore)) break; if(!LegitPoint(q)){ leak=true; break; } }
        if(!leak) continue; leaks++;
        if(patch){ var go=GameObject.CreatePrimitive(PrimitiveType.Cube); go.name="Dirt Chunk (seam filler)"; go.transform.SetParent(o.parent,false);
          go.transform.SetPositionAndRotation(o.p+dir*(e+0.35f), Quaternion.LookRotation(dir)*Quaternion.Euler(Random.Range(-8f,8f),Random.Range(-8f,8f),0)); go.transform.localScale=new Vector3(1.5f,1.5f,0.8f);
          go.GetComponent<MeshRenderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Shaft/Dirt Loam Dark.mat"); go.isStatic=true; Physics.SyncTransforms(); }
      }
    return leaks;
  }
  static System.Func<Vector3,bool> legitFn;
  static bool LegitPoint(Vector3 p)=>legitFn!=null && legitFn(p);
  static int Run(bool patch, out string report){
    Physics.SyncTransforms(); var sb=new StringBuilder();
    var tubes=new List<Tube>(); var boxes=new List<(Vector3,Quaternion,Vector3)>();
    var zips=Object.FindObjectsByType<CaveZipline>(FindObjectsSortMode.None).OrderBy(q=>q.Zone).ToArray();
    foreach(var z in zips){ var a=z.transform.Find("Start Anchor (Zone)").position; var b=z.transform.Find("End Anchor (Hub)").position; var t=new Tube(); t.d=(b-a).normalized; t.len=(b-a).magnitude; t.r=Vector3.Cross(Vector3.up,t.d).normalized; t.u=Vector3.Cross(t.d,t.r); t.a=a-t.u*0.9f; tubes.Add(t);
      var slab=z.GetComponentsInChildren<Transform>().First(x=>x.name=="Ledge Slab"); boxes.Add((slab.position+Vector3.up*2.4f, slab.rotation, new Vector3(1.9f,2.2f,2.6f))); }
    boxes.Add((new Vector3(8.125f,1.06f,1.45f),Quaternion.identity,new Vector3(2.2f,2.0f,3.9f)));
    var pp=Object.FindFirstObjectByType<PlayerProgress>(); var zb=new SerializedObject(pp).FindProperty("zoneBounds");
    for(int i=0;i<zb.arraySize;i++){ var bb=zb.GetArrayElementAtIndex(i).boundsValue; boxes.Add((bb.center,Quaternion.identity,bb.extents+Vector3.one*0.5f)); }
    boxes.Add((new Vector3(1.6f,0.87f,1.6f),Quaternion.identity,new Vector3(4.4f,2.2f,4.4f)));
    foreach(Transform t in GameObject.Find("Cave Map").transform) if(t.name.StartsWith("Tunnel")){ var rs=t.GetComponentsInChildren<Renderer>(); var bb=rs[0].bounds; foreach(var r in rs) bb.Encapsulate(r.bounds); boxes.Add((bb.center,Quaternion.identity,bb.extents)); }
    foreach(var ct in GameObject.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(x=>x.name=="Connector Tunnel")){ var rs=ct.GetComponentsInChildren<Renderer>(); if(rs.Length==0) continue; var bb=rs[0].bounds; foreach(var r in rs) bb.Encapsulate(r.bounds); boxes.Add((bb.center,Quaternion.identity,bb.extents+Vector3.one*0.3f)); }
    bool Legit(Vector3 p)=> tubes.Any(t=>InTube(t,p)) || boxes.Any(b=>InBox(b.Item1,b.Item2,b.Item3,p));
    legitFn=Legit;
    int total=0, real=0; var pts=new List<string>();
    for(int zi=0; zi<zips.Length; zi++){ var t=tubes[zi]; int zr=0;
      for(float s=0.5f; s<t.len-0.5f; s+=0.5f){ var c=t.a+t.d*s;
        for(int k=0;k<16;k++){ float ang=k*Mathf.PI*2/16; var dir=(t.r*Mathf.Cos(ang)+t.u*Mathf.Sin(ang)).normalized; total++;
          if(Physics.Raycast(c,dir,4.5f,1,QueryTriggerInteraction.Ignore)) continue;
          // walk along the ray: every point must stay inside some interior until it hits something
          bool leak=false; for(float e=0.5f;e<=4.5f;e+=0.25f){ var p=c+dir*e; if(Physics.CheckSphere(p,0.05f,1,QueryTriggerInteraction.Ignore)) break; if(!Legit(p)){ leak=true; break; } }
          if(leak){ zr++; real++; if(pts.Count<15) pts.Add($"Z{zips[zi].Zone} s={s:0.0} from {c.ToString("0.0")} dir {dir.ToString("0.00")}");
            if(patch){ float e=0.5f; while(e<4.5f && Legit(c+dir*e)) e+=0.1f; var at=c+dir*(e+0.3f);
              var parent=GameObject.Find("Zipline Network/Lift Shafts").transform.Find("Lift Shaft - Zone "+zips[zi].Zone+"/Dirt Tube");
              var go=GameObject.CreatePrimitive(PrimitiveType.Cube); go.name="Dirt Chunk (seam filler)"; go.transform.SetParent(parent,false);
              go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(dir, t.d)*Quaternion.Euler(Random.Range(-8f,8f),Random.Range(-8f,8f),Random.Range(-8f,8f)));
              go.transform.localScale=new Vector3(1.5f,1.5f,0.8f); go.GetComponent<MeshRenderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Shaft/Dirt Loam Dark.mat"); go.isStatic=true; Physics.SyncTransforms(); }
          }
        } }
      sb.AppendLine($"Zone {zips[zi].Zone}: {zr} real leaks");
    }
    sb.AppendLine($"TOTAL real leaks {real}/{total}"); foreach(var p in pts) sb.AppendLine("  "+p);
    report=sb.ToString(); return real;
  }
}
