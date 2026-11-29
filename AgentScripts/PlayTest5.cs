using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Mining;
using GarMonkz.Survival;
using UnityEngine;

public static class PlayTest5
{
    static async Task Seconds(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    static T F<T>(object o, string name) => (T)o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o);

    static readonly string[] Keys =
    {
        "GarMonkz.Progress.XP", "GarMonkz.Progress.Lifetime", "GarMonkz.Progress.DeepestZone", "GarMonkz.Progress.MeteorBreaks", "GarMonkz.Progress.RiftBreaks",
        "GarMonkz.Progress.Trophy.0", "GarMonkz.Progress.Trophy.1", "GarMonkz.Progress.Trophy.2", "GarMonkz.Progress.Trophy.3", "GarMonkz.Progress.Trophy.4",
        "GarMonkz.ZoneDiscovered.1", "GarMonkz.ZoneDiscovered.2", "GarMonkz.ZoneDiscovered.3", "GarMonkz.ZoneDiscovered.4", "GarMonkz.ZoneDiscovered.5", "GarMonkz.ZoneDiscovered.6",
    };

    /// Teleports the rig so its head ends at a world point.
    static void HeadTo(PlayerHealth h, GorillaLocomotion.Player p, Vector3 head)
    {
        h.TeleportTo(p.transform.position + (head - p.headCollider.transform.position));
    }

    static Vector3 ZoneCenter(BoxCollider b) => b.transform.TransformPoint(b.center);
    static string D(ShaftAutoDoor d) => d.IsOpen ? "OPEN" : d.IsClosed ? "CLOSED" : d.WantsOpen ? "opening" : "closing";

    public static async Task<string> Run()
    {
        var sb = new StringBuilder();
        var saved = Keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? (int?)PlayerPrefs.GetInt(k) : null);
        var health = PlayerHealth.Local; var player = GorillaLocomotion.Player.Instance;
        var hub = GameObject.Find("Cave Map/Hub Room/Hub Respawn Point").transform.position;
        try
        {
            var zip = Object.FindObjectsByType<CaveZipline>(FindObjectsSortMode.None).First(z => z.Zone == 3);
            var door = Object.FindObjectsByType<ShaftAutoDoor>(FindObjectsSortMode.None).First(d => d.transform.parent.name == "Lift Shaft - Zone 3");
            var gate = Object.FindObjectsByType<ShaftAutoDoor>(FindObjectsSortMode.None).First(d => d.name == "Arrival Gate");
            var inside = F<BoxCollider>(door, "insideZone"); var exitZ = F<BoxCollider>(door, "exitZone"); var doorway = F<BoxCollider>(door, "doorwayZone");
            sb.AppendLine($"Zone 3 lift: locked={zip.IsLocked}, handle grabbable={zip.CanGrabHandle}; door={D(door)}, hub gate={D(gate)}");

            // 1. approach from inside Zone 3, then step past the threshold
            HeadTo(health, player, door.transform.position - door.transform.forward * 1.6f + Vector3.up * 1.4f);
            await Seconds(0.5f);
            sb.AppendLine($"standing in Zone 3 in front of the door: {D(door)}");
            HeadTo(health, player, ZoneCenter(inside) + Vector3.down * 0.6f);
            await Seconds(2.2f);
            sb.AppendLine($"stepped into the shaft: door {D(door)}");

            // 2. walk back to the door -> opens to let you out
            HeadTo(health, player, ZoneCenter(exitZ) + Vector3.down * 0.4f);
            await Seconds(1.8f);
            sb.AppendLine($"walked back to the door: {D(door)}");

            // 3. anti-pinch: step in (door starts closing), then stand in the doorway while it closes
            HeadTo(health, player, ZoneCenter(inside) + Vector3.down * 0.6f);
            await Seconds(0.25f);
            HeadTo(health, player, ZoneCenter(doorway) + Vector3.down * 0.3f);
            float t0 = Time.time;
            while (door.Glides == 0 && Time.time - t0 < 6f) await Task.Yield();
            float tg = Time.time; while (!door.IsClosed && Time.time - tg < 6f) await Task.Yield();
            var safe = F<Transform>(door, "safePoint").position;
            var headNow = player.headCollider.transform.position;
            sb.AppendLine($"pinch: reversals={door.Reversals}, glides={door.Glides}, door now {D(door)}, head {Vector3.Distance(new Vector3(headNow.x, 0, headNow.z), new Vector3(safe.x, 0, safe.z)):0.00} m from the handle spot, inside shaft={inside.bounds.Contains(headNow)}");

            // 4. ride the lift up to the Hub
            var hand = Object.FindObjectsByType<GorillaHand>(FindObjectsSortMode.None).First(h => h.IsRightHand);
            var handle = zip.GetComponentInChildren<ZiplineHandle>();
            var grip = handle.transform.TransformPoint(handle.GetComponent<BoxCollider>().center);
            health.TeleportTo(grip - (hand.transform.position - player.transform.position));
            await Seconds(0.1f);
            handle.Grab(hand);
            bool gateOpened = false; float tr = Time.time; float startY = player.transform.position.y;
            while (zip.IsRiding && Time.time - tr < 20f) { if (gate.WantsOpen) gateOpened = true; await Task.Yield(); }
            await Seconds(0.4f);
            var land = player.transform.position;
            bool onFloor = Physics.Raycast(player.headCollider.transform.position, Vector3.down, out var hit, 3f, 1, QueryTriggerInteraction.Ignore);
            sb.AppendLine($"ride: {Time.time - tr:0.0} s, rose {land.y - startY:0.0} m, arrived {land.ToString("0.0")}, standing on {(onFloor ? hit.collider.name : "nothing")}; gate opened for arrival={gateOpened}; zone door after ride {D(door)}");
            HeadTo(health, player, new Vector3(7.0f, 0.5f, 1.45f));   // step into the hall
            float tc = Time.time; while (!gate.IsClosed && Time.time - tc < 8f) await Task.Yield();
            sb.AppendLine($"stepped clear into the hall -> gate {D(gate)} after {Time.time - tc:0.0} s");

            // 5. the gate stays shut for people trying to go down from the Hub
            HeadTo(health, player, new Vector3(9.6f, 0.5f, 1.45f));
            await Seconds(1.5f);
            sb.AppendLine($"hub player walks up to the gate: {D(gate)} (one-way)");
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
