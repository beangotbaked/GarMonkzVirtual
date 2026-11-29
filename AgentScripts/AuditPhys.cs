using System.Linq; using System.Text; using UnityEngine; using UnityEngine.InputSystem.XR;
public static class AuditPhys {
  public static string Run(){
    var sb=new StringBuilder(); var pl=GorillaLocomotion.Player.Instance ?? Object.FindFirstObjectByType<GorillaLocomotion.Player>();
    foreach(var c in new Collider[]{pl.headCollider,pl.bodyCollider}) sb.AppendLine($"{c.name} mat={(c.sharedMaterial?c.sharedMaterial.name+" f="+c.sharedMaterial.dynamicFriction+"/"+c.sharedMaterial.staticFriction+" comb="+c.sharedMaterial.frictionCombine:"none")}");
    sb.AppendLine($"capsule r={pl.bodyCollider.radius} h={pl.bodyCollider.height} c={pl.bodyCollider.center} head r={pl.headCollider.radius}");
    int la=LayerMask.NameToLayer("LocalAvatar"); sb.AppendLine("LocalAvatar collides with: "+string.Join(",",Enumerable.Range(0,32).Where(i=>!string.IsNullOrEmpty(LayerMask.LayerToName(i))&&!Physics.GetIgnoreLayerCollision(la,i)).Select(LayerMask.LayerToName)));
    sb.AppendLine($"gravity={Physics.gravity} fixedDt={Time.fixedDeltaTime} autoSync={Physics.autoSyncTransforms} contactOffset={Physics.defaultContactOffset} bounceThr={Physics.bounceThreshold} sim={Physics.simulationMode}");
    foreach(var t in new[]{pl.leftHandTransform,pl.rightHandTransform}){ var d=t.GetComponent<TrackedPoseDriver>();
      sb.AppendLine($"{t.name} TPD type={d.trackingType} update={d.updateType} ignoreState={d.ignoreTrackingState} pos={(d.positionInput.action!=null?string.Join("|",d.positionInput.action.bindings.Select(b=>b.path)):"ref:"+d.positionInput.reference)} rot={(d.rotationInput.action!=null?string.Join("|",d.rotationInput.action.bindings.Select(b=>b.path)):"ref")} local={t.localPosition} parent={t.parent.name}"); }
    var cam=pl.headCollider.GetComponent<TrackedPoseDriver>(); if(cam) sb.AppendLine($"HEAD TPD update={cam.updateType}");
    var fixedOrder=new[]{typeof(GorillaLocomotion.Player),typeof(GarMonkz.Shop.PanelHandLaser),typeof(GarMonkz.Cosmetics.RoomSettingsPanel)};
    foreach(var ty in fixedOrder){ var ms=UnityEditor.MonoImporter.GetAllRuntimeMonoScripts().FirstOrDefault(m=>m.GetClass()==ty); sb.AppendLine(ty.Name+" execOrder="+(ms?UnityEditor.MonoImporter.GetExecutionOrder(ms):-999)); }
    return sb.ToString();
  }
}
