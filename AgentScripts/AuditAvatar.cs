using System.Linq; using System.Text; using UnityEngine;
public static class AuditAvatar {
  public static string Run(){
    var sb=new StringBuilder(); var pl=GorillaLocomotion.Player.Instance; int mask=pl.locomotionEnabledLayers.value;
    foreach(var go in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t=>t.parent==null&&(t.name.Contains("NetworkPlayer")||t.name.Contains("Avatar")||t.name.Contains("Gorilla")))){
      sb.AppendLine("ROOT "+go.name);
      foreach(var c in go.GetComponentsInChildren<Collider>(true)) sb.AppendLine($"  {(((mask&(1<<c.gameObject.layer))!=0 && !c.isTrigger)?"**SOLID-IN-MASK** ":"")}{c.GetType().Name} trig={c.isTrigger} en={c.enabled} layer={LayerMask.LayerToName(c.gameObject.layer)} {c.name} parent={(c.transform.parent?c.transform.parent.name:"-")}");
    }
    // anything held right now / any grabbable
    foreach(var g in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).Where(m=>m is GarMonkz.Mining.IHandGrabbable).Take(30))
      sb.AppendLine("GRABBABLE "+g.GetType().Name+" "+g.name+" layers="+string.Join(",",g.GetComponentsInChildren<Collider>(true).Select(c=>LayerMask.LayerToName(c.gameObject.layer)+(c.isTrigger?"(t)":""))));
    return sb.ToString();
  }
}
