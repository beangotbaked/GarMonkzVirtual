using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Overworld;
using UnityEngine;

public static class PlayTestOverworld
{
    static async Task Frames(int n) { int f = Time.frameCount + n; while (Time.frameCount < f) await Task.Yield(); }
    static async Task Secs(float s) { float t = Time.time + s; while (Time.time < t) await Task.Yield(); }

    public static async Task<string> Run()
    {
        var sb = new StringBuilder();
        var p = GorillaLocomotion.Player.Instance;
        var atm = Object.FindFirstObjectByType<OverworldAtmosphere>();
        sb.AppendLine($"start pos={p.transform.position} inOverworld={atm.InOverworld} fogDens={RenderSettings.fogDensity}");
        var portals = Object.FindObjectsByType<OverworldPortal>(FindObjectsSortMode.None);
        var mines = portals.First(x => x.transform.parent.name.Contains("MINES"));
        var ret = portals.First(x => x.transform.parent.name.Contains("Return"));
        var locked = portals.First(x => x.Locked);

        // walk the body into the locked barrier trigger: must NOT teleport
        var before = p.transform.position;
        GarMonkz.Survival.PlayerHealth.Local.TeleportTo(locked.transform.position + locked.transform.forward * 0.1f);
        await Secs(0.4f);
        sb.AppendLine($"locked portal: moved {(p.transform.position - locked.transform.position).magnitude:0.00} m from it (expect small, no teleport)");

        // body into THE MINES trigger
        GarMonkz.Survival.PlayerHealth.Local.TeleportTo(mines.transform.position);
        await Secs(0.5f);
        sb.AppendLine($"after MINES portal pos={p.transform.position} (hub respawn {mines.Destination.position}) inOverworld={atm.InOverworld} clear={Camera.main?.clearFlags}");

        await Secs(1.7f); // shared cooldown
        GarMonkz.Survival.PlayerHealth.Local.TeleportTo(ret.transform.position);
        await Secs(0.5f);
        sb.AppendLine($"after RETURN portal pos={p.transform.position} (plaza spawn {ret.Destination.position}) inOverworld={atm.InOverworld}");

        // drop into the ocean
        var water = Object.FindFirstObjectByType<OverworldWater>();
        GarMonkz.Survival.PlayerHealth.Local.TeleportTo(new Vector3(-600f, 36f, -560f));
        await Secs(2.5f);
        sb.AppendLine($"after falling in water pos={p.transform.position} rescues={water.Rescues}");
        return sb.ToString();
    }
}
