using System.Linq; using System.Text; using UnityEngine; using UnityEditor; using UnityEngine.XR.OpenXR;
public static class AuditXR2 {
  public static string Run(){
    var sb=new StringBuilder();
    var oxr=OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
    var mq=oxr.GetFeatures().First(f=>f.GetType().Name=="MetaQuestFeature");
    var so=new SerializedObject(mq); var it=so.GetIterator(); it.NextVisible(true);
    while(it.NextVisible(false)) { sb.Append(it.name+"="); if(it.isArray && it.propertyType==SerializedPropertyType.Generic){ sb.Append("["); for(int i=0;i<it.arraySize;i++){ var e=it.GetArrayElementAtIndex(i); var ch=e.Copy(); var end=e.GetEndProperty(); ch.NextVisible(true); while(!SerializedProperty.EqualContents(ch,end)){ sb.Append(ch.name+":"+(ch.propertyType==SerializedPropertyType.Boolean?ch.boolValue.ToString():ch.propertyType==SerializedPropertyType.String?ch.stringValue:"")+" "); if(!ch.NextVisible(false)) break; } sb.Append("; ");} sb.Append("]"); } else sb.Append(it.propertyType==SerializedPropertyType.Boolean?it.boolValue.ToString():it.propertyType==SerializedPropertyType.Integer?it.intValue.ToString():it.propertyType==SerializedPropertyType.Enum?it.enumNames[it.enumValueIndex]:""); sb.AppendLine(); }
    foreach(var c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include,FindObjectsSortMode.None)) sb.AppendLine("CAM "+c.name+" parent="+(c.transform.parent?c.transform.parent.name:"-")+" enabled="+c.enabled+" active="+c.gameObject.activeInHierarchy+" tag="+c.tag);
    foreach(var l in Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include,FindObjectsSortMode.None)) sb.AppendLine("LISTENER "+l.name+" enabled="+l.enabled+" active="+l.gameObject.activeInHierarchy);
    var fcm=Object.FindFirstObjectByType<GarMonkz.Networking.FusionConnectionManager>(); var fso=new SerializedObject(fcm);
    sb.AppendLine("fusion playerPrefab="+fso.FindProperty("playerPrefab").objectReferenceValue+" director="+fso.FindProperty("eventDirectorPrefab").objectReferenceValue);
    return sb.ToString();
  }
}
