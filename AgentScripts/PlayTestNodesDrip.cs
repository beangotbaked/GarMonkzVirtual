using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Mining;
using GarMonkz.Survival;
using UnityEngine;

/// Play Mode: crystal / ore node formations (light, shimmer, break -> dark cracked base, respawn -> regrow),
/// Mega-Geode light off when shattered, and ceiling dripstones triggering from any height in every zone.
public static class PlayTestNodesDrip
{
    const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;
    static async Task Secs(float s) { float e = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < e) await Task.Yield(); }
    static async Task Frames(int n) { for (int i = 0; i < n; i++) { int f = Time.frameCount; while (Time.frameCount == f) await Task.Yield(); } }
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string w) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + w); }

    static void Snap(string file, Vector3 from, Vector3 at)
    {
        var main = Camera.main; var go = new GameObject("Snap Cam"); var cam = go.AddComponent<Camera>(); cam.cullingMask = main.cullingMask; cam.fieldOfView = 55f; cam.nearClipPlane = 0.02f; cam.clearFlags = main.clearFlags; cam.backgroundColor = main.backgroundColor;
        go.transform.position = from; go.transform.LookAt(at);
        var rt = new RenderTexture(640, 480, 24); cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
        var tex = new Texture2D(640, 480, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 640, 480), 0, 0); tex.Apply(); RenderTexture.active = null;
        System.IO.File.WriteAllBytes("Screenshots/" + file, tex.EncodeToPNG()); cam.targetTexture = null; Object.Destroy(rt); Object.Destroy(tex); Object.Destroy(go);
    }

    public static async Task<string> Run()
    {
        sb = new StringBuilder(); ok = true;
        var pl = GorillaLocomotion.Player.Instance; var hp = PlayerHealth.Local; var head = pl.headCollider.transform;
        var block = new MaterialPropertyBlock();

        // ================================================================ nodes
        var nodes = Object.FindObjectsByType<OreNode>(FindObjectsSortMode.None);
        foreach (var n in nodes.GroupBy(n => n.name.Split(' ')[0]).Select(g => g.First()).OrderBy(n => n.name))
        {
            var f = n.GetComponentInChildren<NodeFormation>(true);
            if (f == null) { Check(false, n.name + ": no NodeFormation"); continue; }
            var light = f.GlowLight; var crystals = n.transform.Find("Visual/Crystals") ?? n.transform.Find("Visual/Ore");
            var stubs = n.transform.Find("Visual/Broken Stubs"); var baseR = (Renderer[])typeof(NodeFormation).GetField("baseRenderers", NP).GetValue(f);
            var sparkles = (ParticleSystem)typeof(NodeFormation).GetField("sparkles", NP).GetValue(f);
            float i0 = float.MaxValue, i1 = 0f; float te = Time.realtimeSinceStartup + 1.2f;
            while (Time.realtimeSinceStartup < te) { if (light != null) { i0 = Mathf.Min(i0, light.intensity); i1 = Mathf.Max(i1, light.intensity); } await Task.Yield(); }
            bool lit = light == null || (light.enabled && i1 > 0.5f && i1 - i0 > 0.01f);
            typeof(OreNode).GetField("respawnSeconds", NP).SetValue(n, 1.5f);
            n.TakeHit(9999); await Frames(2);
            baseR[0].GetPropertyBlock(block); var dark = block.GetColor("_BaseColor");
            var orig = baseR[0].sharedMaterial.GetColor("_BaseColor");
            bool brokenOk = n.IsBroken && !crystals.gameObject.activeSelf && stubs.gameObject.activeSelf && baseR[0].enabled && dark.grayscale < orig.grayscale * 0.6f
                            && (light == null || !light.enabled) && (sparkles == null || sparkles.particleCount == 0) && !n.GetComponent<Collider>().enabled;
            if (n.name.StartsWith("Emerald")) Snap("node_broken.png", n.transform.position + new Vector3(0.9f, 1.0f, 0.9f), n.transform.position + Vector3.up * 0.3f);
            await Secs(1.9f);
            bool back = !n.IsBroken && crystals.gameObject.activeSelf && !stubs.gameObject.activeSelf && (light == null || light.enabled) && n.GetComponent<Collider>().enabled;
            float growing = f.Grow01; await Secs(1.1f);
            bool full = f.Grow01 >= 1f && (light == null || light.intensity > 0.5f);
            if (n.name.StartsWith("Emerald")) Snap("node_restored.png", n.transform.position + new Vector3(0.9f, 1.0f, 0.9f), n.transform.position + Vector3.up * 0.3f);
            Check(lit && brokenOk && back && growing < 1f && full,
                $"{n.name.Split(' ')[0]}: {(light != null ? $"light {ColorUtility.ToHtmlStringRGB(light.color)} shimmering ({i0:0.00}->{i1:0.00})" : "no light (plain ore)")}; broken -> crystals/ore gone, light+sparkles off, dark cracked base ({orig.grayscale:0.00}->{dark.grayscale:0.00}); respawn -> regrows smoothly");
        }

        // ================================================================ mega-geode light off when shattered
        var geode = Object.FindObjectsByType<MegaGeode>(FindObjectsSortMode.None).First();
        var coreLight = (Light)typeof(MegaGeode).GetField("coreLight", NP).GetValue(geode);
        var spires = geode.GetComponentsInChildren<Transform>(true).First(t => t.name == "Infused Crystal Spires");
        // the live network director re-applies the real state every frame, so evaluate the visuals in the same frame
        var upd = typeof(MegaGeode).GetMethod("Update", NP);
        geode.ApplyNetworkState(0, 1, 0f, 30f); upd.Invoke(geode, null);
        bool off = !coreLight.enabled && !spires.gameObject.activeInHierarchy;
        geode.ApplyNetworkState(geode.MaxHealth, 1, 0f, 0f); upd.Invoke(geode, null);
        Check(off && coreLight.enabled && spires.gameObject.activeInHierarchy, $"{geode.name}: shattered -> core light OFF + spires hidden; regrown -> light + spires back");

        // ================================================================ dripstones, one per zone
        var drips = Object.FindObjectsByType<FallingDripstone>(FindObjectsSortMode.None);
        foreach (var d in drips.GroupBy(x => x.name.Substring(0, x.name.LastIndexOf(')') + 1)).Select(g => g.OrderByDescending(x => x.FloorDistance).FirstOrDefault(x => !Physics.SphereCast(x.transform.position + Vector3.down * 0.6f, 0.2f, Vector3.down, out _, x.FloorDistance - 2.5f, 1, QueryTriggerInteraction.Ignore)) ?? g.First()).OrderBy(x => x.name))
        {
            typeof(PlayerHealth).GetProperty("Current").GetSetMethod(true)?.Invoke(hp, new object[] { hp.Max });
            var col = d.GetComponent<BoxCollider>();
            var floorY = d.transform.position.y - d.FloorDistance;
            var oldPos = d.transform.position;
            hp.TeleportTo(new Vector3(d.transform.position.x, floorY + 1.0f, d.transform.position.z)); await Frames(3);
            var shift = new Vector3(d.transform.position.x - head.position.x, 0f, d.transform.position.z - head.position.z);
            pl.transform.position += shift; pl.GetComponent<Rigidbody>().position = pl.transform.position; await Frames(1);
            float below = d.transform.position.y - head.position.y;
            float t0 = Time.realtimeSinceStartup; while (d.State == FallingDripstone.DripState.Armed && Time.realtimeSinceStartup - t0 < 1.5f) await Task.Yield();
            bool warned = d.State == FallingDripstone.DripState.Warning; float warnAt = Time.realtimeSinceStartup - t0;
            float hp0 = hp.Current;
            t0 = Time.realtimeSinceStartup; while (d.State != FallingDripstone.DripState.Cooldown && Time.realtimeSinceStartup - t0 < 8f) { pl.transform.position += new Vector3(d.transform.position.x - head.position.x, 0f, d.transform.position.z - head.position.z); await Task.Yield(); }
            bool hit = hp.Current < hp0 && d.LastDamageDealt >= d.MinDamage && d.LastDamageDealt <= d.MaxDamage;
            // move away, wait for the respawn
            hp.TeleportTo(new Vector3(d.transform.position.x + 3f, floorY + 1.2f, d.transform.position.z));
            t0 = Time.realtimeSinceStartup; while (d.State != FallingDripstone.DripState.Armed && Time.realtimeSinceStartup - t0 < 9f) await Task.Yield();
            Physics.SyncTransforms();
            bool onRoof = Physics.Raycast(d.transform.position + Vector3.down * 0.05f, Vector3.up, 0.4f, 1, QueryTriggerInteraction.Ignore);
            var rb = d.RoofBounds; bool inZone = d.transform.position.x >= rb.min.x - 0.5f && d.transform.position.x <= rb.max.x + 0.5f && d.transform.position.z >= rb.min.z - 0.5f && d.transform.position.z <= rb.max.z + 0.5f;
            Check(warned && hit && d.State == FallingDripstone.DripState.Armed && onRoof && inZone && col.size.y >= d.FloorDistance - 0.01f,
                $"{d.name}: player {below:0.0} m below -> rattle after {warnAt:0.00}s, fell + hit for {d.LastDamageDealt} dmg ({d.MinDamage}-{d.MaxDamage}); respawned on its zone's roof {(d.transform.position - oldPos).magnitude:0.0} m away (column {col.size.y:0.0} m = drop {d.FloorDistance:0.0} m)");
        }
        typeof(PlayerHealth).GetProperty("Current").GetSetMethod(true)?.Invoke(hp, new object[] { hp.Max });
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }
}
