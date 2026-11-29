using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Mining;
using GarMonkz.Shop;
using TMPro;
using UnityEngine;

/// Play Mode: already-unlocked gear can be bought again (BUY AGAIN / REPLACE), the Wooden Pickaxe is always free,
/// progression locks stay, and the hold pad really completes a re-buy. Restores the player's save afterwards.
public static class PlayTestRebuy
{
    const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;
    static readonly string[] Keys = { "GarMonkz.Money", "GarMonkz.PickaxeTier", "GarMonkz.BackpackLevel", "GarMonkz.BackpackOwned", "GarMonkz.DroneOwned", "GarMonkz.HeadlampLevel", "GarMonkz.HeadlampOwned", "GarMonkz.OmniWatchOwned", "GarMonkz.OmniWatchWorn" };
    static async Task Secs(float s) { float e = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < e) await Task.Yield(); }
    static async Task Frames(int n) { for (int i = 0; i < n; i++) { int f = Time.frameCount; while (Time.frameCount == f) await Task.Yield(); } }
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string w) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + w); }
    static void Set(object o, string prop, object v) => o.GetType().GetProperty(prop).GetSetMethod(true).Invoke(o, new[] { v });

    static int Index(TechShopPanel shop, TechShopPanel.ItemKind kind, int level)
    {
        var items = (IList)typeof(TechShopPanel).GetField("items", NP).GetValue(shop);
        for (int i = 0; i < items.Count; i++) { var t = items[i].GetType(); if ((TechShopPanel.ItemKind)t.GetField("kind").GetValue(items[i]) == kind && (int)t.GetField("level").GetValue(items[i]) == level) return i; }
        return -1;
    }
    static (string state, int price, string reason, string hold, string row) View(TechShopPanel shop, TechShopPanel.ItemKind kind, int level)
    {
        int i = Index(shop, kind, level); shop.Select(i);
        var items = (IList)typeof(TechShopPanel).GetField("items", NP).GetValue(shop);
        var args = new object[] { items[i], 0, "" };
        var st = typeof(TechShopPanel).GetMethod("StateOf", NP).Invoke(shop, args).ToString();
        var hold = ((TMP_Text)typeof(TechShopPanel).GetField("holdLabel", NP).GetValue(shop)).text;
        var row = ((TMP_Text)items[i].GetType().GetField("price").GetValue(items[i])).text;
        return (st, (int)args[1], (string)args[2], hold, row);
    }
    static void Buy(TechShopPanel shop) => typeof(TechShopPanel).GetMethod("CompletePurchase", NP).Invoke(shop, null);
    static int Count<T>(int level) where T : GearItem => Object.FindObjectsByType<T>(FindObjectsSortMode.None).Count(g => g.Level == level);

    public static async Task<string> Run()
    {
        sb = new StringBuilder(); ok = true;
        var saved = Keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k) : int.MinValue);
        var e = PlayerEconomyManager.Instance;
        var shop = Object.FindObjectsByType<TechShopPanel>(FindObjectsSortMode.None).First(s => s.transform.parent != null && s.transform.parent.name == "Upgrade Machine");
        var startItems = Object.FindObjectsByType<GearItem>(FindObjectsSortMode.None).ToList();
        try
        {
            // mid-game save: pickaxe T3 unlocked, bag Lv2 owned, drone + OMNI watch owned
            Set(e, "Money", 50000); Set(e, "PickaxeTier", 3); Set(e, "OwnedBackpackLevel", 2); Set(e, "HasDrone", true);
            PlayerPrefs.SetInt("GarMonkz.OmniWatchOwned", 1); PlayerPrefs.SetInt("GarMonkz.OmniWatchWorn", 1);
            typeof(PlayerEconomyManager).GetMethod("SaveAndNotify", NP).Invoke(e, null);
            await Frames(3);

            var v = View(shop, TechShopPanel.ItemKind.Pickaxe, 1);
            Check(v.state == "Rebuy" && v.price == 0 && v.hold == "HOLD TO BUY AGAIN (FREE)", $"Wooden Pickaxe (owned): {v.state}, ${v.price}, pad '{v.hold}', row '{v.row}'");
            int m0 = e.Money, c1 = Count<PickaxeItem>(1); Buy(shop); await Secs(1.2f);
            Check(e.Money == m0 && Count<PickaxeItem>(1) == c1 + 1, $"free Wooden Pickaxe dispensed again (money unchanged ${e.Money}, T1 pickaxes {c1} -> {Count<PickaxeItem>(1)})");

            v = View(shop, TechShopPanel.ItemKind.Pickaxe, 2);
            Check(v.state == "Rebuy" && v.price == e.PickaxeCostForTier(2) && v.hold == "HOLD TO BUY AGAIN" && v.row.Contains("BUY AGAIN"), $"Pickaxe T2 (unlocked earlier): pad '{v.hold}', row '{v.row}', reason '{v.reason}'");
            m0 = e.Money; int c2 = Count<PickaxeItem>(2); Buy(shop); await Secs(1.2f);
            Check(e.Money == m0 - v.price && Count<PickaxeItem>(2) == c2 + 1 && e.PickaxeTier == 3, $"bought another T2 for ${v.price}: dispensed, unlock level still T{e.PickaxeTier}");

            v = View(shop, TechShopPanel.ItemKind.Pickaxe, 4);
            Check(v.state == "Buyable" && v.hold == "HOLD TO BUY", $"next tier T4 is a normal first-time buy ('{v.hold}')");
            v = View(shop, TechShopPanel.ItemKind.Pickaxe, 5);
            Check(v.state == "Locked", $"T5 still needs T4 first ('{v.reason}') - progression kept");

            v = View(shop, TechShopPanel.ItemKind.Backpack, 1);
            Check(v.state == "Rebuy" && v.hold == "HOLD TO BUY AGAIN", $"Backpack Lv1 (owned): pad '{v.hold}', row '{v.row}'");
            m0 = e.Money; int b1 = Count<BackpackItem>(1); Buy(shop); await Secs(1.2f);
            Check(e.Money == m0 - v.price && Count<BackpackItem>(1) == b1 + 1, $"replacement Lv1 bag dispensed for ${v.price}");

            v = View(shop, TechShopPanel.ItemKind.OmniWatch, 0);
            Check(v.state == "Rebuy" && v.hold == "HOLD TO REPLACE" && v.row.Contains("REPLACE"), $"OMNI watch (owned, worn): pad '{v.hold}', row '{v.row}'");

            var droneIdx = Index(shop, TechShopPanel.ItemKind.Drone, 0); if (droneIdx < 0) droneIdx = Index(shop, TechShopPanel.ItemKind.Drone, 1);
            var items = (IList)typeof(TechShopPanel).GetField("items", NP).GetValue(shop);
            int dl = (int)items[droneIdx].GetType().GetField("level").GetValue(items[droneIdx]);
            v = View(shop, TechShopPanel.ItemKind.Drone, dl);
            Check(v.state == "Rebuy" && v.hold == "HOLD TO REPLACE", $"Companion Drone (owned): pad '{v.hold}', reason '{v.reason}'");
            var drone = CompanionDrone.Instance;
            if (drone.State == CompanionDrone.DroneState.Inactive) drone.Activate(GorillaLocomotion.Player.Instance.headCollider.transform.position, true);
            drone.transform.position += Vector3.down * 40f; // "stuck" somewhere far away
            Buy(shop);
            DroneCore core = null; float t0 = Time.realtimeSinceStartup;
            while (core == null && Time.realtimeSinceStartup - t0 < 5f) { core = Object.FindFirstObjectByType<DroneCore>(); await Task.Yield(); }
            await Secs(0.6f);
            var corePos = core != null ? core.transform.position : Vector3.zero;
            var stuckAt = drone.transform.position;
            bool coreDispensed = core != null; // the core destroys itself once it boots
            if (coreDispensed) core.Activate();
            float atCore = (drone.transform.position - corePos).magnitude;
            await Secs(2f);
            var headPos = GorillaLocomotion.Player.Instance.headCollider.transform.position;
            Check(coreDispensed && atCore < 0.05f && drone.State == CompanionDrone.DroneState.Following && (drone.transform.position - headPos).magnitude < 1f,
                $"replacement Drone Core recalls the stuck drone: reappears at the core ({atCore:0.00} m), then flies back to you ({(drone.transform.position - headPos).magnitude:0.00} m from your head; was {(stuckAt - headPos).magnitude:0} m away; state {drone.State}, stored {drone.StoredCount}, button cooldown {drone.transform.Find("Visual/Deposit Button").GetComponent<PhysicalButton>().IsOnCooldown})");

            // can't afford -> clear message, no purchase
            Set(e, "Money", 10); typeof(PlayerEconomyManager).GetMethod("SaveAndNotify", NP).Invoke(e, null); await Frames(2);
            v = View(shop, TechShopPanel.ItemKind.Pickaxe, 2);
            Check(v.state == "CantAfford" && v.reason.Contains("buy again") && v.hold.StartsWith("NEED $"), $"broke: '{v.reason}', pad '{v.hold}'");

            // the real hold pad completes a re-buy (laser + trigger hold)
            Set(e, "Money", 50000); typeof(PlayerEconomyManager).GetMethod("SaveAndNotify", NP).Invoke(e, null);
            var hp = GarMonkz.Survival.PlayerHealth.Local; var canvas = shop.GetComponentInChildren<Canvas>().transform;
            var front = canvas.position - canvas.forward * 1.3f; front.y = GameObject.Find("Mining Shop").transform.position.y + 0.02f + 0.9f;
            hp.TeleportTo(front); await Secs(1.2f);
            shop.Select(Index(shop, TechShopPanel.ItemKind.Pickaxe, 2)); await Frames(2);
            var pad = (PokeZone)typeof(TechShopPanel).GetField("holdPad", NP).GetValue(shop); var hb = pad.GetComponent<BoxCollider>();
            var hand = GorillaLocomotion.Player.Instance.rightHandTransform;
            hand.rotation = Quaternion.LookRotation(pad.transform.TransformPoint(hb.center) - hand.position); await Frames(3);
            m0 = e.Money; c2 = Count<PickaxeItem>(2);
            PanelHandLaser.SimTrigger[1] = 1f; await Secs(1.8f); PanelHandLaser.SimTrigger[1] = 0f; await Secs(1.2f);
            Check(e.Money == m0 - e.PickaxeCostForTier(2) && Count<PickaxeItem>(2) == c2 + 1, $"holding the pad on an owned tier buys it again (${m0} -> ${e.Money})");
            PanelHandLaser.SimTrigger[1] = null;

            // the OMNI watch's holographic shop is the same panel
            var holo = Object.FindObjectsByType<TechShopPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(s => s != shop && s.GetComponentInParent<OmniWatchStation>(true) != null);
            if (holo != null && ((IList)typeof(TechShopPanel).GetField("items", NP).GetValue(holo)).Count > 0) { var hv = View(holo, TechShopPanel.ItemKind.Pickaxe, 2); Check(hv.state == "Rebuy" && hv.hold == "HOLD TO BUY AGAIN", $"OMNI holo shop: T2 '{hv.hold}'"); }
            else sb.AppendLine("INFO OMNI holo shop builds its catalog when opened on the wrist - same TechShopPanel code, same rules");
        }
        finally
        {
            PanelHandLaser.SimTrigger[1] = null;
            foreach (var g in Object.FindObjectsByType<GearItem>(FindObjectsSortMode.None)) if (!startItems.Contains(g)) Object.Destroy(g.gameObject);
            foreach (var c in Object.FindObjectsByType<DroneCore>(FindObjectsSortMode.None)) Object.Destroy(c.gameObject);
            foreach (var kv in saved) { if (kv.Value == int.MinValue) PlayerPrefs.DeleteKey(kv.Key); else PlayerPrefs.SetInt(kv.Key, kv.Value); }
            PlayerPrefs.Save();
            typeof(PlayerEconomyManager).GetMethod("Load", NP).Invoke(e, null);
            typeof(PlayerEconomyManager).GetMethod("SaveAndNotify", NP).Invoke(e, null);
        }
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }
}
