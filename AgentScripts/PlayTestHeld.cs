using System.Linq; using System.Threading.Tasks; using UnityEngine; using GarMonkz.Mining;
public static class PlayTestHeld { public static async Task<string> Run(){
  var pl=GorillaLocomotion.Player.Instance; int mask=pl.locomotionEnabledLayers.value;
  var hand=Object.FindObjectsByType<GorillaHand>(FindObjectsSortMode.None).First(h=>h.IsRightHand);
  var chunk=Object.FindFirstObjectByType<OreChunk>();
  GameObject made=null;
  if(chunk==null){ var g=GameObject.CreatePrimitive(PrimitiveType.Cube); g.transform.localScale=Vector3.one*0.15f; g.transform.position=hand.transform.position; g.AddComponent<Rigidbody>(); made=g; chunk=g.AddComponent<OreChunk>(); }
  var cols=chunk.GetComponentsInChildren<Collider>(); string before=string.Join(",",cols.Select(c=>LayerMask.LayerToName(c.gameObject.layer)));
  chunk.Grab(hand); await Task.Yield();
  bool heldClimbable=cols.Any(c=>(mask&(1<<c.gameObject.layer))!=0); string during=string.Join(",",cols.Select(c=>LayerMask.LayerToName(c.gameObject.layer)));
  chunk.Release(Vector3.zero); string after=string.Join(",",cols.Select(c=>LayerMask.LayerToName(c.gameObject.layer)));
  if(made) Object.Destroy(made);
  return $"{(!heldClimbable && before==after?"PASS":"FAIL")} ore chunk layers before={before} held={during} after={after}"; } }
