using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Mining;
using GarMonkz.Shop;
using UnityEditor;
using UnityEngine;

/// Play-mode check of the relocated stations in the Workshop Room.
public static class PlayTestWorkshop
{
    const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;
    static readonly Bounds Room = new Bounds(new Vector3(0f, 0.77f, -5.9f), new Vector3(8f, 3.3f, 6.2f));
    static async Task Secs(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    static string V(Vector3 p) => $"({p.x:0.00},{p.y:0.00},{p.z:0.00})";
    static T F<T>(object o, string n) => (T)o.GetType().GetField(n, NP).GetValue(o);

    static int Row(TechShopPanel shop, TechShopPanel.ItemKind kind)
    {
        var items = (IList)typeof(TechShopPanel).GetField("items", NP).GetValue(shop);
        for (int i = 0; i < items.Count; i++) if ((TechShopPanel.ItemKind)items[i].GetType().GetField("kind").GetValue(items[i]) == kind) return i;
        return -1;
    }

    public static async Task<string> Run()
    {
        var sb = new StringBuilder(); bool ok = true;
        void Check(bool c, string what) { sb.AppendLine((c ? "PASS " : "FAIL ") + what); ok &= c; }
        var e = PlayerEconomyManager.Instance;
        typeof(PlayerEconomyManager).GetProperty("Money").GetSetMethod(true).Invoke(e, new object[] { 1000 });

        // ---- buy a lantern on the relocated Tech Panel -> it drops down the chute into the workshop tray
        var shop = Object.FindObjectsByType<TechShopPanel>(FindObjectsSortMode.None).First(s => F<ShopDispenser>(s, "dispenser") == ShopDispenser.Instance);
        var before = Object.FindObjectsByType<CrystalLantern>(FindObjectsSortMode.None).ToList();
        shop.Select(Row(shop, TechShopPanel.ItemKind.Lantern));
        typeof(TechShopPanel).GetMethod("CompletePurchase", NP).Invoke(shop, null);
        await Secs(3f);
        var lantern = Object.FindObjectsByType<CrystalLantern>(FindObjectsSortMode.None).FirstOrDefault(l => !before.Contains(l));
        var tray = ShopDispenser.Instance.TrayPoint.position;
        Check(lantern != null && Vector3.Distance(lantern.transform.position, tray) < 0.6f && Room.Contains(lantern.transform.position),
            $"bought a Crystal Lantern -> slid down the chute into the workshop tray at {(lantern ? V(lantern.transform.position) : "-")} (tray {V(tray)})");
        if (lantern) Object.Destroy(lantern.gameObject);

        // ---- sell bin: drop an emerald in
        var sell = GameObject.Find("Mining Shop/Sell Bin");
        var trig = sell.GetComponent<Collider>();
        int m0 = e.Money;
        var emeraldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Mining/Emerald Chunk.prefab");
        var em = Object.Instantiate(emeraldPrefab, trig.bounds.center + Vector3.up * 0.5f, Random.rotation);
        await Secs(1.5f);
        Check(e.Money > m0, $"emerald dropped into the relocated Sell Bin -> sold (+${e.Money - m0})");
        if (em) Object.Destroy(em);

        // ---- geode crusher: drop an emerald on the intake hopper
        var sm = Object.FindFirstObjectByType<GeodeSmelter>();
        int r0 = sm.TotalRefined;
        var intake = F<Transform>(sm, "intakePoint");
        var em2 = Object.Instantiate(emeraldPrefab, intake.position + Vector3.up * 0.4f, Random.rotation);
        float until = Time.realtimeSinceStartup + 12f;
        while (sm.TotalRefined == r0 && Time.realtimeSinceStartup < until) await Task.Yield();
        await Secs(1.2f);
        var refined = Object.FindObjectsByType<OreChunk>(FindObjectsSortMode.None).Where(c => c.name.Contains("Cut") || c.name.Contains("Refined") || c.name.Contains("Ingot")).ToList();
        Check(sm.TotalRefined == r0 + 1, $"emerald dropped on the relocated crusher intake -> refined ({sm.TotalRefined - r0})");
        Check(refined.Count > 0 && refined.All(c => Room.Contains(c.transform.position)), $"refined gem landed inside the workshop {(refined.Count > 0 ? V(refined[0].transform.position) : "-")}");
        foreach (var c in refined) Object.Destroy(c.gameObject);
        if (em2) Object.Destroy(em2);

        // ---- storage locker: drop ore into the deposit tray, then withdraw it down the locker chute
        var locker = StorageLocker.Instance; var slot = Object.FindFirstObjectByType<DepositSlot>(); var bin = slot.GetComponent<BoxCollider>();
        int n0 = locker.CountOf(StoredKind.Chunk, (int)ChunkType.Ore);
        var ore = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Mining/Ore Chunk.prefab"), bin.bounds.center + Vector3.up * 0.35f, Random.rotation);
        await Secs(1.5f);
        Check(ore == null && locker.CountOf(StoredKind.Chunk, (int)ChunkType.Ore) == n0 + 1, "ore dropped into the relocated deposit tray -> stored");
        var orePrev = Object.FindObjectsByType<OreChunk>(FindObjectsSortMode.None).ToList();
        Check(locker.TryWithdraw(StoredKind.Chunk, (int)ChunkType.Ore), "withdraw ore");
        await Secs(3f);
        var back = Object.FindObjectsByType<OreChunk>(FindObjectsSortMode.None).FirstOrDefault(c => !orePrev.Contains(c));
        var ltray = locker.Chute.TrayPoint.position;
        Check(back != null && Vector3.Distance(back.transform.position, ltray) < 0.6f, $"withdrawn ore slid down the locker chute into its tray at {(back ? V(back.transform.position) : "-")} (tray {V(ltray)})");
        if (back) Object.Destroy(back.gameObject);

        // ---- standing in the workshop keeps the Hub's warm lighting profile
        var rig = GameObject.Find("Gorilla Rig").transform; var rigPos = rig.position;
        var body = rig.GetComponentInChildren<Rigidbody>();
        var hl = HeadlampController.Instance;
        rig.position = new Vector3(-0.4f, -0.3f, -5.0f); if (body) { body.position = rig.position; body.linearVelocity = Vector3.zero; }
        Physics.SyncTransforms();
        await Secs(1.0f);
        var head = Camera.main != null ? Camera.main.transform.position : rig.position;
        Check(hl != null && hl.CurrentZoneName == "Hub Room", $"head at {V(head)} in the workshop -> lighting zone '{(hl ? hl.CurrentZoneName : "-")}'");
        Check(Room.Contains(rig.position) || Room.Contains(head), $"player stands on the workshop floor ({V(rig.position)})");
        rig.position = rigPos; if (body) { body.position = rigPos; body.linearVelocity = Vector3.zero; }

        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }
}
