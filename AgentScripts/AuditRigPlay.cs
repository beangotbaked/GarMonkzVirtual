using System.Linq; using System.Text; using UnityEngine;
public static class AuditRigPlay {
  static string Path(Transform t){ var s=t.name; while(t.parent!=null){ t=t.parent; s=t.name+"/"+s; } return s; }
  public static string Run(){
    var sb=new StringBuilder();
    var pl=GorillaLocomotion.Player.Instance; if(pl==null) return "no player (not in play mode?)";
    int mask=pl.locomotionEnabledLayers.value; var head=pl.headCollider.transform.position;
    sb.AppendLine("playing="+Application.isPlaying+" head="+head);
    foreach(var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)){
      if(c.isTrigger||!c.enabled) continue;
      if((mask&(1<<c.gameObject.layer))==0) continue;
      bool underRig=c.transform.IsChildOf(pl.transform.root);
      bool near=Vector3.Distance(c.ClosestPoint(head),head)<1.6f;
      bool follows=c.GetComponentInParent<GarMonkz.Mining.GorillaHand>()!=null||c.GetComponentInParent<GarMonkz.Mining.PickaxeVisual>()!=null;
      if(underRig||follows) sb.AppendLine($"  {(underRig?"[RIG]":"")}{(follows?"[HAND]":"")}{(near?"[NEAR]":"")} {c.GetType().Name} layer={LayerMask.LayerToName(c.gameObject.layer)} {Path(c.transform)}");
    }
    foreach(var pv in Object.FindObjectsByType<GarMonkz.Mining.PickaxeVisual>(FindObjectsInactive.Include,FindObjectsSortMode.None)){
      sb.AppendLine("PICKAXE "+Path(pv.transform));
      foreach(var c in pv.GetComponentsInChildren<Collider>(true)) sb.AppendLine($"   col {c.GetType().Name} trig={c.isTrigger} layer={LayerMask.LayerToName(c.gameObject.layer)} {c.name}");
    }
    var rb=pl.GetComponent<Rigidbody>(); sb.AppendLine($"RB interp={rb.interpolation} cd={rb.collisionDetectionMode}");
    return sb.ToString();
  }
}
