using System.Linq; using UnityEditor; using UnityEditor.Build.Reporting; using UnityEngine;
public static class BuildQuest {
  public static string Run(){
    System.IO.Directory.CreateDirectory("Builds");
    var opts=new BuildPlayerOptions{ scenes=EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray(), locationPathName="Builds/GarMonkz.apk", target=BuildTarget.Android, targetGroup=BuildTargetGroup.Android, options=BuildOptions.None };
    var r=BuildPipeline.BuildPlayer(opts);
    var s=r.summary;
    var errs=r.steps.SelectMany(st=>st.messages).Where(m=>m.type==LogType.Error||m.type==LogType.Exception).Select(m=>m.content).Take(8);
    return $"result={s.result} size={s.totalSize/1048576f:0.0} MB time={s.totalTime} errors={s.totalErrors} warnings={s.totalWarnings}\n"+string.Join("\n",errs);
  }
}
