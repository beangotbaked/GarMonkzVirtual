using System.Text; using UnityEngine; using UnityEditor; using UnityEditor.SceneManagement;
/// Tunes the Gorilla Rig's Player + Rigidbody and assigns a frictionless body material. Run Build(), then Save().
public static class FixLocomotion {
  const string MatPath="Assets/Materials/Physics/Gorilla Body Frictionless.physicMaterial";
  public static string Build(){
    var sb=new StringBuilder();
    if(!AssetDatabase.IsValidFolder("Assets/Materials/Physics")) AssetDatabase.CreateFolder("Assets/Materials","Physics");
    var mat=AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(MatPath);
    if(mat==null){ mat=new PhysicsMaterial("Gorilla Body Frictionless"); AssetDatabase.CreateAsset(mat,MatPath); }
    mat.dynamicFriction=0; mat.staticFriction=0; mat.bounciness=0; mat.frictionCombine=PhysicsMaterialCombine.Minimum; mat.bounceCombine=PhysicsMaterialCombine.Minimum;
    EditorUtility.SetDirty(mat); AssetDatabase.SaveAssets();
    var pl=Object.FindFirstObjectByType<GorillaLocomotion.Player>(FindObjectsInactive.Include);
    Undo.RecordObject(pl,"Tune locomotion");
    pl.velocityHistorySize=4; pl.velocityLimit=0.3f; pl.maxJumpSpeed=7f; pl.jumpMultiplier=1.2f;
    pl.unStickDistance=1f; pl.maxArmLength=1.5f; pl.minimumRaycastDistance=0.05f; pl.defaultSlideFactor=0.03f; pl.defaultPrecision=0.995f;
    pl.bodyPhysicsMaterial=mat; pl.removeIntoSurfaceVelocity=true;
    pl.locomotionEnabledLayers=1<<0; // Default only: player layers (Ignore Raycast, LocalAvatar, hands, UI) excluded
    EditorUtility.SetDirty(pl);
    foreach(var c in new Collider[]{pl.headCollider,pl.bodyCollider}){ Undo.RecordObject(c,"mat"); c.sharedMaterial=mat; EditorUtility.SetDirty(c); }
    var rb=pl.GetComponent<Rigidbody>(); Undo.RecordObject(rb,"rb");
    rb.interpolation=RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic; rb.constraints=RigidbodyConstraints.FreezeRotation;
    EditorUtility.SetDirty(rb);
    EditorSceneManager.MarkSceneDirty(pl.gameObject.scene);
    sb.AppendLine($"velHist={pl.velocityHistorySize} velLimit={pl.velocityLimit} maxJump={pl.maxJumpSpeed} jumpMul={pl.jumpMultiplier} mask={pl.locomotionEnabledLayers.value} rb={rb.interpolation}/{rb.collisionDetectionMode} mat={AssetDatabase.GetAssetPath(pl.headCollider.sharedMaterial)}");
    return sb.ToString();
  }
  public static string Save(){ var s=UnityEngine.SceneManagement.SceneManager.GetActiveScene(); bool ok=EditorSceneManager.SaveScene(s); return "saved "+s.path+" "+ok; }
}
