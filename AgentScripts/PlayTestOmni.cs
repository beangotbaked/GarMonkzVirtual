using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Mining;
using GarMonkz.Networking;
using GarMonkz.Shop;
using UnityEditor;
using UnityEngine;

public static class PlayTestOmni
{
    static async Task Secs(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) await Task.Yield(); }
    const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string what) { sb.AppendLine((c ? "PASS " : "FAIL ") + what); ok &= c; }

    static TechShopPanel MainShop => Object.FindObjectsByType<TechShopPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(p => !(bool)typeof(TechShopPanel).GetField("isVirtual", NP).GetValue(p));
    static TechShopPanel VirtualShop => Object.FindObjectsByType<TechShopPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(p => (bool)typeof(TechShopPanel).GetField("isVirtual", NP).GetValue(p));

    static int Row(TechShopPanel shop, TechShopPanel.ItemKind kind)
    {
        var items = (IList)typeof(TechShopPanel).GetField("items", NP).GetValue(shop);
        for (int i = 0; i < items.Count; i++) if ((TechShopPanel.ItemKind)items[i].GetType().GetField("kind").GetValue(items[i]) == kind) return i;
        return -1;
    }

    static string State(TechShopPanel shop, int row, out int price)
    {
        var items = (IList)typeof(TechShopPanel).GetField("items", NP).GetValue(shop);
        var args = new object[] { items[row], 0, "" };
        var s = typeof(TechShopPanel).GetMethod("StateOf", NP).Invoke(shop, args).ToString();
        price = (int)args[1];
        return s;
    }

    static void Buy(TechShopPanel shop, int row) { shop.Select(row); typeof(TechShopPanel).GetMethod("CompletePurchase", NP).Invoke(shop, null); }

    static async Task Tap(PokeZone zone, PokeTip tip)
    {
        zone.SimulatePoke(tip, true); await Task.Yield(); await Task.Yield(); await Task.Yield();
        zone.SimulatePoke(tip, false); await Task.Yield(); await Task.Yield();
    }

    static T F<T>(object o, string name) => (T)o.GetType().GetField(name, NP).GetValue(o);

    /// In-game look (fog, ambient, bloom) from a temporary camera -> Screenshots/file.
    static string Snap(string file, Vector3 from, Vector3 at, float fov)
    {
        var go = new GameObject("__OmniSnap");
        try
        {
            var cam = go.AddComponent<Camera>();
            cam.transform.position = from; cam.transform.LookAt(at);
            cam.fieldOfView = fov; cam.nearClipPlane = 0.01f; cam.farClipPlane = 100f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam).renderPostProcessing = true;
            var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null;
            System.IO.Directory.CreateDirectory("Screenshots");
            System.IO.File.WriteAllBytes(System.IO.Path.Combine("Screenshots", file), tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
            return "ok";
        }
        finally { Object.DestroyImmediate(go); }
    }

    public static async Task<string> Run()
    {
        sb = new StringBuilder(); ok = true;
        var e = PlayerEconomyManager.Instance; var shop = MainShop; var st = OmniWatchStation.Local;
        var tips = Object.FindObjectsByType<PokeTip>(FindObjectsSortMode.None);
        var rightTip = tips.First(t => t.Hand != null && t.Hand.IsRightHand); var leftTip = tips.First(t => t.Hand != null && !t.Hand.IsRightHand);
        var right = rightTip.Hand;
        Check(st != null && !st.IsWorn, "OMNI station on the rig, not worn yet");

        // ---- 1. most expensive item, physical purchase
        typeof(PlayerEconomyManager).GetProperty("Money").GetSetMethod(true).Invoke(e, new object[] { 6000 });
        int row = Row(shop, TechShopPanel.ItemKind.OmniWatch);
        var items = (IList)typeof(TechShopPanel).GetField("items", NP).GetValue(shop);
        int maxOther = 0; for (int i = 0; i < items.Count; i++) if (i != row) { State(shop, i, out int p); maxOther = Mathf.Max(maxOther, p); }
        var s0 = State(shop, row, out int price);
        Check(row >= 0 && s0 == "Buyable" && price == 5000 && price > maxOther, $"OMNI-TECH WRIST STATION row: ${price} (next most expensive ${maxOther})");
        Buy(shop, row);
        Check(e.Money == 1000 && OmniWatchSave.Owned && !OmniWatchSave.Worn, "bought for $5,000 - owned, not auto-equipped");
        WatchItem wi = null; float t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 6f) { wi = Object.FindFirstObjectByType<WatchItem>(); if (wi != null && wi.transform.position.y < -0.5f && wi.GetComponent<Rigidbody>().linearVelocity.magnitude < 0.05f) break; await Task.Yield(); }
        Check(wi != null && wi.transform.position.z < 4.3f && wi.transform.position.x > 2.8f && wi.transform.position.x < 3.9f, "watch dropped out of the shop chute into the tray at " + wi?.transform.position);

        // ---- 2. bring it to the left wrist
        right.transform.position = wi.transform.position; Physics.SyncTransforms();
        Check(right.GrabNearest() && wi.IsHeld, "grabbed with the right hand");
        right.transform.position = st.WristPosition; Physics.SyncTransforms();
        right.ReleaseHeld();
        await Secs(0.3f);
        var watch = F<Transform>(st, "watch");
        Check(OmniWatchSave.Worn && wi == null && watch.gameObject.activeSelf, "brought to the left wrist -> holographic watch snapped on (saved)");
        Check((watch.position - st.WristPosition).magnitude < 0.01f, "watch follows the left wrist");

        // ---- 3. tap the face: left finger ignored, right finger opens
        var face = F<PokeZone>(st, "faceZone");
        await Tap(face, leftTip);
        Check(!st.IsOpen, "left fingertip on the face does nothing");
        await Tap(face, rightTip);
        Check(st.IsOpen && st.CurrentMode == OmniWatchStation.Mode.Home, "right index fingertip tap -> hologram opening");
        await Secs(0.25f);
        float mid = st.OpenAmount; var midScale = st.Hologram.localScale;
        await Secs(0.6f);
        Check(mid > 0.1f && mid < 0.9f && midScale.y < 0.5f && st.OpenAmount >= 1f && Mathf.Abs(st.Hologram.localScale.y - 1f) < 0.01f, $"unfold animation: mid-way scale {midScale.x:0.00}x{midScale.y:0.00} -> 1x1");
        var head = GorillaLocomotion.Player.Instance.headCollider.transform;
        float above = st.Hologram.position.y - st.WristPosition.y;
        float facing = Vector3.Dot(st.Hologram.forward, (st.Hologram.position - head.position).normalized);
        Check(above > 0.15f && facing > 0.95f, $"panel floats {above:0.00} m above the wrist, facing the eyes");
        var groups = F<CanvasGroup[]>(st, "modeGroups"); var roots = F<GameObject[]>(st, "modeRoots");
        var glass = roots[0].transform.Find("Glass").GetComponent<UnityEngine.UI.Image>();
        Check(roots[0].activeSelf && Mathf.Abs(glass.color.a - 0.65f) < 0.01f, $"home panel: translucent dark-cyan glass (alpha {glass.color.a:0.00}) with 4 icons");
        await Secs(0.2f);
        string Shot(string file)
        {
            var dir = (st.Hologram.position - head.position).normalized;
            var cam = st.Hologram.position - dir * 0.55f + Vector3.up * 0.02f;
            return Snap(file, cam, st.Hologram.position - Vector3.up * 0.03f, 50f);
        }
        Shot("omni_home.png");

        // ---- 4. SHOP icon -> virtual shop; purchase materializes in the drop portal beside the player
        var icons = F<PokeZone[]>(st, "iconZones");
        await Tap(icons[0], rightTip);
        await Secs(0.5f);
        Check(st.CurrentMode == OmniWatchStation.Mode.Shop && roots[1].activeSelf && !roots[0].activeSelf && groups[1].alpha > 0.95f, "SHOP icon -> holographic shop enlarged");
        var vs = VirtualShop;
        int lrow = Row(vs, TechShopPanel.ItemKind.Lantern);
        Buy(vs, lrow);
        CrystalLantern lantern = null; t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 3f && lantern == null) { lantern = Object.FindObjectsByType<CrystalLantern>(FindObjectsSortMode.None).FirstOrDefault(l => l.GetComponent<PortalHover>() != null); await Task.Yield(); }
        await Secs(0.3f);
        float d = lantern != null ? Vector3.Distance(lantern.transform.position, head.position) : 99f;
        Check(e.Money == 980 && lantern != null && d < 1.0f && lantern.GetComponent<Rigidbody>().isKinematic, $"bought a lantern on the watch: materialized floating in the drop portal {d:0.00} m from the head");
        right.transform.position = lantern.transform.position; Physics.SyncTransforms();
        Check(right.GrabNearest() && lantern.IsHeld && lantern.GetComponent<PortalHover>() == null, "grabbed it straight out of the portal");
        right.ReleaseHeld();
        Shot("omni_shop.png");

        // ---- 5. BACK -> DISPENSER -> recall tray items
        await Tap(F<PokeZone>(st, "backZone"), rightTip);
        await Secs(0.4f);
        Check(st.CurrentMode == OmniWatchStation.Mode.Home, "BACK -> 4 icons");
        var tray = ShopDispenser.Instance.TrayPoint.position;
        var scannerPrefab = (GameObject)typeof(TechShopPanel).GetField("scannerPrefab", NP).GetValue(shop);
        ShopDispenser.Instance.Dispense(scannerPrefab);
        await Secs(2.5f);
        await Tap(icons[1], rightTip);
        await Secs(0.4f);
        int recalled = st.RecallTrayItems();
        await Secs(0.2f);
        var scanner = Object.FindFirstObjectByType<HazardScannerGadget>();
        Check(st.CurrentMode == OmniWatchStation.Mode.Dispenser && recalled >= 1 && scanner != null && Vector3.Distance(scanner.transform.position, head.position) < 1.2f, $"DISPENSER: recalled {recalled} item(s) from the Hub tray into the drop portal beside you");

        // ---- 6. SELL BIN: ore into the orb + orb to the backpack
        await Tap(F<PokeZone>(st, "backZone"), rightTip); await Secs(0.3f);
        await Tap(icons[2], rightTip); await Secs(0.6f);
        var orb = st.SellOrb;
        Check(st.CurrentMode == OmniWatchStation.Mode.Sell && orb.gameObject.activeSelf, "SELL BIN icon -> golden deposit orb by the wrist");
        int money0 = e.Money;
        var orePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Mining/Emerald Chunk.prefab");
        var ore = Object.Instantiate(orePrefab, orb.transform.position, Quaternion.identity);
        await Secs(0.3f);
        Check(e.Money == money0 + e.PriceOf(ChunkType.Emerald) && ore == null, $"emerald into the orb -> sold on the spot (+${e.Money - money0})");
        if (e.HasBackpack)
        {
            for (int i = 0; i < 3; i++) e.TryStore(ChunkType.Ore);
            int bag = e.BagCount, money1 = e.Money;
            st.enabled = false; orb.transform.position = BackpackInventory.Local.transform.position; await Secs(0.2f); st.enabled = true;
            Check(e.BagCount == 0 && e.Money > money1, $"orb touched to the backpack -> whole bag ({bag} items) sold for ${e.Money - money1}");
        }
        else sb.AppendLine("  (no backpack worn in this save - backpack sale not tested)");

        // ---- 7. GEODE CRUSHER: raw in -> refined x2.5 out, floating
        await Tap(F<PokeZone>(st, "backZone"), rightTip); await Secs(0.3f);
        await Tap(icons[3], rightTip); await Secs(0.6f);
        var slot = st.CrusherSlot;
        Check(st.CurrentMode == OmniWatchStation.Mode.Crusher && slot.gameObject.activeSelf, "GEODE CRUSHER icon -> holographic crusher slot by the wrist");
        var raw = Object.Instantiate(orePrefab, slot.transform.position, Quaternion.identity);
        await Secs(1.8f);
        var refined = Object.FindObjectsByType<OreChunk>(FindObjectsSortMode.None).FirstOrDefault(c => c.Type == ChunkType.CutEmerald && c.GetComponent<PortalHover>() != null);
        Check(raw == null && refined != null && e.PriceOf(ChunkType.CutEmerald) >= Mathf.FloorToInt(e.PriceOf(ChunkType.Emerald) * 2.5f), $"emerald crushed -> Cut Emerald floating above the slot (${e.PriceOf(ChunkType.Emerald)} -> ${e.PriceOf(ChunkType.CutEmerald)})");
        Shot("omni_crusher.png");

        // ---- 8. CLOSE folds back into the watch
        await Tap(F<PokeZone>(st, "closeZone"), rightTip);
        await Secs(0.8f);
        Check(!st.IsOpen && !st.Hologram.gameObject.activeSelf && watch.gameObject.activeSelf, "CLOSE -> hologram collapsed back into the watch");

        // ---- 9. network avatar
        var gear = Object.FindObjectsByType<NetworkPlayerGear>(FindObjectsSortMode.None).FirstOrDefault(g => g.HasStateAuthority);
        if (gear != null)
        {
            await Secs(0.3f);
            var wv = F<GameObject>(gear, "watchVisual");
            Check(gear.HasWatch && wv != null && wv.activeSelf, "NetworkPlayerPrefab: HasWatch synced, avatar watch visible on the left hand");
        }
        else sb.AppendLine("  (no networked avatar in this session)");
        sb.Insert(0, ok ? "ALL PASS\n" : "SOME FAILED\n");
        return sb.ToString();
    }

    /// Re-checks the unfold animation (sampled early) and grabbing out of the portal (one frame later).
    public static async Task<string> Recheck()
    {
        sb = new StringBuilder(); ok = true;
        var st = OmniWatchStation.Local;
        var rightTip = Object.FindObjectsByType<PokeTip>(FindObjectsSortMode.None).First(t => t.Hand != null && t.Hand.IsRightHand);
        var right = rightTip.Hand;
        if (st.IsOpen) { st.Close(); await Secs(0.8f); }
        var face = F<PokeZone>(st, "faceZone");
        face.SimulatePoke(rightTip, true); await Task.Yield(); await Task.Yield();
        face.SimulatePoke(rightTip, false);
        float minY = 9f, xWhenYSmall = 0f, peakY = 0f; bool sawScan = false;
        var scan = F<RectTransform>(st, "scanline");
        float t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 0.9f)
        {
            var s = st.Hologram.localScale;
            if (st.Hologram.gameObject.activeSelf && s.y < minY) { minY = s.y; xWhenYSmall = s.x; }
            peakY = Mathf.Max(peakY, s.y);
            sawScan |= scan.gameObject.activeSelf;
            await Task.Yield();
        }
        Check(minY < 0.1f && peakY > 1.0f && Mathf.Abs(st.Hologram.localScale.y - 1f) < 0.01f, $"unfold: thin strip first (y {minY:0.00} while x {xWhenYSmall:0.00}), springy overshoot (peak y {peakY:0.00}), settles at 1x1");
        Check(sawScan, "scanline swept across the panel while unfolding");

        await Tap(F<PokeZone[]>(st, "iconZones")[0], rightTip); await Secs(0.5f);
        var vs = VirtualShop; Buy(vs, Row(vs, TechShopPanel.ItemKind.Lantern));
        CrystalLantern lantern = null; t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 3f && lantern == null) { lantern = Object.FindObjectsByType<CrystalLantern>(FindObjectsSortMode.None).FirstOrDefault(l => l.GetComponent<PortalHover>() != null); await Task.Yield(); }
        await Secs(0.3f);
        right.transform.position = lantern.transform.position; Physics.SyncTransforms();
        bool grabbed = right.GrabNearest();
        await Task.Yield(); await Task.Yield();
        Check(grabbed && lantern.IsHeld && lantern.GetComponent<PortalHover>() == null, "grabbed the lantern straight out of the floating portal");
        right.ReleaseHeld();
        st.Close();
        sb.Insert(0, ok ? "ALL PASS\n" : "SOME FAILED\n");
        return sb.ToString();
    }

    /// Screenshots from the player's eyes: home icons, the virtual shop, the sell orb.
    public static async Task<string> Shots()
    {
        var st = OmniWatchStation.Local;
        var rightTip = Object.FindObjectsByType<PokeTip>(FindObjectsSortMode.None).First(t => t.Hand != null && t.Hand.IsRightHand);
        var head = GorillaLocomotion.Player.Instance.headCollider.transform;
        if (!st.IsOpen) { await Tap(F<PokeZone>(st, "faceZone"), rightTip); await Secs(0.9f); }
        string Eye(string f) => Snap(f, head.position, st.Hologram.position - Vector3.up * 0.06f, 62f);
        Eye("omni_home.png");
        var icons = F<PokeZone[]>(st, "iconZones");
        await Tap(icons[0], rightTip); await Secs(0.8f);
        var vshop = VirtualShop; var pc = vshop.transform.Find("Panel Canvas");
        string info = $"shop canvas lossy {pc.lossyScale.x:0.00000}, width {((RectTransform)pc).rect.width * pc.lossyScale.x:0.000} m, {Vector3.Distance(pc.position, st.Hologram.position):0.000} m from hologram centre";
        Eye("omni_shop.png");
        await Tap(F<PokeZone>(st, "backZone"), rightTip); await Secs(0.4f);
        await Tap(icons[2], rightTip); await Secs(0.8f);
        Eye("omni_sell.png");
        await Tap(F<PokeZone>(st, "closeZone"), rightTip); await Secs(0.7f);
        return info;
    }

    public static string AfterRestart()
    {
        var st = OmniWatchStation.Local;
        var watch = (Transform)typeof(OmniWatchStation).GetField("watch", NP).GetValue(st);
        var shop = MainShop; int row = Row(shop, TechShopPanel.ItemKind.OmniWatch);
        var s = State(shop, row, out _);
        return ((OmniWatchSave.Worn && watch.gameObject.activeSelf && s == "Owned") ? "PASS" : "FAIL") + $" after restart: watch still worn on the left wrist (PlayerPrefs), shop row '{s}'";
    }
}
