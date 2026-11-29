using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Mining;
using GarMonkz.Shop;
using UnityEditor;
using UnityEngine;

/// Play Mode: lift carriage rides the single cable glued to the car; backpack lid + shrink + release-to-store;
/// drone trails / presents and faces you with its front button. Restores the save state afterwards.
public static class PlayTestCarriage
{
    const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;
    static async Task Frames(int n) { for (int i = 0; i < n; i++) { int f = Time.frameCount; while (Time.frameCount == f) await Task.Yield(); } }
    static async Task Secs(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string w) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + w); }

    static void Snap(string file, Vector3 from, Vector3 at, float fov)
    {
        var main = Camera.main; var go = new GameObject("Snap Cam"); var cam = go.AddComponent<Camera>(); cam.cullingMask = main.cullingMask; cam.fieldOfView = fov; cam.nearClipPlane = 0.02f; cam.farClipPlane = 200f;
        cam.clearFlags = main.clearFlags; cam.backgroundColor = main.backgroundColor;
        go.transform.position = from; go.transform.LookAt(at);
        var rt = new RenderTexture(960, 540, 24); cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
        var tex = new Texture2D(960, 540, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply(); RenderTexture.active = null;
        System.IO.File.WriteAllBytes("Screenshots/" + file, tex.EncodeToPNG()); cam.targetTexture = null; Object.Destroy(rt); Object.Destroy(tex); Object.Destroy(go);
    }

    static float DistToPolyline(Vector3 p, Vector3[] q)
    {
        float best = float.MaxValue;
        for (int i = 1; i < q.Length; i++) { var a = q[i - 1]; var ab = q[i] - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)); best = Mathf.Min(best, Vector3.Distance(p, a + ab * t)); }
        return best;
    }

    public static async Task<string> Run()
    {
        sb = new StringBuilder(); ok = true;
        var pl = GorillaLocomotion.Player.Instance; var hp = GarMonkz.Survival.PlayerHealth.Local;
        var e = PlayerEconomyManager.Instance;
        var storedField = typeof(PlayerEconomyManager).GetField("stored", NP);
        var savedStored = ((int[])storedField.GetValue(e)).ToArray(); int savedLevel = e.BackpackLevel; int savedMoney = e.Money;
        var drone = CompanionDrone.Instance;
        var droneStoredField = typeof(CompanionDrone).GetField("stored", NP);
        var savedDrone = ((int[])droneStoredField.GetValue(drone)).ToArray();
        try
        {
            // ================================================================ lift
            var el = Object.FindFirstObjectByType<ShaftElevator>(); var lc = Object.FindFirstObjectByType<LiftCable>();
            Check(GameObject.Find("Zipline Network/Lift System/Lift Shaft (dirt)").transform.Cast<Transform>().All(t => t.name != "Guide Rail"), "old loose guide-rail bars are gone");
            var q = LiftCable.BuildCable(el.PathPoints, 1.38f, 1.0f, out _);
            var carriage = (Transform)typeof(LiftCable).GetField("carriage", NP).GetValue(lc);
            var strut = (Transform)typeof(LiftCable).GetField("strut", NP).GetValue(lc);
            var foot = (Transform)typeof(LiftCable).GetField("strutFoot", NP).GetValue(lc);
            var floors = (System.Array)typeof(ShaftElevator).GetField("floors", NP).GetValue(el);
            var btn = (PhysicalButton)floors.GetValue(4).GetType().GetField("callButton").GetValue(floors.GetValue(4));
            btn.Press();
            float maxOff = 0f, maxGap = 0f, maxFoot = 0f; int frames = 0; bool shotH = false, shotV = false;
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 60f && (el.Moving || frames < 30))
            {
                await Frames(1); frames++;
                maxOff = Mathf.Max(maxOff, DistToPolyline(carriage.position, q));
                var hanger = carriage.TransformPoint(0f, -0.11f, 0f);
                var top = strut.position + strut.up * strut.localScale.y;
                if (strut.gameObject.activeSelf) maxGap = Mathf.Max(maxGap, Vector3.Distance(top, hanger));
                var lp = el.Car.InverseTransformPoint(foot.position);
                maxFoot = Mathf.Max(maxFoot, Mathf.Max(Mathf.Abs(lp.x) - 0.8f, Mathf.Abs(lp.y) - 1.2f, Mathf.Abs(lp.z) - 0.8f, 0f));
                // shoot one level run and one vertical drop while moving
                float s = el.CarDistance;
                var ahead = el.PositionAt(s + 0.5f) - el.PositionAt(s);
                bool vertical = Mathf.Abs(ahead.normalized.y) > 0.95f;
                var aheadFar = el.PositionAt(s + 4f) - el.PositionAt(s);
                if (el.Moving && !shotH && !vertical && s > 20f && Mathf.Abs(aheadFar.normalized.y) < 0.1f && aheadFar.magnitude > 3.9f)
                {
                    // from ahead of the car, near the ceiling, looking back at its roof: cable, carriage, strut
                    var camAt = el.PositionAt(s + 3.2f);
                    Snap("lift_level_run.png", camAt + Vector3.up * 1.0f, carriage.position + Vector3.down * 0.15f, 70f); shotH = true;
                }
                var above = el.PositionAt(Mathf.Max(0f, s - 3f)) - el.Car.position;
                if (el.Moving && !shotV && vertical && above.normalized.y > 0.95f && above.magnitude > 2.9f)
                {
                    // inside the drop, above the car, looking down at the carriage on the wall cable
                    Snap("lift_vertical_drop.png", el.Car.position + Vector3.up * 2.6f, carriage.position + Vector3.down * 0.4f, 80f); shotV = true;
                }
            }
            Check(frames > 60, $"lift car travelled for {frames} frames (to {el.AtFloor})");
            Check(maxOff < 0.01f, $"carriage stays ON the single cable the whole way (max {maxOff * 1000f:0.0} mm off)");
            Check(maxGap < 0.035f && maxFoot < 0.01f, $"strut joins carriage hanger to the cage every frame (strut end within {maxGap * 1000f:0.0} mm of the hanger - it tucks 30 mm into the block by design; foot {maxFoot * 1000f:0.0} mm off the cage)");

            // ================================================================ backpack
            var shop = Object.FindObjectsByType<TechShopPanel>(FindObjectsSortMode.None).First(x => x.transform.parent != null && x.transform.parent.name == "Upgrade Machine");
            var sc = shop.GetComponentInChildren<Canvas>().transform; var front = sc.position - sc.forward * 1.6f; front.y = (GameObject.Find("Mining Shop").transform.position.y + 0.02f) + 0.9f;
            hp.TeleportTo(front); await Secs(1.2f);
            typeof(PlayerEconomyManager).GetProperty("BackpackLevel").GetSetMethod(true).Invoke(e, new object[] { 1 });
            storedField.SetValue(e, new int[savedStored.Length]);
            typeof(PlayerEconomyManager).GetMethod("SaveAndNotify", NP).Invoke(e, null);
            // park the (saved-game) drone so it isn't in the hand's path while the bag is tested on its own
            var stateProp = typeof(CompanionDrone).GetProperty("State");
            stateProp.GetSetMethod(true).Invoke(drone, new object[] { CompanionDrone.DroneState.Inactive });
            var droneVisual = (GameObject)typeof(CompanionDrone).GetField("visualRoot", NP).GetValue(drone); if (droneVisual != null) droneVisual.SetActive(false);
            var bag = BackpackInventory.Local; var hinge = (Transform)typeof(BackpackInventory).GetField("lidHinge", NP).GetValue(bag);
            var right = Object.FindObjectsByType<GorillaHand>(FindObjectsSortMode.None).First(h => h.IsRightHand);
            var RH = pl.rightHandTransform; var head = pl.headCollider.transform;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Mining/Ore Chunk.prefab");
            async Task<OreChunk> NewChunkInHand()
            {
                RH.position = head.position + head.forward * 0.45f + Vector3.down * 0.2f; await Frames(3);
                var go = Object.Instantiate(prefab, right.transform.position, Quaternion.identity); await Frames(2);
                right.GrabNearest(); await Frames(2);
                return go.GetComponent<OreChunk>();
            }
            async Task MoveHandTo(Vector3 p, int steps) { var a = RH.position; for (int i = 1; i <= steps; i++) { RH.position = Vector3.Lerp(a, p, i / (float)steps); await Frames(1); } }

            var chunk = await NewChunkInHand();
            Check(chunk != null && chunk.IsHeld, "holding an ore chunk in front of you");
            float fullSize = chunk.BaseWorldScale.x;
            Check(bag.LidOpen01 < 0.05f, $"far from the bag: lid closed ({bag.LidOpen01:0.00})");
            Vector3 Toward(float dist) { var m = bag.MouthPosition; var dir = (head.position + Vector3.up * 0.15f - m).normalized; return m + dir * dist; }
            await MoveHandTo(Toward(0.33f), 20); await Frames(10);
            float midScale = chunk.transform.lossyScale.x / fullSize; float midLid = bag.LidOpen01;
            await MoveHandTo(Toward(0.1f), 15); await Frames(15);
            float nearScale = chunk.transform.lossyScale.x / fullSize; float nearLid = bag.LidOpen01; float hingeAngle = Quaternion.Angle(Quaternion.identity, hinge.localRotation);
            Check(midLid > 0.4f && midScale < 0.95f && nearLid > 0.95f && nearScale < 0.5f && nearScale < midScale,
                $"bringing it to the bag: lid opens ({midLid:0.00} -> {nearLid:0.00}, hinge {hingeAngle:0} deg), chunk shrinks ({midScale:0.00} -> {nearScale:0.00})");
            Snap("backpack_lid_open.png", head.position + head.forward * -0.55f + Vector3.up * 0.35f + head.right * 0.35f, bag.MouthPosition, 55f);
            // pull away without letting go
            await MoveHandTo(head.position + head.forward * 0.55f - head.right * 0.45f + Vector3.down * 0.1f, 20); await Secs(0.6f); // away from bag AND drone
            Check(bag.LidOpen01 < 0.1f && Mathf.Abs(chunk.transform.lossyScale.x / fullSize - 1f) < 0.02f && chunk.IsHeld, $"pulled away: lid closed again ({bag.LidOpen01:0.00}), chunk back to full size ({chunk.transform.lossyScale.x / fullSize:0.00}, still held {chunk.IsHeld})");
            // back in and let go
            await MoveHandTo(Toward(0.12f), 20); await Frames(10);
            int before = e.BagCount;
            right.ReleaseHeld(); await Secs(0.5f);
            Check(chunk == null && e.BagCount == before + 1, $"let go at the open bag: sucked in with a pop, bag {before} -> {e.BagCount}");
            await Secs(0.6f);
            Check(bag.LidOpen01 < 0.1f, $"lid swung shut afterwards ({bag.LidOpen01:0.00})");
            // a thrown chunk landing in the bag zone still goes in
            var thrown = Object.Instantiate(prefab, bag.MouthPosition + Vector3.up * 0.25f, Quaternion.identity); await Secs(0.8f);
            Check(thrown == null && e.BagCount == before + 2, $"a chunk dropped onto the bag is sucked in too (bag {e.BagCount})");

            // ================================================================ drone
            drone.Activate(head.position + head.forward * 0.5f, silent: true); await Secs(1.6f);
            Vector3 Local(Vector3 p) => Quaternion.Inverse(Quaternion.Euler(0f, head.eulerAngles.y, 0f)) * (p - head.position);
            var lp0 = Local(drone.transform.position);
            var button = drone.transform.Find("Visual/Deposit Button");
            float facing = Vector3.Dot(button.up, Vector3.ProjectOnPlane(head.position - button.position, Vector3.up).normalized);
            Check(drone.Present01 > 0.95f && lp0.z > 0.15f && lp0.x > 0.15f && (drone.transform.position - head.position).magnitude < 0.6f,
                $"standing still: drone hovers beside + in front of your right shoulder, in reach (right {lp0.x:0.00}, up {lp0.y:0.00}, fwd {lp0.z:0.00}, {(drone.transform.position - head.position).magnitude:0.00} m)");
            Check(facing > 0.85f, $"its red deposit button faces you (facing {facing:0.00})");
            Snap("drone_front_button.png", head.position, drone.transform.position, 60f);
            // swing / move fast: it drops back behind the shoulder
            var moveDir = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            for (int i = 0; i < 70; i++) { pl.transform.position += moveDir * 5f * Time.deltaTime; pl.GetComponent<Rigidbody>().position = pl.transform.position; await Frames(1); }
            var lpFast = Local(drone.transform.position);
            Check(drone.Present01 < 0.15f && lpFast.z < -0.1f, $"moving fast (5 m/s): drone trails behind your shoulder (fwd {lpFast.z:0.00}, mode {drone.Present01:0.00})");
            await Secs(2.2f);
            Check(drone.Present01 > 0.95f && Local(drone.transform.position).z > 0.15f, "slowed down: glides back forward into easy reach");
            // holding a chunk in the LEFT hand: it comes to that side
            var left = Object.FindObjectsByType<GorillaHand>(FindObjectsSortMode.None).First(h => !h.IsRightHand);
            pl.leftHandTransform.position = head.position - head.right * 0.3f + head.forward * 0.35f - Vector3.up * 0.25f; await Frames(3);
            var lc2 = Object.Instantiate(prefab, left.transform.position, Quaternion.identity); await Frames(2); left.GrabNearest();
            await Secs(1.5f);
            Check(Local(drone.transform.position).x < -0.15f, $"holding a chunk in your left hand: drone moves to your left shoulder (right {Local(drone.transform.position).x:0.00})");
            // the button ignores a hand that's holding a chunk
            var pb = button.GetComponent<PhysicalButton>();
            typeof(PhysicalButton).GetMethod("OnTriggerEnter", NP).Invoke(pb, new object[] { left.GetComponent<Collider>() });
            Check(!pb.IsOnCooldown && drone.State == CompanionDrone.DroneState.Following, "brushing the button with the chunk-holding hand does NOT send it off");
            // feed it, then press with an empty hand
            pl.leftHandTransform.position = drone.transform.position + Vector3.up * 0.02f; await Frames(12);
            left.ReleaseHeld(); await Secs(0.5f);
            Check(drone.StoredCount == 1 && lc2 == null, $"dropped the shrunk chunk into the drone ({drone.StoredCount} / {drone.Capacity})");
            await Secs(0.9f);
            pl.leftHandTransform.position = head.position - head.right * 0.3f + head.forward * 0.3f - Vector3.up * 0.3f; await Frames(4);
            typeof(PhysicalButton).GetMethod("OnTriggerEnter", NP).Invoke(pb, new object[] { right.GetComponent<Collider>() });
            await Frames(2);
            Check(drone.State == CompanionDrone.DroneState.FlyingToSell, $"empty hand taps the front button: drone flies off to sell ({drone.State})");
        }
        finally
        {
            // restore the save state
            storedField.SetValue(e, savedStored);
            typeof(PlayerEconomyManager).GetProperty("BackpackLevel").GetSetMethod(true).Invoke(e, new object[] { savedLevel });
            typeof(PlayerEconomyManager).GetProperty("Money").GetSetMethod(true).Invoke(e, new object[] { savedMoney });
            typeof(PlayerEconomyManager).GetMethod("SaveAndNotify", NP).Invoke(e, null);
            droneStoredField.SetValue(drone, savedDrone);
            typeof(CompanionDrone).GetMethod("Save", NP).Invoke(drone, null);
        }
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }
}
