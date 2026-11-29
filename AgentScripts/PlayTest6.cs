using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Mining;
using GarMonkz.Survival;
using UnityEngine;

public static class PlayTest6
{
    static async Task Seconds(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    static readonly string[] Keys =
    {
        "GarMonkz.Progress.XP", "GarMonkz.Progress.Lifetime", "GarMonkz.Progress.DeepestZone", "GarMonkz.Progress.MeteorBreaks", "GarMonkz.Progress.RiftBreaks",
        "GarMonkz.Progress.Trophy.0", "GarMonkz.Progress.Trophy.1", "GarMonkz.Progress.Trophy.2", "GarMonkz.Progress.Trophy.3", "GarMonkz.Progress.Trophy.4",
        "GarMonkz.ZoneDiscovered.1", "GarMonkz.ZoneDiscovered.2", "GarMonkz.ZoneDiscovered.3", "GarMonkz.ZoneDiscovered.4", "GarMonkz.ZoneDiscovered.5", "GarMonkz.ZoneDiscovered.6",
    };
    static void HeadTo(PlayerHealth h, GorillaLocomotion.Player p, Vector3 head) => h.TeleportTo(p.transform.position + (head - p.headCollider.transform.position));
    static object FloorObj(ShaftElevator e, int k) => ((System.Array)typeof(ShaftElevator).GetField("floors", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(e)).GetValue(k);
    static T Fld<T>(object o, string n) => (T)o.GetType().GetField(n).GetValue(o);
    static float Open01(ShaftElevator e, int k) => (float)FloorObj(e, k).GetType().GetField("open01").GetValue(FloorObj(e, k));

    public static async Task<string> Run()
    {
        var sb = new StringBuilder();
        var saved = Keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? (int?)PlayerPrefs.GetInt(k) : null);
        var health = PlayerHealth.Local; var player = GorillaLocomotion.Player.Instance;
        var hub = GameObject.Find("Cave Map/Hub Room/Hub Respawn Point").transform.position;
        try
        {
            var e = Object.FindFirstObjectByType<ShaftElevator>();
            var car = (Transform)typeof(ShaftElevator).GetField("car", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(e);
            sb.AppendLine($"start: car at {e.AtFloor} ({e.Status}), hub gate open={Open01(e, 0):0.0}");

            // 1. wait in front of Zone 3's door and press CALL
            var f3 = FloorObj(e, 3); var door3 = Fld<Transform>(f3, "landingLeaf").parent;
            HeadTo(health, player, door3.position - door3.forward * 1.6f + Vector3.up * 1.4f);
            Fld<PhysicalButton>(f3, "callButton").Press();
            float t0 = Time.time; bool wentDownWithRider = false;
            while (Open01(e, 3) < 0.99f && Time.time - t0 < 60f) { if (!e.GoingUp && e.Moving && e.RiderAttached) wentDownWithRider = true; await Task.Yield(); }
            sb.AppendLine($"called Zone 3 -> car came down empty and opened in {Time.time - t0:0.0} s (car at floor {e.AtFloor}); carried anyone down: {wentDownWithRider}");

            // 2. step into the car -> doors close behind you -> car heads up
            HeadTo(health, player, car.position + Vector3.up * 0.3f);
            float tb = Time.time; while (!e.Moving && Time.time - tb < 15f) await Task.Yield();
            sb.AppendLine($"stepped in -> doors closed, car departed after {Time.time - tb:0.0} s, rider attached={e.RiderAttached}, going up={e.GoingUp}, Zone 3 door open={Open01(e, 3):0.0}");

            // 3. someone presses Zone 2 before the car gets there -> it stops there on the way up
            Fld<PhysicalButton>(FloorObj(e, 2), "callButton").Press();
            float tz = Time.time; while (e.AtFloor != 2 && Time.time - tz < 40f) await Task.Yield();
            float headY0 = player.headCollider.transform.position.y;
            await Seconds(0.3f);
            sb.AppendLine($"Zone 2 called mid-ride -> car stopped at floor {e.AtFloor}, Zone 2 door open={Open01(e, 2):0.0}; rider still inside={e.PlayerInCar()}");

            // 4. on to the Hub
            float th = Time.time; while (!(e.AtFloor == 0 && Open01(e, 0) > 0.99f) && Time.time - th < 60f) await Task.Yield();
            await Seconds(0.3f);
            bool onFloor = Physics.Raycast(player.headCollider.transform.position, Vector3.down, out var hit, 3f, 1, QueryTriggerInteraction.Ignore);
            sb.AppendLine($"arrived at Hub after {Time.time - th:0.0} s: gate open={Open01(e, 0):0.0}, rider released={!e.RiderAttached && player.enabled}, standing on {(onFloor ? hit.collider.name : "nothing")}");
            HeadTo(health, player, new Vector3(7.5f, 0.5f, 1.45f));
            float tc = Time.time; while (Open01(e, 0) > 0f && Time.time - tc < 15f) await Task.Yield();
            sb.AppendLine($"stepped out into the hall -> gate closed after {Time.time - tc:0.0} s ({e.Status})");

            // 5. anti-pinch at Zone 1: stand in the doorway while it closes
            var f1 = FloorObj(e, 1); var dw1 = Fld<BoxCollider>(f1, "doorway");
            Fld<PhysicalButton>(f1, "callButton").Press();
            float t1 = Time.time; while (Open01(e, 1) < 0.99f && Time.time - t1 < 60f) await Task.Yield();
            HeadTo(health, player, dw1.transform.TransformPoint(dw1.center) + Vector3.down * 0.3f);
            float tp = Time.time; while (e.PinchGlides == 0 && Time.time - tp < 20f) await Task.Yield();
            float tq = Time.time; while (!e.Moving && Time.time - tq < 15f) await Task.Yield();
            sb.AppendLine($"pinch at Zone 1: glides={e.PinchGlides}, player ended in the car={e.PlayerInCar() || e.RiderAttached}, car departed up={e.Moving && e.GoingUp}");
            float tf = Time.time; while (!(e.AtFloor == 0 && !e.Moving && Open01(e, 0) > 0.99f) && Time.time - tf < 40f) await Task.Yield();
            sb.AppendLine($"back at the Hub, released={!e.RiderAttached}");
        }
        finally
        {
            health.TeleportTo(hub);
            foreach (var kv in saved) { if (kv.Value.HasValue) PlayerPrefs.SetInt(kv.Key, kv.Value.Value); else PlayerPrefs.DeleteKey(kv.Key); }
            PlayerPrefs.Save();
            sb.AppendLine("PlayerPrefs restored");
        }
        return sb.ToString();
    }
}
