using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Mining;
using GarMonkz.Survival;
using GarMonkz.Wildlife;
using UnityEngine;

public static class PlayTestWildlife
{
    static async Task Secs(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string w) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + w); }
    static string V(Vector3 p) => $"({p.x:0.0},{p.y:0.0},{p.z:0.0})";

    static Vector3 ZoneFloor(int zone, float u = 0.5f, float v = 0.5f)
    {
        var z = GameObject.Find("Cave Map").transform.Cast<Transform>().First(t => t.name.StartsWith("Zone " + zone + " "));
        var f = z.Find("Floor").GetComponent<Renderer>().bounds;
        var p = new Vector3(Mathf.Lerp(f.min.x + 3, f.max.x - 3, u), f.max.y + 2.5f, Mathf.Lerp(f.min.z + 3, f.max.z - 3, v));
        return Physics.Raycast(p, Vector3.down, out var h, 6f, ~0, QueryTriggerInteraction.Ignore) ? h.point + Vector3.up * 0.9f : p;
    }

    static void Snap(string file, Vector3 from, Vector3 at, float fov)
    {
        var main = Camera.main; var go = new GameObject("Snap Cam"); var cam = go.AddComponent<Camera>(); cam.cullingMask = main.cullingMask; cam.fieldOfView = fov; cam.nearClipPlane = 0.02f; cam.farClipPlane = 300f;
        go.transform.position = from; go.transform.LookAt(at);
        var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null;
        System.IO.File.WriteAllBytes("Screenshots/" + file, tex.EncodeToPNG()); cam.targetTexture = null; Object.Destroy(rt); Object.Destroy(tex); Object.Destroy(go);
    }

    public static async Task<string> Run()
    {
        sb = new StringBuilder(); ok = true;
        var hp = PlayerHealth.Local; var pl = GorillaLocomotion.Player.Instance; var e = PlayerEconomyManager.Instance;
        var crit = CaveCritters.Instance; var amb = Object.FindFirstObjectByType<ProceduralAmbienceManager>();
        Check(crit != null && crit.ClusterCount >= 25 && crit.BatCount >= 100, $"{crit.ClusterCount} bat clusters ({crit.BatCount} glowing bats) roosting in Zones 2-6");

        // ---- Zone 3: crystal hum ambience + bats
        hp.TeleportTo(ZoneFloor(3, 0.15f, 0.15f)); await Secs(4f);
        Check(amb.Current == ProceduralAmbienceManager.Place.Zone3, "ambience knows we're in Zone 3");
        Check(amb.Volume("crystal") > 0.12f && amb.Volume("cave") > 0.06f && amb.Volume("wind") < 0.02f && amb.Volume("void") < 0.02f, $"Zone 3 mix: crystal hum {amb.Volume("crystal"):0.00}, cave tone {amb.Volume("cave"):0.00}, no wind/void");
        var cl = crit.Clusters.Where(c => c.Zone == 3).OrderBy(c => c.Position.y).First();
        var under = cl.Position; under.y = ZoneFloor(3).y;
        if (Physics.Raycast(cl.Position - Vector3.up * 0.5f, Vector3.down, out var fh, 40f, ~0, QueryTriggerInteraction.Ignore)) under = fh.point + Vector3.up * 0.9f;
        hp.TeleportTo(ZoneFloor(3, 0.9f, 0.9f));
        for (int w = 0; w < 40 && (cl.State != 0 || CaveCritters.CooldownOf(cl) > 0f); w++) await Secs(0.5f);
        var batStart = cl.root.GetChild(0).position;
        Check(cl.State == 0, "cluster roosting while nobody is close");
        hp.TeleportTo(under + new Vector3(1.0f, 0, 0.5f)); await Secs(1.0f);
        Check(cl.State == 1, $"walked under the roost -> bats flutter off (cluster {V(cl.Position)})");
        await Secs(1.5f);
        float moved = (cl.root.GetChild(0).position - batStart).magnitude;
        var tr = cl.root.GetComponentsInChildren<TrailRenderer>();
        Check(moved > 1f && tr.All(t => t.emitting), $"bats flying (moved {moved:0.0} m) with glowing trails");
        Snap("wildlife_bats.png", pl.headCollider.transform.position + Vector3.up * 0.3f, cl.root.GetChild(0).position, 75f);
        hp.TeleportTo(ZoneFloor(3, 0.85f, 0.85f)); await Secs(9.5f);
        Check(cl.State == 0 && (cl.root.GetChild(0).position - batStart).magnitude < 0.3f && !tr.Any(t => t.emitting), "bats returned and roosted again");

        // ---- beetles
        int money0 = e.Money; int chunks0 = Object.FindObjectsByType<OreChunk>(FindObjectsSortMode.None).Length;
        var head = pl.headCollider.transform.position;
        var b = crit.SpawnBeetleNear(head, 3, 1.2f, 9f);
        Check(b != null, "Golden Geode Beetle appeared on the rock" + (b != null ? " at " + V(b.transform.position) : ""));
        await Secs(3f);
        bool onRock = b != null && Physics.Raycast(b.transform.position + b.SurfaceNormal * 0.2f, -b.SurfaceNormal, out var bh, 0.35f, ~0, QueryTriggerInteraction.Ignore) && CaveCritters.IsRock(bh.collider);
        Check(b != null && b.Travelled > 0.25f && onRock, $"beetle scuttles across the bumpy rock (travelled {(b != null ? b.Travelled : 0):0.00} m, still stuck to the surface)");
        if (b != null) Snap("wildlife_beetle.png", b.transform.position + b.SurfaceNormal * 0.55f + Vector3.up * 0.25f + (head - b.transform.position).normalized * 0.4f, b.transform.position, 55f);
        if (b != null) b.ReceiveHit(10, 2, b.transform.position); // pickaxe smack (IMineable)
        await Secs(1.2f);
        int reward = e.Money - money0, gems = Object.FindObjectsByType<OreChunk>(FindObjectsSortMode.None).Length - chunks0;
        Check(reward == 60 + 20 * 3 && gems >= 2 && crit.BeetlesCaught == 1, $"pickaxe smack -> burst into +${reward} and {gems} gems");
        // grabbed by hand
        var b2 = crit.SpawnBeetleNear(head, 3, 1.2f, 9f); await Secs(0.3f);
        int m1 = e.Money;
        if (b2 != null) b2.transform.position = pl.rightHandFollower.position; await Secs(0.3f);
        Check(b2 == null && e.Money > m1 && crit.BeetlesCaught == 2, "grabbed one with the hand -> caught (+$" + (e.Money - m1) + ")");
        // burrow when not caught in time
        var b3 = crit.SpawnBeetleNear(head, 3, 1.2f, 9f);
        typeof(GeodeBeetle).GetField("life", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(b3, 0.2f);
        await Secs(1.5f);
        Check(b3 == null && crit.BeetlesBurrowed == 1, "an uncaught beetle burrows back into the rock");
        foreach (var c in Object.FindObjectsByType<OreChunk>(FindObjectsSortMode.None)) Object.Destroy(c.gameObject);

        // ---- other zones' ambience
        hp.TeleportTo(ZoneFloor(1)); int shots0 = amb.OneShotsPlayed; await Secs(6f);
        Check(amb.Current == ProceduralAmbienceManager.Place.Zone1 && amb.Volume("crystal") < 0.05f && amb.OneShotsPlayed > shots0, $"Zone 1: crystal hum faded out, water drips playing ({amb.OneShotsPlayed - shots0} drips, last '{amb.LastOneShot}')");
        var ledge = GameObject.Find("Cave Map/Zone 4 - Molten Magma Chasm/Ledges & Pillars/West Ledge").GetComponent<Renderer>().bounds;
        hp.TeleportTo(new Vector3(ledge.center.x, ledge.max.y + 1.2f, ledge.center.z)); shots0 = amb.OneShotsPlayed; await Secs(6f);
        Check(amb.Current == ProceduralAmbienceManager.Place.Zone4 && amb.Volume("rumble") > 0.2f && amb.OneShotsPlayed > shots0 && amb.LastOneShot == "crackle", $"Zone 4: volcanic rumble {amb.Volume("rumble"):0.00} + crackles ({amb.Current}, last '{amb.LastOneShot}')");
        hp.TeleportTo(ZoneFloor(6, 0.3f, 0.7f)); await Secs(6f);
        float pitch6 = amb.transform.Find("Cave Tone Bed").GetComponent<AudioSource>().pitch;
        Check(amb.Current == ProceduralAmbienceManager.Place.Zone6 && amb.Volume("void") > 0.25f && amb.Volume("rumble") < 0.2f && pitch6 < 0.85f, $"Zone 6: void resonance {amb.Volume("void"):0.00}, room tone pitched down to {pitch6:0.00} (deeper + cooler)");
        await Secs(8f);
        Check(amb.LastOneShot == "whisper" || amb.LastOneShot == "drip", $"Zone 6 one-shots: '{amb.LastOneShot}'");

        // ---- Overworld + Outpost
        var plaza = GameObject.Find("Overworld/Overworld Plaza Spawn").transform.position;
        hp.TeleportTo(plaza); shots0 = amb.OneShotsPlayed; await Secs(10f);
        var pollen = amb.GetComponentInChildren<ParticleSystem>();
        Check(amb.Current == ProceduralAmbienceManager.Place.Overworld && amb.Volume("wind") > 0.18f && amb.Volume("ocean") > 0.15f && amb.Volume("cave") < 0.02f && amb.Volume("void") < 0.02f, $"Overworld: breeze {amb.Volume("wind"):0.00} + ocean {amb.Volume("ocean"):0.00}, cave layers silent");
        Check(amb.OneShotsPlayed > shots0 && amb.LastOneShot == "bird", "bird calls around the pillar");
        Check(pollen.emission.enabled && pollen.particleCount > 50 && (pollen.transform.position - pl.headCollider.transform.position).magnitude < 0.5f, $"golden pollen drifting around you ({pollen.particleCount} motes)");
        Snap("wildlife_overworld.png", plaza + new Vector3(0, 1.2f, 0), plaza + new Vector3(-10f, 2f, -14f), 80f);
        var outpost = GameObject.Find("Cosmetics Outpost/Cosmetics Outpost Spawn").transform.position;
        hp.TeleportTo(outpost); await Secs(5f);
        Check(amb.Current == ProceduralAmbienceManager.Place.Outpost && amb.Volume("wind") > 0.15f && amb.Volume("ocean") < 0.1f, "Outpost: breeze + birds, no ocean");
        hp.TeleportTo(GameObject.Find("Cave Map/Hub Room/Hub Respawn Point").transform.position); await Secs(5f);
        Check(amb.Current == ProceduralAmbienceManager.Place.Hub && amb.Volume("wind") < 0.05f && amb.Volume("void") < 0.02f, "Hub: quiet (only a faint room tone)");
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }
}
