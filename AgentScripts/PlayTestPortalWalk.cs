using System.Linq; using System.Text; using System.Threading.Tasks; using UnityEngine; using GarMonkz.Overworld;
public static class PlayTestPortalWalk { static async Task Secs(float s){ float e=Time.realtimeSinceStartup+s; while(Time.realtimeSinceStartup<e) await Task.Yield(); }
  public static async Task<string> Run(){
    var sb=new StringBuilder(); var hp=GarMonkz.Survival.PlayerHealth.Local; var head=GorillaLocomotion.Player.Instance.headCollider.transform;
    foreach(var name in new[]{"Portal - COSMETICS","Return Portal - OVERWORLD PILLAR"}){
      var p=Object.FindObjectsByType<OverworldPortal>(FindObjectsSortMode.None).First(x=>x.transform.parent.name==name);
      var col=p.GetComponent<Collider>(); await Secs(3.5f); // portal cooldown from the previous hop
      hp.TeleportTo(col.bounds.center + Vector3.down*0.2f); await Secs(1.2f); // walk into the trigger
      bool arrived=(head.position-p.Destination.position).magnitude<4f;
      sb.AppendLine((arrived?"PASS ":"FAIL ")+$"walking into '{name}' (layer {LayerMask.LayerToName(p.gameObject.layer)}) took you to {p.Destination.name} ({(head.position-p.Destination.position).magnitude:0.0} m away)");
    }
    return sb.ToString(); } }
