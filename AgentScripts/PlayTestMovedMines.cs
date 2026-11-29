using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Mining;
using GarMonkz.Overworld;
using UnityEditor;
using UnityEngine;

/// Play Mode: the mines 1500 m down work end to end (portal in, hub, items, lift, zones, portal out).
public static class PlayTestMovedMines
{
    const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;
    static async Task Frames(int n) { for (int i = 0; i < n; i++) { int f = Time.frameCount; while (Time.frameCount == f) await Task.Yield(); } }
    static async Task Secs(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string w) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + w); }
    static Bounds Union(params string[] roots)
    {
        Bounds? b = null;
        foreach (var n in roots) foreach (var r in GameObject.Find(n).GetComponentsInChildren<Renderer>(true)) { if (r.bounds.size == Vector3.zero) continue; if (b == null) b = r.bounds; else { var x = b.Value; x.Encapsulate(r.bounds); b = x; } }
        return b.Value;
    }

    public static async Task<string> Run()
    {
        sb = new StringBuilder(); ok = true;
        var pl = GorillaLocomotion.Player.Instance; var head = pl.headCollider.transform; var hp = GarMonkz.Survival.PlayerHealth.Local;
        var atm = OverworldAtmosphere.Instance;
        await Frames(5);

        // ---- out of sight: the gap between the outdoor areas and the mines is beyond the camera's view distance
        var mines = Union("Cave Map", "Zipline Network", "Co-Op Mega-Geodes", "Mining Shop");
        var outdoor = Union("Overworld", "Cosmetics Outpost");
        float gap = outdoor.min.y - mines.max.y;
        Check(atm.InOverworld && gap > Camera.main.farClipPlane, $"mines top at y {mines.max.y:0}, outdoor areas bottom at y {outdoor.min.y:0}: {gap:0} m apart > {Camera.main.farClipPlane:0} m view distance (can't be seen)");

        // ---- portal down
        var portals = Object.FindObjectsByType<OverworldPortal>(FindObjectsSortMode.None);
        var down = portals.First(p => p.Destination != null && p.Destination.name == "Hub Respawn Point" && p.transform.root.name == "Overworld");
        down.Teleport(); await Secs(1.5f);
        float y0 = head.position.y;
        Check(!atm.InOverworld && y0 < -1400f, $"THE MINES portal drops you in the Hub (head y {y0:0.0})");
        await Secs(2f);
        var net = Object.FindFirstObjectByType<GarMonkz.Survival.ChasmSafetyNet>();
        Check(Mathf.Abs(head.position.y - y0) < 0.4f && !hp.IsDead && net.Rescues == 0, $"standing on the Hub floor (moved {head.position.y - y0:+0.00;-0.00} m in 2 s), no safety-net rescue, alive");
        var lamp = GarMonkz.Shop.HeadlampController.Instance;
        var amb = Object.FindFirstObjectByType<GarMonkz.Wildlife.ProceduralAmbienceManager>();
        Check(lamp.CurrentZoneName != "Surface" && amb.Current == GarMonkz.Wildlife.ProceduralAmbienceManager.Place.Hub, $"headlamp zone '{lamp.CurrentZoneName}', ambience place {amb.Current}");

        // ---- items survive down here
        var chunk = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Mining/Ore Chunk.prefab"), head.position + head.forward * 0.6f, Quaternion.identity);
        var item = GameObject.CreatePrimitive(PrimitiveType.Cube); item.transform.localScale = Vector3.one * 0.15f; item.transform.position = head.position + head.right * 0.5f; item.AddComponent<Rigidbody>(); item.AddComponent<GarMonkz.Shop.DispensedItem>();
        await Secs(2f);
        var itemPos = item.transform.position;
        Check(chunk != null && chunk.transform.position.y > y0 - 3f, $"an ore chunk dropped in the Hub stays (y {(chunk != null ? chunk.transform.position.y : 0):0.0}) - not wiped by the old -200 m limit");
        await Secs(1f);
        Check(Vector3.Distance(item.transform.position, itemPos) < 0.3f, "a shop item resting in the Hub isn't treated as 'lost' (not sent back to the tray)");
        Object.Destroy(chunk); Object.Destroy(item);

        // ---- zones + lift
        var prog = Object.FindFirstObjectByType<PlayerProgress>();
        var el = Object.FindFirstObjectByType<ShaftElevator>();
        var floors = (System.Array)typeof(ShaftElevator).GetField("floors", NP).GetValue(el);
        int zonesOk = 0;
        foreach (Transform zr in GameObject.Find("Cave Map").transform)
        {
            if (!zr.name.StartsWith("Zone ") || !char.IsDigit(zr.name[5])) continue;
            var fl = zr.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name.Contains("Floor"));
            if (fl != null && prog.ZoneAt(fl.bounds.center + Vector3.up * 1.2f) == zr.name[5] - '0') zonesOk++;
        }
        Check(zonesOk == 6, $"zone detection lines up with the moved caves ({zonesOk}/6 zone rooms report their own zone)");
        var lc = Object.FindFirstObjectByType<LiftCable>(); var carriage = (Transform)typeof(LiftCable).GetField("carriage", NP).GetValue(lc);
        var q = LiftCable.BuildCable(el.PathPoints, 1.38f, 1.0f, out _);
        float Dist(Vector3 p) { float best = float.MaxValue; for (int i = 1; i < q.Length; i++) { var a = q[i - 1]; var ab = q[i] - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)); best = Mathf.Min(best, Vector3.Distance(p, a + ab * t)); } return best; }
        Check(Mathf.Abs(el.PathPoints[0].y - el.Car.position.y) < 60f && el.Car.position.y < -1400f, $"lift route moved with the shaft (car at y {el.Car.position.y:0.0})");
        var btn = (MonoBehaviour)floors.GetValue(2).GetType().GetField("callButton").GetValue(floors.GetValue(2));
        btn.GetType().GetMethod("Press").Invoke(btn, new object[] { null });
        float maxOff = 0f; int frames = 0; float t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 40f && (el.Moving || frames < 30)) { await Frames(1); frames++; maxOff = Mathf.Max(maxOff, Dist(carriage.position)); }
        Check(frames > 60 && maxOff < 0.01f && el.AtFloor == 2, $"lift runs down to Zone 2 with the carriage on the cable the whole way ({frames} frames, max {maxOff * 1000f:0.0} mm off)");

        // ---- portal back up
        var up = portals.FirstOrDefault(p => p.transform.root.name != "Overworld" && p.transform.root.name != "Cosmetics Outpost");
        if (up != null) { up.Teleport(); await Secs(1.5f); Check(atm.InOverworld && head.position.y > 50f, $"Hub portal '{up.name}' takes you back up to the {up.Destination.name} (head y {head.position.y:0})"); }
        else
        {
            sb.AppendLine("INFO no portal inside the mines; checking the overworld spawn instead");
            hp.TeleportTo(GameObject.Find("Overworld/Overworld Plaza Spawn").transform.position); await Secs(1f);
            Check(atm.InOverworld, "back up at the Sky Pillar");
        }
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }
}
