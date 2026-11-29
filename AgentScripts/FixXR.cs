using UnityEditor; using UnityEditor.Build; using UnityEngine;
public static class FixXR {
  public static string Run(){
    PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
    EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
    PlayerSettings.companyName = "Monkez Shenanigans";
    PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.monkezshenanigans.garmonkz");
    PlayerSettings.Android.forceInternetPermission = true;
    AssetDatabase.SaveAssets();
    return "minSdk="+PlayerSettings.Android.minSdkVersion+" tex="+EditorUserBuildSettings.androidBuildSubtarget+" id="+PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android)+" internet="+PlayerSettings.Android.forceInternetPermission;
  }
}
