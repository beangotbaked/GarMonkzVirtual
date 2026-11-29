using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Survival;
using UnityEngine;

/// Play mode: drops the real GorillaLocomotion player into every zone (several spots) and the Hub connectors, lets
/// physics run, and checks they land on the cave rock instead of falling out of the world. Deaths from lava / void /
/// spike hazards are reported separately (that is the hazard working, not a hole).
public static class PlayTestCave
{
    static async Task Secs(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }

    public static async Task<string> Run()
    {
        var sb = new StringBuilder(); bool ok = true;
        var pl = GorillaLocomotion.Player.Instance; var hp = PlayerHealth.Local;
        var rigRoot = pl.transform.root;
        var home = pl.transform.position;
        int deaths = 0; string lastHazard = "";
        System.Action died = () => deaths++;
        System.Action<float> hurt = _ =>
        {
            var z = Object.FindObjectsByType<DamageZone>(FindObjectsSortMode.None).FirstOrDefault(d => d.PlayerInside);
            lastHazard = z != null ? z.HazardName : "hazard";
        };
        hp.Died += died; hp.Damaged += hurt;
        var map = GameObject.Find("Cave Map").transform;
        var spots = new List<(string, Vector3)>();
        foreach (Transform z in map)
        {
            if (!z.name.StartsWith("Zone ") || z.name == "Zone Atmosphere") continue;
            var f = z.Find("Floor").GetComponent<Renderer>().bounds;
            foreach (var (u, v) in new[] { (0.5f, 0.5f), (0.25f, 0.3f), (0.75f, 0.7f), (0.3f, 0.75f), (0.7f, 0.25f) })
                spots.Add((z.name, new Vector3(Mathf.Lerp(f.min.x, f.max.x, u), f.max.y + 4f, Mathf.Lerp(f.min.z, f.max.z, v))));
        }
        spots.Add(("Tunnel 1 mouth", new Vector3(1.6f, 1.5f, 9.5f)));
        spots.Add(("Hub east connector", new Vector3(10f, 0.6f, 1.5f)));
        int landed = 0, hazards = 0, skipped = 0;
        foreach (var (name, p) in spots)
        {
            if (Physics.CheckSphere(p, 0.5f, ~0, QueryTriggerInteraction.Ignore)) { skipped++; continue; } // starts inside rock
            var under = Physics.RaycastAll(p, Vector3.down, 8f, ~0, QueryTriggerInteraction.Collide).Any(h => h.collider.GetComponent<DamageZone>() != null);
            hp.Heal(hp.Max); int d0 = deaths; lastHazard = "";
            hp.TeleportTo(p);
            await Secs(2.5f);
            var at = pl.transform.position;
            var floorHit = Physics.RaycastAll(at + Vector3.up * 0.3f, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore)
                .Where(h => !h.collider.transform.IsChildOf(rigRoot)).OrderBy(h => h.distance).FirstOrDefault();
            if (deaths > d0 || under)
            {
                hazards++;
                sb.AppendLine($"HAZARD {name}: dropped at {p:0.0} onto {(under ? "a hazard zone" : lastHazard)} -> {(deaths > d0 ? "died + respawned at the Hub" : $"standing at {at:0.0}")}");
                continue;
            }
            bool fine = floorHit.collider != null && at.y > -100f && Mathf.Abs(at.y - (p.y - 4f)) < 6f;
            if (fine) landed++; ok &= fine;
            sb.AppendLine($"{(fine ? "PASS" : "FAIL")} {name}: dropped at {p:0.0} -> standing at {at:0.0} on {(floorHit.collider ? floorHit.collider.name : "nothing")}");
        }
        hp.Died -= died; hp.Damaged -= hurt;
        hp.Heal(hp.Max); hp.TeleportTo(home);
        return (ok ? "ALL PASS" : "SOME FAILED") + $" ({landed} drops landed on rock, {hazards} onto hazards, {skipped} spots inside rock skipped)\n" + sb;
    }
}
