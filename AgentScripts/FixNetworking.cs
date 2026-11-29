using System.Linq; using System.Text; using UnityEngine; using UnityEditor; using UnityEditor.SceneManagement; using Fusion;
/// Remote-avatar smoothing (NetworkTransform flags on the player prefab) + public-matchmaking scene setup. Run Build(), then Save().
public static class FixNetworking {
  const string PrefabPath="Assets/Prefabs/Network/NetworkPlayerPrefab.prefab";
  public static string Build(){
    var sb=new StringBuilder();
    var root=PrefabUtility.LoadPrefabContents(PrefabPath);
    var no=root.GetComponent<NetworkObject>(); no.EnableInterpolation=true;
    foreach(var name in new[]{"Head","Left Hand","Right Hand"}){
      var nt=root.transform.Find(name).GetComponent<NetworkTransform>();
      // the owner's rig moves in Update (Gorilla locomotion) and is copied every tick + frame: Fusion's own
      // state-authority interpolation would overwrite that copy with an older pose, which is then what gets sent
      nt.ConfigFlags |= NetworkTransform.NetworkTransformFlags.DisableSharedModeInterpolation;
      nt.SyncScale=false; nt.SyncParent=false;
      sb.AppendLine($"{name}: flags={nt.ConfigFlags} local={nt.transform.localPosition}");
    }
    sb.AppendLine($"root at {root.transform.position} / {root.transform.rotation.eulerAngles} (spawned at origin, never moves: children sync world poses)");
    PrefabUtility.SaveAsPrefabAsset(root,PrefabPath); PrefabUtility.UnloadPrefabContents(root);
    var fcm=Object.FindFirstObjectByType<GarMonkz.Networking.FusionConnectionManager>(FindObjectsInactive.Include);
    var so=new SerializedObject(fcm); so.FindProperty("sessionName").stringValue=""; so.ApplyModifiedProperties();
    EditorSceneManager.MarkSceneDirty(fcm.gameObject.scene);
    sb.AppendLine("scene manager sessionName='"+so.FindProperty("sessionName").stringValue+"' (public matchmaking)");
    return sb.ToString();
  }
  public static string Save(){ AssetDatabase.SaveAssets(); var s=UnityEngine.SceneManagement.SceneManager.GetActiveScene(); return "saved "+s.path+" "+EditorSceneManager.SaveScene(s); }
}
