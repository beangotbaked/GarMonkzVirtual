using System.Linq; using System.Text; using UnityEngine; using UnityEditor; using UnityEditor.XR.Management; using UnityEngine.XR.Management; using UnityEngine.XR.OpenXR;
public static class AuditXR {
  public static string Run(){
    var sb=new StringBuilder();
    sb.AppendLine("active target="+EditorUserBuildSettings.activeBuildTarget+" group="+EditorUserBuildSettings.selectedBuildTargetGroup);
    foreach(var g in new[]{BuildTargetGroup.Standalone, BuildTargetGroup.Android}){
      var s=XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(g);
      sb.AppendLine($"[{g}] xr settings={(s!=null)} initOnStart={(s!=null?s.InitManagerOnStart:false)} loaders="+(s?.Manager==null?"none":string.Join(",",s.Manager.activeLoaders.Select(l=>l.GetType().Name))));
      var oxr=OpenXRSettings.GetSettingsForBuildTargetGroup(g);
      if(oxr!=null){ sb.AppendLine("   features ON: "+string.Join(", ",oxr.GetFeatures().Where(f=>f.enabled).Select(f=>f.name))); sb.AppendLine("   render mode="+oxr.renderMode+" depth="+oxr.depthSubmissionMode); }
    }
    sb.AppendLine("android minSdk="+PlayerSettings.Android.minSdkVersion+" target="+PlayerSettings.Android.targetSdkVersion+" backend="+PlayerSettings.GetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android)+" arch="+PlayerSettings.Android.targetArchitectures+" gfx="+string.Join(",",PlayerSettings.GetGraphicsAPIs(BuildTarget.Android))+" autoGfx="+PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android));
    sb.AppendLine("texcomp="+EditorUserBuildSettings.androidBuildSubtarget+" colorspace="+PlayerSettings.colorSpace+" appId="+PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android)+" product="+PlayerSettings.productName+" company="+PlayerSettings.companyName+" version="+PlayerSettings.bundleVersion+" code="+PlayerSettings.Android.bundleVersionCode);
    sb.AppendLine("scenes in build: "+string.Join(" | ",EditorBuildSettings.scenes.Select(s=>s.path+(s.enabled?"":"(off)"))));
    sb.AppendLine("quality levels: "+string.Join(",",QualitySettings.names)+" ; android default level? "+string.Join(",",typeof(QualitySettings).GetMethods().Where(m=>m.Name.Contains("PerPlatform")).Select(m=>m.Name)));
    return sb.ToString();
  }
}
