using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Mining;
using GarMonkz.Shop;
using GarMonkz.Survival;
using UnityEditor;
using UnityEngine;

public static class PlayTest3
{
    static async Task Seconds(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }

    static readonly string[] Keys =
    {
        "GarMonkz.Progress.XP", "GarMonkz.Progress.Lifetime", "GarMonkz.Progress.DeepestZone", "GarMonkz.Progress.MeteorBreaks", "GarMonkz.Progress.RiftBreaks",
        "GarMonkz.Progress.Trophy.0", "GarMonkz.Progress.Trophy.1", "GarMonkz.Progress.Trophy.2", "GarMonkz.Progress.Trophy.3", "GarMonkz.Progress.Trophy.4",
        "GarMonkz.ZoneDiscovered.1", "GarMonkz.ZoneDiscovered.2", "GarMonkz.ZoneDiscovered.3", "GarMonkz.ZoneDiscovered.4", "GarMonkz.ZoneDiscovered.5", "GarMonkz.ZoneDiscovered.6",
    };

    static void Shot(string name, Vector3 pos, Vector3 look)
    {
        var go = new GameObject("TestShotCam"); var cam = go.AddComponent<Camera>(); cam.fieldOfView = 75; cam.nearClipPlane = 0.02f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.01f, 0.01f, 0.015f);
        go.transform.position = pos; go.transform.LookAt(look);
        var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt; var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
        System.IO.File.WriteAllBytes("Screenshots/" + name + ".png", tex.EncodeToPNG());
        RenderTexture.active = null; cam.targetTexture = null; Object.Destroy(rt); Object.Destroy(go);
    }

    public static async Task<string> Run()
    {
        var sb = new StringBuilder();
        var saved = Keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? (int?)PlayerPrefs.GetInt(k) : null);
        var health = PlayerHealth.Local; var player = GorillaLocomotion.Player.Instance;
        var hub = GameObject.Find("Cave Map/Hub Room/Hub Respawn Point").transform.position;
        try
        {
            var econ = PlayerEconomyManager.Instance;
            sb.AppendLine($"prices: Ore ${econ.PriceOf(ChunkType.Ore)} -> Iron Ingot ${econ.PriceOf(ChunkType.IronIngot)}; Emerald ${econ.PriceOf(ChunkType.Emerald)} -> Cut Emerald ${econ.PriceOf(ChunkType.CutEmerald)}; Rift ${econ.PriceOf(ChunkType.RiftCore)} -> ${econ.PriceOf(ChunkType.CutRiftGem)}");

            // ---------- 1. Smelter: drop raw chunks into the hopper ----------
            var smelter = Object.FindFirstObjectByType<GeodeSmelter>();
            var hopper = smelter.transform.TransformPoint(new Vector3(0, 1.35f, 0));
            foreach (var path in new[] { "Assets/Prefabs/Mining/Ore Chunk.prefab", "Assets/Prefabs/Mining/Emerald Chunk.prefab", "Assets/Prefabs/Mining/Golden Shard Chunk.prefab" })
                Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path), hopper + Random.insideUnitSphere * 0.05f, Random.rotation);
            float t0 = Time.time;
            while (!smelter.IsBusy && Time.time - t0 < 4f) await Task.Yield();
            sb.AppendLine($"smelter busy after {Time.time - t0:0.00} s (fell into hopper), remaining {smelter.BusyRemaining:0.0} s");
            await Seconds(2.5f);
            Shot("forge_smelting", smelter.transform.position + new Vector3(-2.2f, 1.3f, -0.9f), smelter.transform.position + Vector3.up * 0.5f);
            while (smelter.IsBusy && Time.time - t0 < 12f) await Task.Yield();
            await Seconds(0.5f);
            var refined = Object.FindObjectsByType<OreChunk>(FindObjectsSortMode.None).Where(c => ChunkInfo.IsRefined(c.Type)).ToArray();
            sb.AppendLine($"smelt took {Time.time - t0:0.0} s total -> outputs: {string.Join(", ", refined.Select(c => ChunkInfo.DisplayName(c.Type)))}");
            sb.AppendLine("  outputs landed at: " + string.Join(" ", refined.Select(c => c.transform.position.ToString("0.0"))));
            // refined chunk into hopper -> bounced, not processed
            if (refined.Length > 0)
            {
                refined[0].transform.position = hopper; refined[0].GetComponent<Rigidbody>().linearVelocity = Vector3.zero;
                await Seconds(1.0f);
                sb.AppendLine($"  refined chunk dropped back in -> queued={smelter.Queued} busy={smelter.IsBusy} still exists={refined[0] != null}");
            }

            // ---------- 2. Resonance pulse in Zone 3 ----------
            var zone3 = GameObject.Find("Cave Map/Zone 3 - Amethyst Geode Rift/Floor").GetComponent<Renderer>().bounds.center + Vector3.up * 1.6f;
            health.TeleportTo(zone3);
            await Seconds(0.3f);
            var pulse = CrystalResonancePulse.Instance;
            // wrist button tap by the right fingertip
            var rightTip = Object.FindObjectsByType<PokeTip>(FindObjectsSortMode.None).First(t => t.Hand != null && t.Hand.IsRightHand);
            typeof(CrystalResonancePulse).GetMethod("OnTriggerEnter", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(pulse, new object[] { rightTip.GetComponent<Collider>() });
            sb.AppendLine($"wrist tap -> pulses={pulse.Pulses}, crystals highlighted={pulse.LastHighlighted}, ready again={pulse.IsReady}");
            bool second = pulse.TryPulse(zone3);
            sb.AppendLine($"immediate 2nd pulse allowed={second} (6 s cooldown)");
            await Seconds(0.9f);
            sb.AppendLine($"glow shells active mid-wave: {HighlightGlow.ActiveCount}");
            Shot("resonance_pulse", zone3 + new Vector3(0, 1.5f, -2.5f), zone3 + new Vector3(0, -1f, 4f));
            await Seconds(5.5f);
            CrystalResonancePulse.TrySlam(zone3 + Vector3.down * 1.5f, true);
            sb.AppendLine($"pickaxe slam after cooldown -> pulses={pulse.Pulses}");

            // ---------- 3. Hazard scanner in Zone 4 ----------
            var dispenser = Object.FindFirstObjectByType<ShopDispenser>();
            var scannerGo = dispenser.Dispense(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Shop/Hazard Scanner.prefab"));
            var scanner = scannerGo.GetComponent<HazardScannerGadget>();
            await Seconds(0.5f);
            sb.AppendLine($"scanner dispensed at {scannerGo.transform.position.ToString("0.0")} (chute {dispenser.SpawnPoint.position.ToString("0.0")})");
            var hand = Object.FindObjectsByType<GorillaHand>(FindObjectsSortMode.None).First(h => h.IsRightHand);
            var z4 = GameObject.Find("Cave Map/Zone 4 - Molten Magma Chasm").transform;
            var gallery = GameObject.Find("Cave Map/Tunnel 5b - Rift Gallery/Floor").GetComponent<Renderer>().bounds.center + Vector3.up * 1.4f;
            health.TeleportTo(gallery);
            await Seconds(0.6f);
            scannerGo.transform.position = hand.transform.position; scanner.Grab(hand);
            bool scanned = scanner.TryScan();
            sb.AppendLine($"scan in the Rift Gallery: ok={scanned}, zone={scanner.LastZone} ({HazardScannerGadget.ZoneThemes[scanner.LastZone]}), hazards found={scanner.LastFound}, charges left={scanner.Charges}, can scan again now={scanner.CanScan}");
            await Seconds(0.8f);
            var z4c = z4.Find("Floor").GetComponent<Renderer>().bounds.center;
            Shot("hazard_scan_zone4", gallery + new Vector3(1.5f, 0.6f, -0.5f), z4c + new Vector3(2f, 0f, 0f));
            var z6 = GameObject.Find("Cave Map/Zone 6 - Core Titan Vault/Floor").GetComponent<Renderer>().bounds.center + Vector3.up * 1.6f;
            health.TeleportTo(z6); await Seconds(3f);
            scannerGo.transform.position = hand.transform.position;
            scanner.TryScan();
            sb.AppendLine($"scan in Zone 6: zone={scanner.LastZone} ({HazardScannerGadget.ZoneThemes[scanner.LastZone]}) color={scanner.LastColor} found={scanner.LastFound} charges={scanner.Charges}");
            await Seconds(0.8f);
            Shot("hazard_scan_zone6", z6 + new Vector3(0, 1.2f, -4.5f), z6 + new Vector3(0, -1f, 3f));
            scanner.Release(Vector3.zero);

            var panel = Object.FindFirstObjectByType<TechShopPanel>();
            var rows = panel.GetComponentsInChildren<RectTransform>(true).Where(r => r.name.StartsWith("Row - ")).Select(r => r.name).ToArray();
            sb.AppendLine("shop rows include scanner: " + rows.Any(r => r.Contains("Hazard Scanner")) + " (" + panel.ItemCount + " items)");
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
