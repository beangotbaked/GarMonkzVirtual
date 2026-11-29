using UnityEngine; using UnityEditor; using UnityEditor.SceneManagement;
public static class FixChute {
  public static string Run(){
    const string path="Assets/Materials/Forge/Chute Slick.physicMaterial";
    var pm=AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
    if(pm==null){ pm=new PhysicsMaterial("Chute Slick"){ dynamicFriction=0.02f, staticFriction=0.02f, frictionCombine=PhysicsMaterialCombine.Minimum, bounciness=0f }; AssetDatabase.CreateAsset(pm,path); }
    var chute=GameObject.Find("Mining Shop/Geode Crusher & Forge/Body/Output Chute").transform;
    chute.localRotation=Quaternion.Euler(0,0,38);
    foreach(var c in chute.GetComponentsInChildren<Collider>()) c.sharedMaterial=pm;
    var sm=Object.FindFirstObjectByType<GarMonkz.Mining.GeodeSmelter>(); var so=new SerializedObject(sm); so.FindProperty("chuteVelocity").vector3Value=new Vector3(-1.1f,-0.5f,0f); so.ApplyModifiedPropertiesWithoutUndo();
    AssetDatabase.SaveAssets(); var sc=UnityEngine.SceneManagement.SceneManager.GetActiveScene(); EditorSceneManager.MarkSceneDirty(sc);
    return "saved "+EditorSceneManager.SaveScene(sc);
  }
}
