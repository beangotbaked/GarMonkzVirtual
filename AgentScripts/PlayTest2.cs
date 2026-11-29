using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Mining;
using GarMonkz.Survival;
using UnityEngine;

public static class PlayTest2
{
    static void HandOnGrip(PlayerHealth health, GorillaLocomotion.Player player, GorillaHand hand, ZiplineHandle handle)
    {
        var col = handle.GetComponent<BoxCollider>();
        var grip = handle.transform.TransformPoint(col.center);
        health.TeleportTo(grip - (hand.transform.position - player.transform.position));
    }

    static async Task Seconds(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }

    static readonly string[] IntKeys =
    {
        "GarMonkz.Progress.XP", "GarMonkz.Progress.Lifetime", "GarMonkz.Progress.DeepestZone", "GarMonkz.Progress.MeteorBreaks", "GarMonkz.Progress.RiftBreaks",
        "GarMonkz.Progress.Trophy.0", "GarMonkz.Progress.Trophy.1", "GarMonkz.Progress.Trophy.2", "GarMonkz.Progress.Trophy.3", "GarMonkz.Progress.Trophy.4",
        "GarMonkz.ZoneDiscovered.1", "GarMonkz.ZoneDiscovered.2", "GarMonkz.ZoneDiscovered.3", "GarMonkz.ZoneDiscovered.4", "GarMonkz.ZoneDiscovered.5", "GarMonkz.ZoneDiscovered.6",
    };

