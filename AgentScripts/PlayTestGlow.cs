using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Mining;
using GarMonkz.Networking;
using GarMonkz.Shop;
using GarMonkz.Survival;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class PlayTestGlow
{
    static async Task Secs(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string what) { sb.AppendLine((c ? "PASS " : "FAIL ") + what); ok &= c; }
    static void HeadTo(Vector3 head)
    {
        var p = GorillaLocomotion.Player.Instance; var h = PlayerHealth.Local;
        h.TeleportTo(p.transform.position + (head - p.headCollider.transform.position));
    }

    // ---------------- 1. dark caves + glow ----------------
    public static async Task<string> Glow()
    {
        sb = new StringBuilder(); ok = true;
        var fx = CaveGlowFX.Instance;
        Check(fx != null && CaveGlowFX.RegisteredGlowLights >= 100, "glow FX present, " + CaveGlowFX.RegisteredGlowLights + " crystal/ore glow lights registered");
        HeadTo(new Vector3(2.1f, -1.0f, 24.3f)); // Zone 2 room
        await Secs(3.5f);
        Check(CaveGlowFX.ActiveGlowLights > 0 && CaveGlowFX.ActiveGlowLights <= 12, "light budget in Zone 2: " + CaveGlowFX.ActiveGlowLights + " lit (max 12)");
        Check(RenderSettings.ambientLight.maxColorComponent < 0.08f && RenderSettings.fog && RenderSettings.fogDensity > 0.03f, $"Zone 2 is dark: ambient {RenderSettings.ambientLight}, fog {RenderSettings.fogDensity:0.000}");
        var vol = Object.FindFirstObjectByType<Volume>();
        Check(vol != null && vol.isGlobal && vol.sharedProfile.TryGet<Bloom>(out var bloom) && bloom.active && bloom.intensity.value > 0f, "global bloom volume active");
        var cam = GorillaLocomotion.Player.Instance.headCollider.GetComponent<Camera>();
        Check(cam.GetUniversalAdditionalCameraData().renderPostProcessing, "player camera renders post-processing");
        int lightsBefore = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Count(l => l.enabled);
        var p = GorillaLocomotion.Player.Instance.headCollider.transform.position + GorillaLocomotion.Player.Instance.headCollider.transform.forward * 0.8f;
        CaveGlowFX.Burst(p, new Color(0.35f, 0.9f, 1f), 40, 4f);
        CaveGlowFX.Sparks(p, new Color(1f, 0.7f, 0.3f), 20);
        await Secs(0.12f);
        var sparks = fx.transform.Find("Mining Sparks").GetComponent<ParticleSystem>();
        int lightsDuring = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Count(l => l.enabled);
        Check(sparks.particleCount > 0 && sparks.lights.enabled && lightsDuring > lightsBefore, $"sparks/burst: {sparks.particleCount} particles, enabled lights {lightsBefore} -> {lightsDuring} (particle lights + flash)");
        var motes = GameObject.Find("Cave Map/Zone Atmosphere").GetComponentsInChildren<ParticleSystem>();
        Check(motes.All(m => m.lights.enabled && m.lights.maxLights <= 3), $"{motes.Length} floating mote systems carry lights (<=3 each)");
        sb.Insert(0, ok ? "ALL PASS\n" : "SOME FAILED\n");
        return sb.ToString();
    }

    // ---------------- 2. lantern ----------------
    public static async Task<string> Lantern()
    {
        sb = new StringBuilder(); ok = true;
        var e = PlayerEconomyManager.Instance; var shop = Object.FindFirstObjectByType<TechShopPanel>();
        typeof(PlayerEconomyManager).GetProperty("Money").GetSetMethod(true).Invoke(e, new object[] { 500 });
        var items = (System.Collections.IList)typeof(TechShopPanel).GetField("items", NP).GetValue(shop);
        int idx = -1; for (int i = 0; i < items.Count; i++) if ((TechShopPanel.ItemKind)items[i].GetType().GetField("kind").GetValue(items[i]) == TechShopPanel.ItemKind.Lantern) idx = i;
        Check(idx >= 0, "Crystal Lantern row in the Tech Shop");
        shop.Select(idx);
        typeof(TechShopPanel).GetMethod("CompletePurchase", NP).Invoke(shop, null);
        Check(e.Money == 480, "bought for $20 (money " + e.Money + ")");
        CrystalLantern lantern = null; float t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 5f) { lantern = Object.FindFirstObjectByType<CrystalLantern>(); if (lantern != null && lantern.transform.position.z < 4.1f && lantern.GetComponent<Rigidbody>().linearVelocity.magnitude < 0.05f) break; await Task.Yield(); }
        Check(lantern != null && lantern.transform.position.x > 2.8f && lantern.transform.position.x < 3.9f && lantern.transform.position.y < -0.5f, "lantern dropped out of the shop chute into the tray at " + lantern?.transform.position);
        Check(!lantern.IsThrown && lantern.LightRange < 2f, $"in the tray: dim idle glow (range {lantern.LightRange:0.0})");

        // grab it, then throw it down into Zone 3's dark room
        var right = Object.FindObjectsByType<GorillaHand>(FindObjectsSortMode.None).First(h => h.IsRightHand);
        right.transform.position = lantern.transform.position; Physics.SyncTransforms();
        Check(right.GrabNearest() && lantern.IsHeld, "grabbed the lantern");
        var throwFrom = new Vector3(2.1f, -2.4f, 36.7f); // high in Zone 3, above the floor
        HeadTo(throwFrom + Vector3.up * 0.2f);
        right.transform.position = throwFrom; Physics.SyncTransforms();
        right.ReleaseHeld();
        var rb = lantern.GetComponent<Rigidbody>();
        rb.position = throwFrom; rb.linearVelocity = new Vector3(0.6f, -5f, 0.8f);
        t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 4f && !lantern.IsStuck) await Task.Yield();
        await Secs(1.2f);
        Check(lantern.IsThrown && lantern.IsStuck && rb.isKinematic, "thrown: it hit rock and stuck at " + lantern.transform.position + " (dropped from " + throwFrom + ")");
        Check(lantern.LightRange > 7f, $"stuck: bright {ColorUtility.ToHtmlStringRGB(lantern.GlowColor)} light, range {lantern.LightRange:0.0} m");
        Check(lantern.Reveals > 0, "revealed " + lantern.Reveals + " nearby hazards / ore nodes through the rock");
        right.transform.position = lantern.transform.position; Physics.SyncTransforms();
        Check(right.GrabNearest() && !lantern.IsStuck, "can be pulled off the rock and re-thrown");
        right.ReleaseHeld();
        sb.Insert(0, ok ? "ALL PASS\n" : "SOME FAILED\n");
        return sb.ToString();
    }

    // ---------------- 3. co-op mega-geode ----------------
    public static async Task<string> Geode()
    {
        sb = new StringBuilder(); ok = true;
        Check(MegaGeode.All.Count == 4, "4 Mega-Geodes in the scene (zones " + string.Join(",", MegaGeode.All.Select(g => g.Zone)) + ")");
        var g = MegaGeode.All.First(x => x.Zone == 3);
        var dir = MegaGeodeDirector.Instance;
        bool online = dir != null && dir.Object != null && dir.HasStateAuthority;
        sb.AppendLine(online ? "  online: Fusion Shared session, this client is the director's state authority (master client)" : "  OFFLINE: no director - using the geode's local simulation");
        HeadTo(g.transform.position + g.transform.forward * 1.6f + Vector3.up * 0.9f);
        await Secs(0.6f);
        int hp0 = g.Health;
        Check(hp0 == g.MaxHealth && !g.ShieldDown, $"full health {hp0}/{g.MaxHealth}, shield up");

        // solo swing -> shield blocks
        g.ReceiveHit(5, 4, g.transform.position + Vector3.up * 0.5f + g.transform.forward * 0.6f);
        await Secs(0.4f);
        Check(g.Health == hp0 && g.LastResult == 0, "solo swing is blocked by the shimmering shield (HP " + g.Health + ")");

        // a second player swinging within 2 s -> damage
        int dmg = online ? dir.ApplyHit(g.Index, 77, 5, -1) : g.LocalHit(77, 5, -1);
        await Secs(0.4f);
        Check(dmg == 5 && g.Health == hp0 - 5 && g.LastResult == 1 && g.ShieldDown, $"2nd player within 2 s -> co-op hit for 5 (HP {g.Health}), shield down");

        // after the window, solo again is blocked
        await Secs(2.3f);
        int hp1 = g.Health;
        g.ReceiveHit(5, 4, g.transform.position + Vector3.up * 0.5f + g.transform.forward * 0.6f);
        await Secs(0.4f);
        Check(g.Health == hp1 && g.LastResult == 0, "2 s later a lone swing is blocked again");

        // both purple stars within 0.5 s -> star combo x3
        g.ReceiveHit(5, 4, g.Stars[0].position);
        g.ReceiveHit(5, 4, g.Stars[1].position);
        await Secs(0.4f);
        Check(g.Health == hp1 - 15 && g.LastResult == 2, $"striking both stars at once -> STAR STRIKE x3 = 15 (HP {g.Health})");

        // finish it with co-op hits -> shatter + crystal shower for the nearby local player
        int chunksBefore = Object.FindObjectsByType<OreChunk>(FindObjectsSortMode.None).Length;
        int guard = 0;
        while (g.Health > 0 && guard++ < 40)
        {
            if (online) { dir.ApplyHit(g.Index, 77, 8, -1); dir.ApplyHit(g.Index, 78, 8, -1); }
            else { g.LocalHit(77, 8, -1); g.LocalHit(78, 8, -1); }
            await Task.Yield();
        }
        await Secs(0.8f);
        int chunksAfter = Object.FindObjectsByType<OreChunk>(FindObjectsSortMode.None).Length;
        Check(g.IsBroken && g.BreakCount == 1 && g.Showers == 1, "health reached 0 -> MEGA-GEODE SHATTERED (breaks " + g.BreakCount + ")");
        Check(chunksAfter - chunksBefore >= 14, $"crystal shower: {chunksAfter - chunksBefore} high-value chunks spawned for the nearby player");
        var body = g.transform.Find("Body"); var remnant = g.transform.Find("Remnant");
        Check(!body.gameObject.activeSelf && remnant.gameObject.activeSelf, "geode body gone, regrowing remnant shown");
        if (online) Check((dir.Regrow[g.Index].RemainingTime(dir.Runner) ?? 0f) > 200f, "networked regrow timer running (" + (dir.Regrow[g.Index].RemainingTime(dir.Runner) ?? 0f).ToString("0") + " s)");
        sb.Insert(0, ok ? "ALL PASS\n" : "SOME FAILED\n");
        return sb.ToString();
    }
}
