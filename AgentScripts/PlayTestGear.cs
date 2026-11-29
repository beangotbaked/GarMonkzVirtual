using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Mining;
using GarMonkz.Networking;
using GarMonkz.Shop;
using TMPro;
using UnityEngine;

public static class PlayTestGear
{
    static async Task Secs(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    static bool InTray(Vector3 p) => p.x > 2.83f && p.x < 3.87f && p.z > 3.46f && p.z < 4.3f && p.y < -0.5f && p.y > -0.9f;
    static string V(Vector3 p) => $"({p.x:0.00},{p.y:0.00},{p.z:0.00})";
    const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;

    static void Buy(TechShopPanel shop, TechShopPanel.ItemKind kind, int level)
    {
        var items = (IList)typeof(TechShopPanel).GetField("items", NP).GetValue(shop);
        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i]; var t = it.GetType();
            if ((TechShopPanel.ItemKind)t.GetField("kind").GetValue(it) == kind && (int)t.GetField("level").GetValue(it) == level)
            {
                shop.Select(i);
                typeof(TechShopPanel).GetMethod("CompletePurchase", NP).Invoke(shop, null);
                return;
            }
        }
        throw new System.Exception("row not found " + kind + " " + level);
    }

    static string StateOf(TechShopPanel shop, TechShopPanel.ItemKind kind, int level)
    {
        var items = (IList)typeof(TechShopPanel).GetField("items", NP).GetValue(shop);
        foreach (var it in items)
        {
            var t = it.GetType();
            if ((TechShopPanel.ItemKind)t.GetField("kind").GetValue(it) != kind || (int)t.GetField("level").GetValue(it) != level) continue;
            var args = new object[] { it, 0, "" };
            var s = typeof(TechShopPanel).GetMethod("StateOf", NP).Invoke(shop, args);
            return s + " $" + args[1] + " (" + args[2] + ")";
        }
        return "?";
    }

    /// Drops 20 mixed gear items one at a time; each must reach the tray. Reports time and how many needed the fail-safe.
    public static async Task<string> Stress()
    {
        var sb = new StringBuilder(); var disp = ShopDispenser.Instance;
        foreach (var g in Object.FindObjectsByType<GearItem>(FindObjectsSortMode.None)) Object.Destroy(g.gameObject);
        await Secs(0.3f);
        int landed = 0, rescued = 0; float worst = 0f, total = 0f;
        for (int i = 0; i < 20; i++)
        {
            int kind = i % 4;
            if (kind <= 1) disp.DispensePickaxe(1 + (i * 3) % 7); else if (kind == 2) disp.DispenseBackpack(1 + i % 4); else disp.DispenseHeadlamp(1 + i % 3);
            float t0 = Time.realtimeSinceStartup; GearItem it = null; bool done = false;
            while (Time.realtimeSinceStartup - t0 < 7f)
            {
                it = Object.FindFirstObjectByType<GearItem>();
                if (it != null && InTray(it.transform.position) && it.GetComponent<Rigidbody>().linearVelocity.magnitude < 0.05f) { done = true; break; }
                await Task.Yield();
            }
            float dt = Time.realtimeSinceStartup - t0;
            if (done) { landed++; total += dt; worst = Mathf.Max(worst, dt); if (dt > 2.2f) { rescued++; sb.AppendLine($"  slow: {it.name} {dt:0.0}s"); } }
            else sb.AppendLine($"  drop {i} ({(it != null ? it.name : "none")}) NOT in tray after 7s at {(it != null ? V(it.transform.position) : "-")}");
            if (it != null) Object.Destroy(it.gameObject);
            await Task.Yield(); await Task.Yield();
        }
        sb.Insert(0, $"{landed}/20 reached the tray; avg {total / Mathf.Max(1, landed):0.0}s, worst {worst:0.0}s; {rescued} needed the stuck fail-safe\n");
        return sb.ToString();
    }

    public static async Task<string> Run()
    {
        var sb = new StringBuilder();
        var e = PlayerEconomyManager.Instance; var shop = Object.FindFirstObjectByType<TechShopPanel>(); var disp = ShopDispenser.Instance;
        var hands = Object.FindObjectsByType<GorillaHand>(FindObjectsSortMode.None);
        var right = hands.First(h => h.IsRightHand); var left = hands.First(h => !h.IsRightHand);
        var lamp = HeadlampController.Instance; var socket = BackpackInventory.Local;
        bool ok = true;
        void Check(bool c, string what) { sb.AppendLine((c ? "PASS " : "FAIL ") + what); ok &= c; }

        await Secs(4.5f); // starter gear falls down the chute
        var picks = Object.FindObjectsByType<PickaxeItem>(FindObjectsSortMode.None);
        sb.AppendLine($"start: owned T{e.PickaxeTier}, holding T{e.EquippedPickaxeTier}, bag Lv{e.BackpackLevel} cap {e.BagCapacity}, lamp Lv{lamp.Level}; pickaxes: {string.Join(" ", picks.Select(p => p.name + V(p.transform.position)))}");
        Check(e.EquippedPickaxeTier == 0 && left.Held == null && right.Held == null, "new player: hands empty");
        Check(Object.FindObjectsByType<PickaxeVisual>(FindObjectsSortMode.None).All(v => v.GetComponentInParent<PickaxeItem>() != null || v.transform.root.name != "Gorilla Rig"), "no pickaxe mounted on the rig");
        Check(e.BackpackLevel == 0 && e.BagCapacity == 0 && !e.TryStore(ChunkType.Ore), "no backpack, nothing can be stored");
        Check(Object.FindObjectsByType<HazardScannerGadget>(FindObjectsSortMode.None).Length == 0, "no Hazard Scanner given at start");
        Check(e.PickaxeTier == 1 && picks.Length == 1 && picks[0].Tier == 1 && InTray(picks[0].transform.position), "free Wooden Pickaxe (T1) dropped into the catch tray");
        sb.AppendLine("  T1 row: " + StateOf(shop, TechShopPanel.ItemKind.Pickaxe, 1) + " | T2 row: " + StateOf(shop, TechShopPanel.ItemKind.Pickaxe, 2));

        typeof(PlayerEconomyManager).GetProperty("Money").GetSetMethod(true).Invoke(e, new object[] { 5000 });

        // ---- pickaxe swap
        right.transform.position = picks[0].transform.position; Physics.SyncTransforms();
        Check(right.GrabNearest() && e.EquippedPickaxeTier == 1 && e.EquippedPickaxeHand == 2, "grab Wooden Pickaxe with right hand -> equipped T1");
        await Secs(0.4f);
        Check(picks[0].IsHeld && e.EquippedPickaxeTier == 1, "pickaxe stays in hand after grip is let go (sticky tool)");
        float t0 = Time.realtimeSinceStartup;
        Buy(shop, TechShopPanel.ItemKind.Pickaxe, 2);
        Check(e.PickaxeTier == 2 && e.EquippedPickaxeTier == 1 && e.Money == 4960, "buy Metal Pickaxe T2 ($40): owned, NOT auto-equipped");
        PickaxeItem p2 = null;
        while (Time.realtimeSinceStartup - t0 < 8f) { p2 = Object.FindObjectsByType<PickaxeItem>(FindObjectsSortMode.None).FirstOrDefault(p => p.Tier == 2); if (p2 != null && InTray(p2.transform.position) && p2.GetComponent<Rigidbody>().linearVelocity.magnitude < 0.05f) break; await Task.Yield(); }
        Check(p2 != null && InTray(p2.transform.position), $"T2 pickaxe tumbled down the chute into the tray ({Time.realtimeSinceStartup - t0:0.0}s, at {V(p2 != null ? p2.transform.position : Vector3.zero)})");
        right.ReleaseHeld(); // second grip squeeze = drop
        Check(e.EquippedPickaxeTier == 0 && !picks[0].IsHeld, "squeeze again: old pickaxe dropped, hands empty");
        right.transform.position = p2.transform.position; Physics.SyncTransforms();
        Check(right.GrabNearest() && e.EquippedPickaxeTier == 2, "grab the Metal Pickaxe from the tray -> equipped T2");
        var miner = p2.GetComponentInChildren<PickaxeMiner>();
        Check(miner.Tier == 2 && miner.CurrentDamage == 2, "held pickaxe mines with its own tier (T2, 2 dmg)");
        await Secs(1.0f);
        var gear = Object.FindObjectsByType<NetworkPlayerGear>(FindObjectsSortMode.None);
        sb.AppendLine("  network gear objects: " + gear.Length + (gear.Length > 0 ? " -> synced PickaxeTier " + gear[0].PickaxeTier + " hand " + gear[0].PickaxeHand + " bag " + gear[0].BackpackLevel : " (no Fusion session in editor)"));
        right.ReleaseHeld();

        // ---- backpack Lv1
        t0 = Time.realtimeSinceStartup;
        Buy(shop, TechShopPanel.ItemKind.Backpack, 1);
        Check(e.OwnedBackpackLevel == 1 && e.BackpackLevel == 0 && e.BagCapacity == 0, "buy Backpack Lv1: owned, NOT worn (still 0 slots)");
        BackpackItem b1 = null;
        while (Time.realtimeSinceStartup - t0 < 8f) { b1 = Object.FindObjectsByType<BackpackItem>(FindObjectsSortMode.None).FirstOrDefault(b => b.Level == 1); if (b1 != null && InTray(b1.transform.position) && b1.GetComponent<Rigidbody>().linearVelocity.magnitude < 0.05f) break; await Task.Yield(); }
        Check(b1 != null && InTray(b1.transform.position), $"Backpack Lv1 slid out into the tray ({Time.realtimeSinceStartup - t0:0.0}s)");
        left.transform.position = b1.transform.position; Physics.SyncTransforms();
        Check(left.GrabNearest(), "grab backpack with left hand");
        left.transform.position = socket.transform.position + Vector3.up * 0.05f; Physics.SyncTransforms();
        left.ReleaseHeld(); // let go over the shoulder
        await Secs(0.2f);
        Check(e.BackpackLevel == 1 && e.BagCapacity == 10 && !GearItem.Exists<BackpackItem>(1), "bring it over the shoulder -> snaps onto the back socket (Lv1, cap 10)");
        int stored = 0; for (int i = 0; i < 14; i++) if (e.TryStore(ChunkType.Ore)) stored++;
        var counter = (TMP_Text)typeof(BackpackInventory).GetField("counterText", NP).GetValue(socket);
        Check(stored == 10 && e.IsBagFull, $"Lv1 cap enforced: stored {stored}/14 offered");
        Check(counter.text.Contains("BAG FULL!") && counter.text.Contains("10 / 10"), "counter shows: " + counter.text.Replace("\n", " | "));
        e.SellBag(out _);
        Check(counter.text == "0 / 10", "counter after selling: " + counter.text);

        // ---- backpack Lv2 swap
        t0 = Time.realtimeSinceStartup;
        Buy(shop, TechShopPanel.ItemKind.Backpack, 2);
        BackpackItem b2 = null;
        while (Time.realtimeSinceStartup - t0 < 8f) { b2 = Object.FindObjectsByType<BackpackItem>(FindObjectsSortMode.None).FirstOrDefault(b => b.Level == 2); if (b2 != null && InTray(b2.transform.position) && b2.GetComponent<Rigidbody>().linearVelocity.magnitude < 0.05f) break; await Task.Yield(); }
        Check(e.BackpackLevel == 1 && b2 != null && InTray(b2.transform.position), "buy Lv2: drops into tray, still wearing Lv1");
        left.transform.position = b2.transform.position; Physics.SyncTransforms(); left.GrabNearest();
        left.transform.position = socket.transform.position; Physics.SyncTransforms(); left.ReleaseHeld();
        await Secs(0.3f);
        var dropped = Object.FindObjectsByType<BackpackItem>(FindObjectsSortMode.None).FirstOrDefault(b => b.Level == 1);
        Check(e.BackpackLevel == 2 && e.BagCapacity == 20 && dropped != null, "wear Lv2 (cap 20); old Lv1 bag came off as a physical item");
        foreach (var (lvl, cap) in new[] { (3, 35), (4, 50) }) Check(e.BackpackCapacityAtLevel(lvl) == cap, $"Lv{lvl} cap = {cap}");

        // ---- scanner (purchase only)
        t0 = Time.realtimeSinceStartup;
        Buy(shop, TechShopPanel.ItemKind.Scanner, 0);
        HazardScannerGadget sc = null;
        while (Time.realtimeSinceStartup - t0 < 8f) { sc = Object.FindFirstObjectByType<HazardScannerGadget>(); if (sc != null && InTray(sc.transform.position) && sc.GetComponent<Rigidbody>().linearVelocity.magnitude < 0.05f) break; await Task.Yield(); }
        Check(sc != null && sc.GetComponent<DispensedItem>() != null && InTray(sc.transform.position) && !sc.IsHeld, "Hazard Scanner appears only after purchase, in the tray, not equipped");

        // ---- headlamp
        t0 = Time.realtimeSinceStartup;
        Buy(shop, TechShopPanel.ItemKind.Headlamp, 1);
        Check(lamp.OwnedLevel == 1 && lamp.Level == 0 && !lamp.SpotLight.enabled, "buy Headlamp Lv1: owned, NOT on the head");
        HeadlampItem h1 = null;
        while (Time.realtimeSinceStartup - t0 < 8f) { h1 = Object.FindFirstObjectByType<HeadlampItem>(); if (h1 != null && InTray(h1.transform.position) && h1.GetComponent<Rigidbody>().linearVelocity.magnitude < 0.05f) break; await Task.Yield(); }
        Check(h1 != null && InTray(h1.transform.position), "headlamp dropped into the tray");
        right.transform.position = h1.transform.position; Physics.SyncTransforms(); right.GrabNearest();
        right.transform.position = GorillaLocomotion.Player.Instance.headCollider.transform.position; Physics.SyncTransforms();
        typeof(HeadlampItem).GetMethod("TryWear", NP).Invoke(h1, null);
        Check(lamp.Level == 1 && right.Held == null, "hold lamp to head -> worn (Lv1)");

        // ---- reclaim + lost item recovery
        Object.Destroy(p2.gameObject);
        await Secs(1.2f);
        var st = StateOf(shop, TechShopPanel.ItemKind.Pickaxe, 2);
        Check(st.StartsWith("Reclaim"), "lost best pickaxe -> shop offers free re-dispense: " + st);
        dropped.transform.position = new Vector3(3f, -90f, 3f); dropped.GetComponent<Rigidbody>().position = dropped.transform.position;
        await Secs(1.5f);
        Check(dropped != null && InTray(dropped.transform.position) || (dropped != null && dropped.transform.position.y > -1f), "item that fell out of the map returned to the tray: " + (dropped != null ? V(dropped.transform.position) : "gone"));

        sb.Insert(0, ok ? "ALL PASS\n" : "SOME FAILED\n");
        return sb.ToString();
    }

}
