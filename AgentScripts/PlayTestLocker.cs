using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Mining;
using GarMonkz.Shop;
using TMPro;
using UnityEditor;
using UnityEngine;

public static class PlayTestLocker
{
    static async Task Secs(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    static bool InLockerTray(Vector3 p) => p.x > -2.0f && p.x < -0.96f && p.z > 3.46f && p.z < 4.3f && p.y < -0.5f && p.y > -0.9f;
    static string V(Vector3 p) => $"({p.x:0.00},{p.y:0.00},{p.z:0.00})";
    const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;

    static GearItem GearAt(System.Type t, int level) => Object.FindObjectsByType<GearItem>(FindObjectsSortMode.None).FirstOrDefault(g => g.GetType() == t && g.Level == level);

    public static async Task<string> Run()
    {
        var sb = new StringBuilder(); bool ok = true;
        void Check(bool c, string what) { sb.AppendLine((c ? "PASS " : "FAIL ") + what); ok &= c; }
        var locker = StorageLocker.Instance; var panel = Object.FindFirstObjectByType<StorageLockerPanel>();
        var slot = Object.FindFirstObjectByType<DepositSlot>(); var bin = slot.GetComponent<BoxCollider>();
        var right = Object.FindObjectsByType<GorillaHand>(FindObjectsSortMode.None).First(h => h.IsRightHand);
        var shop = Object.FindFirstObjectByType<TechShopPanel>();
        Check(locker != null && panel != null && slot != null && locker.Chute != null, "locker, panel, deposit tray and withdraw chute present");
        Check(locker.TotalItems == 0 && panel.RowCount == 0, "fresh save: locker empty, panel lists nothing");
        var title = panel.transform.Find("Panel Canvas/Root/Header/Title").GetComponent<TMP_Text>().text;
        Check(title == "STORAGE LOCKER", "panel title: " + title);

        // ---- deposit a held pickaxe: hold it over the tray (nothing happens), then let go
        var pick = Object.FindObjectsByType<PickaxeItem>(FindObjectsSortMode.None).OrderBy(p => p.Tier).FirstOrDefault();
        Check(pick != null, "a pickaxe exists to deposit: " + (pick != null ? pick.name : "none"));
        int tier = pick.Tier;
        right.transform.position = pick.transform.position; Physics.SyncTransforms(); right.GrabNearest();
        right.transform.position = bin.bounds.center + Vector3.up * 0.05f; Physics.SyncTransforms();
        await Secs(0.4f);
        Check(pick != null && pick.IsHeld && locker.TotalItems == 0, "held over the tray: not taken while still in the hand");
        right.transform.position = bin.bounds.center + Vector3.up * 0.05f; Physics.SyncTransforms();
        right.ReleaseHeld();
        await Secs(0.5f);
        Check(pick == null && locker.CountOf(StoredKind.Pickaxe, tier) == 1, $"let go into the tray -> {PickaxeItem.TierName(tier)} Pickaxe stored (x{locker.CountOf(StoredKind.Pickaxe, tier)})");
        Check(slot.Deposits == 1 && panel.RowCount == 1, "count updated: 1 deposit, panel shows 1 row");

        // ---- deposit ores / crystals (dropped from above)
        var orePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Mining/Ore Chunk.prefab");
        var crystalPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Mining/Glowing Crystal Chunk.prefab");
        for (int i = 0; i < 3; i++) Object.Instantiate(orePrefab, bin.bounds.center + Vector3.up * (0.35f + i * 0.12f) + Vector3.right * (i - 1) * 0.15f, Random.rotation);
        for (int i = 0; i < 2; i++) Object.Instantiate(crystalPrefab, bin.bounds.center + Vector3.up * (0.4f + i * 0.12f) + Vector3.forward * (i - 0.5f) * 0.15f, Random.rotation);
        await Secs(1.5f);
        Check(locker.CountOf(StoredKind.Chunk, (int)ChunkType.Ore) == 3 && locker.CountOf(StoredKind.Chunk, (int)ChunkType.GlowingCrystal) == 2,
            $"dropped 3 ore + 2 crystals -> stacks Ore x{locker.CountOf(StoredKind.Chunk, (int)ChunkType.Ore)}, Crystal x{locker.CountOf(StoredKind.Chunk, (int)ChunkType.GlowingCrystal)}");
        Check(panel.RowCount == 3 && locker.TotalItems == 6, $"panel rows {panel.RowCount} (pickaxe, ore, crystal), total {locker.TotalItems}");

        // ---- gadgets: scanner deposit, lit dynamite refused
        typeof(PlayerEconomyManager).GetProperty("Money").GetSetMethod(true).Invoke(PlayerEconomyManager.Instance, new object[] { 5000 });
        var scannerPrefab = (GameObject)typeof(TechShopPanel).GetField("scannerPrefab", NP).GetValue(shop);
        var dynPrefab = (GameObject)typeof(TechShopPanel).GetField("dynamitePrefab", NP).GetValue(shop);
        ShopDispenser.Instance.Dispense(scannerPrefab); ShopDispenser.Instance.Dispense(dynPrefab);
        await Secs(3f);
        var scanner = Object.FindFirstObjectByType<HazardScannerGadget>();
        var tnt = Object.FindFirstObjectByType<Dynamite>();
        scanner.transform.position = bin.bounds.center + Vector3.up * 0.3f; scanner.GetComponent<Rigidbody>().position = scanner.transform.position;
        await Secs(1f);
        Check(locker.CountOf(StoredKind.Scanner, 0) == 1, "Hazard Scanner dropped in -> stored");
        tnt.LightFuse();
        Check(!StorageLocker.Identify(tnt.gameObject, out _, out _, out string why) && why != null, "lit dynamite is refused: \"" + why + "\"");
        Object.Destroy(tnt.gameObject);

        // ---- withdraw (the hold pad's completion) -> drops out of the locker chute
        var json = PlayerPrefs.GetString(StorageLocker.SaveKey, "");
        Check(json.Contains("\"count\":3") && json.Length > 20, "saved to PlayerPrefs as JSON: " + json);
        int oreIdx = Enumerable.Range(0, panel.RowCount).First(i => locker.Entries[i].kind == StoredKind.Chunk && locker.Entries[i].level == (int)ChunkType.Ore);
        panel.Select(oreIdx);
        typeof(StorageLockerPanel).GetMethod("CompleteWithdraw", NP).Invoke(panel, null);
        Check(locker.CountOf(StoredKind.Chunk, (int)ChunkType.Ore) == 2, "withdraw 1 ore: stack now x2");
        float t0 = Time.realtimeSinceStartup; OreChunk got = null;
        while (Time.realtimeSinceStartup - t0 < 6f)
        {
            got = Object.FindObjectsByType<OreChunk>(FindObjectsSortMode.None).FirstOrDefault(c => c.GetComponent<DispensedItem>() != null);
            if (got != null && InLockerTray(got.transform.position) && got.GetComponent<Rigidbody>().linearVelocity.magnitude < 0.05f) break;
            await Task.Yield();
        }
        Check(got != null && InLockerTray(got.transform.position), $"ore dropped out of the locker chute into its tray ({Time.realtimeSinceStartup - t0:0.0}s, at {V(got != null ? got.transform.position : Vector3.zero)})");
        int pickIdx = Enumerable.Range(0, panel.RowCount).First(i => locker.Entries[i].kind == StoredKind.Pickaxe);
        panel.Select(pickIdx);
        typeof(StorageLockerPanel).GetMethod("CompleteWithdraw", NP).Invoke(panel, null);
        t0 = Time.realtimeSinceStartup; GearItem back = null;
        while (Time.realtimeSinceStartup - t0 < 6f)
        {
            back = GearAt(typeof(PickaxeItem), tier);
            if (back != null && InLockerTray(back.transform.position) && back.GetComponent<Rigidbody>().linearVelocity.magnitude < 0.05f) break;
            await Task.Yield();
        }
        Check(back != null && InLockerTray(back.transform.position) && locker.CountOf(StoredKind.Pickaxe, tier) == 0, $"withdrew the pickaxe: it slid out into the locker tray ({Time.realtimeSinceStartup - t0:0.0}s) and the row is gone");
        right.transform.position = back.transform.position; Physics.SyncTransforms();
        Check(right.GrabNearest() && PlayerEconomyManager.Instance.EquippedPickaxeTier == tier, "grab it again -> equipped");

        // put it back for the persistence check
        right.transform.position = bin.bounds.center + Vector3.up * 0.05f; Physics.SyncTransforms(); right.ReleaseHeld();
        await Secs(0.5f);
        Check(locker.CountOf(StoredKind.Pickaxe, tier) == 1, "pickaxe deposited again (for the restart check)");
        sb.AppendLine("locker before restart: " + string.Join(", ", locker.Entries.Select(e => StorageLocker.DisplayName(e) + " x" + e.count)));
        sb.Insert(0, ok ? "ALL PASS\n" : "SOME FAILED\n");
        return sb.ToString();
    }

    /// Run in a fresh Play session: stored items must have been reloaded.
    public static async Task<string> AfterRestart()
    {
        await Secs(2.5f);
        var locker = StorageLocker.Instance; var panel = Object.FindFirstObjectByType<StorageLockerPanel>();
        var list = string.Join(", ", locker.Entries.Select(e => StorageLocker.DisplayName(e) + " x" + e.count));
        bool ok = locker.TotalItems == 6 && panel.RowCount == 4 && locker.CountOf(StoredKind.Chunk, (int)ChunkType.Ore) == 2;
        var stored = locker.Entries.First(e => e.kind == StoredKind.Pickaxe);
        var dupes = Object.FindObjectsByType<PickaxeItem>(FindObjectsSortMode.None).Count(p => p.Tier == stored.level);
        return (ok ? "PASS" : "FAIL") + " after restart the locker still holds: " + list + $" (panel rows {panel.RowCount})\n"
             + (dupes == 0 || stored.level != PlayerEconomyManager.Instance.PickaxeTier ? "PASS" : "FAIL") + $" stored best pickaxe is not re-dispensed by the shop at start (T{stored.level} copies in world: {dupes}, owned T{PlayerEconomyManager.Instance.PickaxeTier})";
    }
}