    public static async Task<string> Run()
    {
        var sb = new StringBuilder();
        var saved = IntKeys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? (int?)PlayerPrefs.GetInt(k) : null);
        try
        {
            var lines = Object.FindObjectsByType<CaveZipline>(FindObjectsSortMode.None).OrderBy(z => z.Zone).ToArray();
            sb.AppendLine("ziplines: " + string.Join(", ", lines.Select(z => $"Z{z.Zone}{(z.IsLocked ? " locked" : " open")}")));
            var health = PlayerHealth.Local; var player = GorillaLocomotion.Player.Instance;
            var body = player.GetComponent<Rigidbody>();
            var hub = GameObject.Find("Cave Map/Hub Room/Hub Respawn Point").transform.position;

            // 1. walk (teleport) into Zone 6's discovery trigger
            var trig = Object.FindObjectsByType<ZoneDiscoveryTrigger>(FindObjectsSortMode.None).First(t => t.Zone == 6);
            health.TeleportTo(trig.transform.position + Vector3.up * 0.2f);
            await Seconds(0.6f);
            var ann = Object.FindFirstObjectByType<GarMonkz.Events.EventAnnouncer>();
            var z6 = lines.First(z => z.Zone == 6);
            sb.AppendLine($"after entering Zone 6 trigger: discovered={ZoneDiscovery.IsDiscovered(6)} banner='{ann.CurrentText.Replace("\n", " / ")}' zipline locked={z6.IsLocked} barrier active={z6.transform.Find("Locked Barrier").gameObject.activeSelf}");

            // 2. back to the hub, grab the Zone 6 handle and ride it
            health.TeleportTo(hub);
            await Seconds(0.4f);
            var hand = Object.FindObjectsByType<GorillaHand>(FindObjectsSortMode.None).First(h => h.IsRightHand);
            var handle = z6.GetComponentInChildren<ZiplineHandle>();
            sb.AppendLine($"handle grabbable: Z6={handle.CanGrab}, Z5={lines.First(z => z.Zone == 5).GetComponentInChildren<ZiplineHandle>().CanGrab} (still locked)");
            HandOnGrip(health, player, hand, handle);
            await Seconds(0.1f);
            handle.Grab(hand);
            float t0 = Time.time; var start = player.transform.position; float maxSpeed = 0f;
            while (z6.IsRiding && Time.time - t0 < 20f) { maxSpeed = Mathf.Max(maxSpeed, z6.Speed); await Task.Yield(); }
            await Seconds(0.3f);
            var land = player.transform.position;
            var bottom = z6.transform.Find("Bottom Anchor").position;
            sb.AppendLine($"ride: {Time.time - t0:0.0} s, top speed {maxSpeed:0.0} m/s, rig moved {start.ToString("0.0")} -> {land.ToString("0.0")} (bottom anchor {bottom.ToString("0.0")}), locomotion on={player.enabled}, kinematic={body.isKinematic}");
            bool onLedge = Physics.Raycast(player.headCollider.transform.position, Vector3.down, out var hit, 4f, player.locomotionEnabledLayers.value, QueryTriggerInteraction.Ignore);
            sb.AppendLine($"  standing on: {(onLedge ? hit.collider.name + " " + (player.headCollider.transform.position.y - hit.point.y).ToString("0.00") + " m below head" : "nothing!")}");
            float tr = Time.time; while (!z6.IsIdle && Time.time - tr < 8f) await Task.Yield();
            sb.AppendLine($"  handle return took {Time.time - tr:0.0} s");
            var pulleyBack = Vector3.Distance(z6.transform.Find("Pulley").position, z6.transform.Find("Top Anchor").position);
            sb.AppendLine($"  handle returned to top: idle={z6.IsIdle} pulley {pulleyBack:0.00} m from top anchor");

            // 2b. ride Zone 4 (lands in the Rift Gallery) and Zone 1 (short flat line)
            foreach (int zz in new[] { 4, 1 })
            {
                ZoneDiscovery.Discover(zz);
                var zl = lines.First(q => q.Zone == zz); var hd = zl.GetComponentInChildren<ZiplineHandle>();
                HandOnGrip(health, player, hand, hd); await Seconds(0.1f);
                hd.Grab(hand); float ts = Time.time;
                while (zl.IsRiding && Time.time - ts < 20f) await Task.Yield();
                await Seconds(0.4f);
                bool ok = Physics.Raycast(player.headCollider.transform.position, Vector3.down, out var h2, 4f, player.locomotionEnabledLayers.value, QueryTriggerInteraction.Ignore);
                string path = ok ? h2.collider.transform.parent.name + "/" + h2.collider.name : "nothing";
                sb.AppendLine($"Zone {zz} ride {Time.time - ts:0.0} s -> standing on {path}, head {(ok ? (player.headCollider.transform.position.y - h2.point.y).ToString("0.00") : "?")} m above it");
                float tr2 = Time.time; while (!zl.IsIdle && Time.time - tr2 < 8f) await Task.Yield();
            }

            // 3. let go mid-ride -> fall into the Great Shaft -> safety net brings you back to the hub
            while (!z6.IsIdle) await Task.Yield();
            HandOnGrip(health, player, hand, handle);
            await Seconds(0.1f);
            handle.Grab(hand);
            await Seconds(1.2f);
            var midAir = player.transform.position;
            hand.ReleaseHeld(); // not holding via GrabNearest, so release through the handle directly
            handle.Release(Vector3.zero);
            sb.AppendLine($"let go mid-ride at {midAir.ToString("0.0")}: riding={z6.IsRiding}");
            float tf = Time.time; var net = Object.FindFirstObjectByType<ChasmSafetyNet>(); int before = net.Rescues;
            while (net.Rescues == before && Time.time - tf < 8f) await Task.Yield();
            await Seconds(0.3f);
            sb.AppendLine($"  safety net rescues={net.Rescues} after {Time.time - tf:0.0} s, rig now {player.transform.position.ToString("0.0")} (hub {hub.ToString("0.0")})");
        }
        finally
        {
            foreach (var kv in saved) { if (kv.Value.HasValue) PlayerPrefs.SetInt(kv.Key, kv.Value.Value); else PlayerPrefs.DeleteKey(kv.Key); }
            PlayerPrefs.Save();
            sb.AppendLine("PlayerPrefs restored");
        }
        return sb.ToString();
    }
}
