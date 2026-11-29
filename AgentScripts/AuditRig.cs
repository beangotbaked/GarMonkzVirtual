using System.Linq; using System.Text; using UnityEngine; using UnityEditor;
public static class AuditRig {
  static string Path(Transform t){ var s=t.name; while(t.parent!=null){ t=t.parent; s=t.name+"/"+s; } return s; }
  static string Layers(int mask){ var sb=new StringBuilder(); for(int i=0;i<32;i++) if((mask&(1<<i))!=0) sb.Append(i+":"+LayerMask.LayerToName(i)+" "); return sb.ToString(); }
  public static string Run(){
    var sb=new StringBuilder();
    sb.AppendLine("scene="+UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
    for(int i=0;i<32;i++){ var n=LayerMask.LayerToName(i); if(!string.IsNullOrEmpty(n)) sb.Append(i+"="+n+" "); }
    sb.AppendLine();
    var p=Object.FindObjectsByType<GorillaLocomotion.Player>(FindObjectsInactive.Include,FindObjectsSortMode.None);
    foreach(var pl in p){
      sb.AppendLine("PLAYER "+Path(pl.transform)+" layer="+LayerMask.LayerToName(pl.gameObject.layer));
      sb.AppendLine($" velHist={pl.velocityHistorySize} maxArm={pl.maxArmLength} unstick={pl.unStickDistance} velLimit={pl.velocityLimit} maxJump={pl.maxJumpSpeed} jumpMul={pl.jumpMultiplier} minRay={pl.minimumRaycastDistance} slide={pl.defaultSlideFactor} prec={pl.defaultPrecision}");
      sb.AppendLine(" offsets L="+pl.leftHandOffset+" R="+pl.rightHandOffset);
      sb.AppendLine(" locoLayers="+Layers(pl.locomotionEnabledLayers.value));
      sb.AppendLine(" head="+(pl.headCollider?Path(pl.headCollider.transform):"null")+" body="+(pl.bodyCollider?Path(pl.bodyCollider.transform):"null"));
      sb.AppendLine(" LHT="+(pl.leftHandTransform?Path(pl.leftHandTransform):"null")+" RHT="+(pl.rightHandTransform?Path(pl.rightHandTransform):"null"));
      sb.AppendLine(" LHF="+(pl.leftHandFollower?Path(pl.leftHandFollower):"null")+" RHF="+(pl.rightHandFollower?Path(pl.rightHandFollower):"null"));
      foreach(var t in new[]{pl.leftHandTransform,pl.rightHandTransform}) if(t){ sb.AppendLine("  comps on "+t.name+": "+string.Join(",",t.GetComponents<Component>().Select(c=>c==null?"MISSING":c.GetType().Name))); }
      var rb=pl.GetComponent<Rigidbody>();
      if(rb) sb.AppendLine($" RB mass={rb.mass} drag={rb.linearDamping} ang={rb.angularDamping} grav={rb.useGravity} kin={rb.isKinematic} interp={rb.interpolation} cd={rb.collisionDetectionMode} constraints={rb.constraints}");
      var root=pl.transform.root;
      sb.AppendLine(" ROOT "+root.name);
      foreach(var c in root.GetComponentsInChildren<Collider>(true)){
        int l=c.gameObject.layer; bool inMask=(pl.locomotionEnabledLayers.value&(1<<l))!=0;
        sb.AppendLine($"  col {(inMask?"**IN-MASK**":"")} {c.GetType().Name} trig={c.isTrigger} en={c.enabled} layer={l}:{LayerMask.LayerToName(l)} {Path(c.transform)}");
      }
    }
    // other colliders likely carried by the player that live outside the rig root
    foreach(var n in new[]{"Pickaxe","Backpack","Gadget","Headlamp","Watch","OMNI","Hand"}){
      foreach(var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include,FindObjectsSortMode.None).Where(c=>c.name.Contains(n)||(c.transform.parent&&c.transform.parent.name.Contains(n))).Take(40)){
        if(p.Length>0 && c.transform.IsChildOf(p[0].transform.root)) continue;
        int l=c.gameObject.layer; bool inMask=p.Length>0&&(p[0].locomotionEnabledLayers.value&(1<<l))!=0;
        sb.AppendLine($"  ext[{n}] {(inMask?"**IN-MASK**":"")} {c.GetType().Name} trig={c.isTrigger} layer={l}:{LayerMask.LayerToName(l)} {Path(c.transform)}");
      }
    }
    return sb.ToString();
  }
}
