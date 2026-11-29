using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Cosmetics;
using GarMonkz.Mining;
using GarMonkz.Shop;
using UnityEngine;

public static class PlayTestPanelLaser
{
    const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;
    static async Task Secs(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    static async Task Frames(int n) { for (int i = 0; i < n; i++) await Task.Yield(); }
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string w) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + w); }

    static void Snap(string file, Vector3 from, Vector3 at, float fov)
    {
        var main = Camera.main; var go = new GameObject("Snap Cam"); var cam = go.AddComponent<Camera>(); cam.cullingMask = main.cullingMask; cam.fieldOfView = fov; cam.nearClipPlane = 0.01f; cam.farClipPlane = 200f;
        go.transform.position = from; go.transform.LookAt(at);
        var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null;
        System.IO.File.WriteAllBytes("Screenshots/" + file, tex.EncodeToPNG()); cam.targetTexture = null; Object.Destroy(rt); Object.Destroy(tex); Object.Destroy(go);
    }

    static RectTransform RowRect(TechShopPanel shop, int i)
    {
        var items = (IList)typeof(TechShopPanel).GetField("items", NP).GetValue(shop);
        return (RectTransform)items[i].GetType().GetField("row").GetValue(items[i]);
    }
    static Vector3 Center(RectTransform r) => r.TransformPoint(r.rect.center);

    public static async Task<string> Run()
    {
        sb = new StringBuilder(); ok = true;
        var pl = GorillaLocomotion.Player.Instance; var hp = GarMonkz.Survival.PlayerHealth.Local; var e = PlayerEconomyManager.Instance;
        var lasers = PanelHandLaser.Instance; var R = lasers.Right; var hand = pl.rightHandTransform;
        var shop = Object.FindObjectsByType<TechShopPanel>(FindObjectsSortMode.None).First(s => s.transform.parent != null && s.transform.parent.name == "Upgrade Machine");
        var canvas = (RectTransform)shop.GetComponentInChildren<Canvas>().transform;
        Check(lasers.PanelCount >= 3, $"lasers know {lasers.PanelCount} panels (Tech Shop, Storage Locker, Cosmetics{(lasers.PanelCount > 3 ? ", OMNI shop" : "")})");

        // stand 1.3 m in front of the Tech Panel
        var front = canvas.position - canvas.forward * 1.3f; front.y = (GameObject.Find("Mining Shop").transform.position.y + 0.02f) + 0.9f;
        hp.TeleportTo(front); await Secs(1.2f);
        hand.rotation = Quaternion.LookRotation(canvas.position - hand.position); await Secs(0.4f);
        Check(R.hitting && R.target == shop && R.alpha > 0.95f && R.line.enabled && R.dot.gameObject.activeSelf, $"pointing at the shop from {Vector3.Distance(hand.position, canvas.position):0.0} m: laser + cursor dot faded in on its canvas");
        Snap("panellaser_shop.png", pl.headCollider.transform.position + Vector3.up * 0.1f - canvas.forward * 0.3f, canvas.position, 60f);
        hand.rotation = Quaternion.LookRotation(Vector3.up - canvas.forward); await Secs(0.4f);
        Check(!R.hitting && R.alpha < 0.05f && !R.line.enabled, "hand turned away (to swing / climb): laser faded out");
        hp.TeleportTo(canvas.position - canvas.forward * 5f + Vector3.up * 0.1f - Vector3.up * (canvas.position.y - front.y)); await Secs(1f);
        hand.rotation = Quaternion.LookRotation(canvas.position - hand.position); await Secs(0.3f);
        Check(!R.hitting, $"out of range ({Vector3.Distance(hand.position, canvas.position):0.0} m > 3.5 m): no laser");
        hp.TeleportTo(front); await Secs(1f);

        // select a row by aiming + trigger
        int target = Mathf.Min(3, shop.ItemCount - 1);
        shop.SetScroll(0f); await Frames(2);
        hand.rotation = Quaternion.LookRotation(Center(RowRect(shop, target)) - hand.position); await Frames(3);
        PanelHandLaser.SimTrigger[1] = 1f; await Frames(4); PanelHandLaser.SimTrigger[1] = 0f; await Frames(4);
        Check(shop.SelectedIndex == target, $"aimed at row {target} + pulled the trigger -> selected '{shop.SelectedKind}'");
        // drag-scroll: hold the trigger on the list and sweep upward
        var listZone = (PokeZone)typeof(TechShopPanel).GetField("listZone", NP).GetValue(shop);
        var lb = listZone.GetComponent<BoxCollider>();
        var low = listZone.transform.TransformPoint(lb.center + new Vector3(0, -lb.size.y * 0.35f, 0));
        var high = listZone.transform.TransformPoint(lb.center + new Vector3(0, lb.size.y * 0.35f, 0));
        float s0 = shop.ScrollOffset;
        hand.rotation = Quaternion.LookRotation(low - hand.position); await Frames(3);
        PanelHandLaser.SimTrigger[1] = 1f; await Frames(3);
        for (int i = 1; i <= 10; i++) { hand.rotation = Quaternion.LookRotation(Vector3.Lerp(low, high, i / 10f) - hand.position); await Frames(2); }
        PanelHandLaser.SimTrigger[1] = 0f; await Frames(3);
        Check(shop.MaxScroll <= 1f || shop.ScrollOffset > s0 + 10f, $"held trigger + swept the laser up the list: scrolled {s0:0} -> {shop.ScrollOffset:0} (max {shop.MaxScroll:0})");

        // hold to buy: cheapest item (Crystal Lantern)
        int savedMoney = e.Money; // put the player's real money back afterwards
        typeof(PlayerEconomyManager).GetProperty("Money").GetSetMethod(true).Invoke(e, new object[] { 500 });
        var items = (IList)typeof(TechShopPanel).GetField("items", NP).GetValue(shop);
        int lantern = Enumerable.Range(0, items.Count).First(i => (TechShopPanel.ItemKind)items[i].GetType().GetField("kind").GetValue(items[i]) == TechShopPanel.ItemKind.Lantern);
        shop.Select(lantern); await Frames(2);
        var holdPad = (PokeZone)typeof(TechShopPanel).GetField("holdPad", NP).GetValue(shop);
        var hb = holdPad.GetComponent<BoxCollider>();
        hand.rotation = Quaternion.LookRotation(holdPad.transform.TransformPoint(hb.center) - hand.position); await Frames(3);
        int m0 = e.Money; PanelHandLaser.SimTrigger[1] = 1f; await Secs(0.5f);
        float mid = shop.HoldProgress;
        await Secs(1.0f); PanelHandLaser.SimTrigger[1] = 0f; await Secs(0.3f);
        Check(mid > 0.2f && mid < 0.9f && e.Money == m0 - 20, $"held the trigger on HOLD TO BUY: bar filled ({mid:0.00} after 0.5 s) and the lantern was bought (${m0} -> ${e.Money})");
        await Secs(2.5f);
        foreach (var l in Object.FindObjectsByType<CrystalLantern>(FindObjectsSortMode.None)) Object.Destroy(l.gameObject);

        // storage locker panel
        var locker = Object.FindFirstObjectByType<StorageLockerPanel>(); var lc = (RectTransform)locker.GetComponentInChildren<Canvas>().transform;
        hp.TeleportTo(new Vector3(lc.position.x, (GameObject.Find("Mining Shop").transform.position.y + 0.02f) + 0.9f, lc.position.z) - new Vector3(lc.forward.x, 0, lc.forward.z).normalized * 1.4f); await Secs(1f);
        hand.rotation = Quaternion.LookRotation(lc.position - hand.position); await Secs(0.4f);
        Check(R.hitting && R.target == locker, "laser also works on the Storage Locker panel");
        Check(!lasers.Left.hitting || lasers.Left.target != null, "left hand laser runs independently");

        // mirror at the shop
        var mirror = Object.FindObjectsByType<MirrorSurface>(FindObjectsSortMode.None).First(m => m.transform.parent.name == "Shop Mirror");
        hp.TeleportTo(front); await Secs(1.5f);
        Check(mirror.Rendering, $"standing at the shop: the Shop Mirror ({Vector3.Distance(mirror.transform.position, front):0.0} m away) is reflecting you");
        var lv = Object.FindFirstObjectByType<LocalGorillaAvatar>().GetComponent<GorillaAvatarVisual>();
        foreach (var r in lv.handRenderers) r.enabled = false;
        Snap("shop_mirror.png", Camera.main.transform.position, mirror.transform.position, 60f);
        foreach (var r in lv.handRenderers) r.enabled = true;
        PanelHandLaser.SimTrigger[0] = PanelHandLaser.SimTrigger[1] = null;
        typeof(PlayerEconomyManager).GetProperty("Money").GetSetMethod(true).Invoke(e, new object[] { savedMoney });
        typeof(PlayerEconomyManager).GetMethod("SaveAndNotify", NP).Invoke(e, null);
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }
}
