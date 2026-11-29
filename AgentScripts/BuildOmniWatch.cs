using System.Collections.Generic;
using System.Linq;
using System.Text;
using GarMonkz.Mining;
using GarMonkz.Networking;
using GarMonkz.Shop;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// Builds the OMNI-TECH WRIST STATION: watch item prefab, the wrist watch + holographic panel on the local rig
/// (home icons, virtual shop clone, dispenser / sell / crusher sub-panels, drop portal, sell orb, crusher slot),
/// the $5,000 shop row wiring and the avatar watch on the NetworkPlayerPrefab. Re-runnable. Build(), then Save().
public static class BuildOmniWatch
{
    const string MatDir = "Assets/Materials/Omni";
    const float CanvasScale = 0.0008f;          // 1 canvas unit = 0.8 mm
    static readonly Color Cyan = new Color(0.35f, 0.95f, 1f);
    static readonly Color Glass = new Color(0.02f, 0.12f, 0.16f, 0.65f);
    static StringBuilder sb;
    static Sprite rounded, knob;
    static Material glowMat, darkMat, glassMat, goldMat, holoGlassMat;

    static Material M(string p) => AssetDatabase.LoadAssetAtPath<Material>(p);

    static Material MakeMat(string name, string template, Color c, Color? emission, float smooth = 0.8f)
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Omni");
        var path = MatDir + "/" + name + ".mat";
        var m = M(path);
        if (m == null) { m = new Material(M(template)); AssetDatabase.CreateAsset(m, path); } else m.CopyPropertiesFromMaterial(M(template));
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
        m.SetColor("_BaseColor", c);
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Part(PrimitiveType t, string name, Transform parent, Vector3 lpos, Vector3 leuler, Vector3 lscale, Material mat, int layer)
    {
        var g = GameObject.CreatePrimitive(t); g.name = name;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = lpos; g.transform.localEulerAngles = leuler; g.transform.localScale = lscale;
        var r = g.GetComponent<Renderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        g.layer = layer;
        return g;
    }

    /// Sleek watch: segmented band around the wrist axis (local z), glowing face on top (+y).
    static List<Renderer> WatchMesh(Transform parent, int layer)
    {
        var glows = new List<Renderer>();
        for (int i = 0; i < 12; i++)
        {
            float a = i * 30f * Mathf.Deg2Rad;
            Part(PrimitiveType.Cube, "Band Link", parent, new Vector3(Mathf.Cos(a) * 0.033f, Mathf.Sin(a) * 0.033f, 0f), new Vector3(0, 0, i * 30f + 90f), new Vector3(0.019f, 0.007f, 0.022f), darkMat, layer);
        }
        Part(PrimitiveType.Cylinder, "Watch Case", parent, new Vector3(0, 0.034f, 0), Vector3.zero, new Vector3(0.05f, 0.006f, 0.05f), darkMat, layer);
        glows.Add(Part(PrimitiveType.Cylinder, "Glow Ring", parent, new Vector3(0, 0.0315f, 0), Vector3.zero, new Vector3(0.057f, 0.0035f, 0.057f), glowMat, layer).GetComponent<Renderer>());
        glows.Add(Part(PrimitiveType.Cylinder, "Holo Screen", parent, new Vector3(0, 0.0405f, 0), Vector3.zero, new Vector3(0.04f, 0.0012f, 0.04f), glowMat, layer).GetComponent<Renderer>());
        glows.Add(Part(PrimitiveType.Cube, "Holo Emitter", parent, new Vector3(0, 0.0425f, 0), new Vector3(0, 45, 0), new Vector3(0.007f, 0.003f, 0.007f), glowMat, layer).GetComponent<Renderer>());
        Part(PrimitiveType.Cube, "Side Button A", parent, new Vector3(0.027f, 0.035f, 0.008f), Vector3.zero, new Vector3(0.005f, 0.004f, 0.007f), glowMat, layer);
        Part(PrimitiveType.Cube, "Side Button B", parent, new Vector3(0.027f, 0.035f, -0.008f), Vector3.zero, new Vector3(0.005f, 0.004f, 0.007f), darkMat, layer);
        var tg = new GameObject("Face Label"); tg.transform.SetParent(parent, false); tg.transform.localPosition = new Vector3(0, 0.0425f, 0); tg.transform.localEulerAngles = new Vector3(90, 0, 0); tg.layer = layer;
        var t = tg.AddComponent<TextMeshPro>(); t.text = "OMNI"; t.fontSize = 0.09f; t.alignment = TextAlignmentOptions.Center; t.fontStyle = FontStyles.Bold; t.color = new Color(0.85f, 1f, 1f); t.rectTransform.sizeDelta = new Vector2(0.04f, 0.015f);
        return glows;
    }

    // ------------------------------------------------------------------ uGUI helpers
    static RectTransform RT(string name, Transform parent, Vector2 pos, Vector2 size)
    {
        var g = new GameObject(name, typeof(RectTransform)); g.layer = 5;
        var rt = (RectTransform)g.transform; rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos; rt.sizeDelta = size;
        return rt;
    }

    static Image Img(string name, Transform parent, Vector2 pos, Vector2 size, Color c, Sprite sprite = null, float rot = 0f)
    {
        var rt = RT(name, parent, pos, size); rt.localEulerAngles = new Vector3(0, 0, rot);
        var i = rt.gameObject.AddComponent<Image>(); i.color = c; i.raycastTarget = false;
        if (sprite != null) { i.sprite = sprite; i.type = sprite == rounded ? Image.Type.Sliced : Image.Type.Simple; }
        return i;
    }

    static TextMeshProUGUI Txt(string name, Transform parent, Vector2 pos, Vector2 size, string text, float font, Color c, TextAlignmentOptions align = TextAlignmentOptions.Center, bool bold = false)
    {
        var rt = RT(name, parent, pos, size);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>(); t.text = text; t.fontSize = font; t.color = c; t.alignment = align; t.raycastTarget = false;
        t.enableAutoSizing = true; t.fontSizeMin = font * 0.5f; t.fontSizeMax = font;
        if (bold) t.fontStyle = FontStyles.Bold;
        return t;
    }

    static PokeZone Zone(RectTransform rt)
    {
        var bc = rt.gameObject.AddComponent<BoxCollider>(); bc.isTrigger = true;
        bc.size = new Vector3(rt.sizeDelta.x, rt.sizeDelta.y, 30f); bc.center = new Vector3(0, 0, -12f);
        rt.gameObject.layer = 2;
        return rt.gameObject.AddComponent<PokeZone>();
    }

    static RectTransform Button(string name, Transform parent, Vector2 pos, Vector2 size, string label, float font, out PokeZone zone)
    {
        var b = Img(name, parent, pos, size, new Color(Cyan.r, Cyan.g, Cyan.b, 0.55f), rounded).rectTransform;
        Img("Inner", b, Vector2.zero, size - new Vector2(6, 6), new Color(0.03f, 0.25f, 0.32f, 0.85f), rounded);
        Txt("Label", b, Vector2.zero, size - new Vector2(10, 6), label, font, new Color(0.85f, 1f, 1f), TextAlignmentOptions.Center, true);
        zone = Zone(b);
        return b;
    }

    // icons: built from glowing UI shapes inside a 90x90 box
    static void Icon(int kind, Transform root)
    {
        var c = Cyan; var gold = new Color(1f, 0.82f, 0.3f); var orange = new Color(1f, 0.5f, 0.15f); var dark = new Color(0.02f, 0.1f, 0.14f, 1f);
        Img("Icon Glow", root, Vector2.zero, new Vector2(96, 96), new Color(c.r, c.g, c.b, 0.12f), knob);
        switch (kind)
        {
            case 0: // SHOP: cart + pickaxe badge
                Img("Cart Basket", root, new Vector2(2, 2), new Vector2(54, 28), c, rounded);
                for (int i = -1; i <= 1; i++) Img("Basket Slot", root, new Vector2(2 + i * 15, 2), new Vector2(5, 18), dark);
                Img("Cart Handle", root, new Vector2(-32, 18), new Vector2(24, 6), c, null, -30f);
                Img("Wheel L", root, new Vector2(-14, -20), new Vector2(13, 13), c, knob);
                Img("Wheel R", root, new Vector2(18, -20), new Vector2(13, 13), c, knob);
                Img("Badge", root, new Vector2(28, 30), new Vector2(30, 30), gold, knob);
                Img("Pick Handle", root, new Vector2(28, 28), new Vector2(4, 22), dark, null, 40f);
                Img("Pick Head", root, new Vector2(32, 34), new Vector2(20, 5), dark, null, -50f);
                break;
            case 1: // DISPENSER: chute + drop arrow + tray
                Img("Chute L", root, new Vector2(-24, 12), new Vector2(6, 46), c, null, 12f);
                Img("Chute R", root, new Vector2(24, 12), new Vector2(6, 46), c, null, -12f);
                Img("Arrow Stem", root, new Vector2(0, 14), new Vector2(9, 30), gold);
                Img("Arrow Head", root, new Vector2(0, -6), new Vector2(22, 22), gold, null, 45f);
                Img("Arrow Mask", root, new Vector2(0, 5), new Vector2(34, 14), dark);
                Img("Tray", root, new Vector2(0, -32), new Vector2(60, 7), c, rounded);
                break;
            case 2: // SELL BIN: coin + gem over a deposit bin
                Img("Bin", root, new Vector2(0, -20), new Vector2(58, 30), c, rounded);
                Img("Bin Slot", root, new Vector2(0, -8), new Vector2(34, 5), dark);
                Img("Coin", root, new Vector2(-8, 18), new Vector2(32, 32), gold, knob);
                Txt("Coin Mark", root, new Vector2(-8, 18), new Vector2(30, 30), "$", 26, dark, TextAlignmentOptions.Center, true);
                Img("Gem", root, new Vector2(20, 20), new Vector2(16, 16), new Color(0.75f, 0.4f, 1f), null, 45f);
                break;
            default: // GEODE CRUSHER: anvil over furnace flames
                Img("Anvil Top", root, new Vector2(4, 14), new Vector2(54, 11), c, rounded);
                Img("Anvil Horn", root, new Vector2(-30, 16), new Vector2(18, 7), c, null, 12f);
                Img("Anvil Waist", root, new Vector2(4, 1), new Vector2(18, 16), c);
                Img("Anvil Base", root, new Vector2(4, -12), new Vector2(40, 10), c, rounded);
                for (int i = -1; i <= 1; i++) Img("Flame", root, new Vector2(4 + i * 15, -30 + (i == 0 ? 3 : 0)), new Vector2(11, 11), orange, null, 45f);
                Img("Spark", root, new Vector2(28, 30), new Vector2(7, 7), gold, null, 45f);
                break;
        }
    }

    // ------------------------------------------------------------------ entry
    public static string Build()
    {
        sb = new StringBuilder();
        rounded = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        glowMat = MakeMat("Omni Glow", "Assets/Materials/Mining/Glowing Crystal.mat", new Color(0.5f, 0.95f, 1f), new Color(0.4f, 1.5f, 1.9f), 0.9f);
        darkMat = MakeMat("Omni Watch Body", "Assets/Materials/Mining/Drone Dark.mat", new Color(0.06f, 0.08f, 0.1f), null, 0.85f);
        holoGlassMat = MakeMat("Omni Holo Glass", "Assets/Materials/Mining/Dispenser Glass.mat", new Color(0.3f, 0.9f, 1f, 0.3f), new Color(0.15f, 0.6f, 0.8f), 0.95f);
        goldMat = MakeMat("Omni Sell Orb", "Assets/Materials/Mining/Dispenser Glass.mat", new Color(1f, 0.8f, 0.3f, 0.55f), new Color(1.6f, 1.1f, 0.3f), 0.95f);

        var rig = GameObject.Find("Gorilla Rig").transform;
        var old = rig.Find("Omni Watch Station"); if (old != null) Object.DestroyImmediate(old.gameObject);
        var shopPanel = Object.FindObjectsByType<TechShopPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(p => !new SerializedObject(p).FindProperty("isVirtual").boolValue);
        var mainDispenser = Object.FindObjectsByType<ShopDispenser>(FindObjectsSortMode.None).First(d => new SerializedObject(d).FindProperty("isMainShopDispenser").boolValue);

        // ---- watch item prefab (what drops out of the shop chute)
        var item = new GameObject("Omni Watch Item");
        var itemGlows = WatchMesh(item.transform, 2);
        var halo = Part(PrimitiveType.Cylinder, "Holo Halo", item.transform, new Vector3(0, 0f, 0), new Vector3(90, 0, 0), new Vector3(0.1f, 0.002f, 0.1f), holoGlassMat, 2);
        itemGlows.Add(halo.GetComponent<Renderer>());
        var irb = item.AddComponent<Rigidbody>(); irb.mass = 0.3f; irb.interpolation = RigidbodyInterpolation.Interpolate; irb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var ibc = item.AddComponent<BoxCollider>(); ibc.center = new Vector3(0, 0.008f, 0); ibc.size = new Vector3(0.085f, 0.085f, 0.06f);
        var wi = item.AddComponent<WatchItem>();
        var wso = new SerializedObject(wi); var gp = wso.FindProperty("glowRenderers"); gp.arraySize = itemGlows.Count;
        for (int i = 0; i < itemGlows.Count; i++) gp.GetArrayElementAtIndex(i).objectReferenceValue = itemGlows[i];
        wso.ApplyModifiedPropertiesWithoutUndo();
        item.layer = 2;
        var itemPrefab = PrefabUtility.SaveAsPrefabAsset(item, "Assets/Prefabs/Shop/Omni Watch Item.prefab");
        Object.DestroyImmediate(item);

        // ---- station on the local rig
        var st = new GameObject("Omni Watch Station").transform; st.SetParent(rig, false);
        var station = st.gameObject.AddComponent<OmniWatchStation>();
        var sfx = st.gameObject.AddComponent<AudioSource>(); sfx.playOnAwake = false; sfx.spatialBlend = 1f; sfx.minDistance = 0.5f; sfx.maxDistance = 6f;

        var watch = new GameObject("Wrist Watch").transform; watch.SetParent(st, false);
        var watchGlows = WatchMesh(watch, 2);
        var face = new GameObject("Face Touch"); face.transform.SetParent(watch, false); face.transform.localPosition = new Vector3(0, 0.045f, 0); face.layer = 2;
        var fbc = face.AddComponent<BoxCollider>(); fbc.isTrigger = true; fbc.size = new Vector3(0.065f, 0.04f, 0.065f);
        var faceZone = face.AddComponent<PokeZone>();
        watch.gameObject.SetActive(false);

        // hologram root (identity while building)
        var holo = new GameObject("Hologram").transform; holo.SetParent(st, false);
        var canvasGo = new GameObject("Holo Canvas", typeof(RectTransform)); canvasGo.layer = 5;
        var canvasRt = (RectTransform)canvasGo.transform; canvasRt.SetParent(holo, false);
        var canvas = canvasGo.AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.sortingOrder = 10;
        canvasRt.sizeDelta = new Vector2(600, 460); canvasRt.localScale = Vector3.one * CanvasScale; canvasRt.localPosition = new Vector3(0, 0, -0.002f);
        var content = RT("Content", canvasRt, new Vector2(0, -30), new Vector2(600, 400));

        // home: 4 glowing icon tiles
        var home = RT("Home", content, Vector2.zero, new Vector2(600, 400)); var homeGroup = home.gameObject.AddComponent<CanvasGroup>();
        Img("Glass", home, Vector2.zero, new Vector2(600, 400), Glass, rounded);
        Txt("Title", home, new Vector2(-135, 172), new Vector2(320, 44), "OMNI-TECH STATION", 30, Cyan, TextAlignmentOptions.Left, true);
        var homeStatus = Txt("Status", home, new Vector2(150, 172), new Vector2(270, 44), "$0", 24, Color.white, TextAlignmentOptions.Right);
        Img("Header Line", home, new Vector2(0, 146), new Vector2(570, 3), new Color(Cyan.r, Cyan.g, Cyan.b, 0.6f));
        string[] names = { "SHOP", "DISPENSER", "SELL BIN", "GEODE CRUSHER" };
        string[] subs = { "Buy gear anywhere", "Drop portal + recall", "Sell on the spot", "Refine x2.5 value" };
        Vector2[] at = { new Vector2(-142, 55), new Vector2(142, 55), new Vector2(-142, -100), new Vector2(142, -100) };
        var iconZones = new PokeZone[4]; var tiles = new RectTransform[4];
        for (int i = 0; i < 4; i++)
        {
            var tile = Img("Tile " + names[i], home, at[i], new Vector2(272, 140), new Color(Cyan.r, Cyan.g, Cyan.b, 0.5f), rounded).rectTransform;
            Img("Tile Inner", tile, Vector2.zero, new Vector2(264, 132), new Color(0.02f, 0.1f, 0.14f, 0.8f), rounded);
            var icon = RT("Icon", tile, new Vector2(-78, 0), new Vector2(96, 96));
            Icon(i, icon);
            Txt("Name", tile, new Vector2(48, 16), new Vector2(160, 44), names[i], 30, Cyan, TextAlignmentOptions.Left, true);
            Txt("Sub", tile, new Vector2(48, -24), new Vector2(160, 36), subs[i], 18, new Color(0.8f, 0.95f, 1f, 0.9f), TextAlignmentOptions.Left);
            iconZones[i] = Zone(tile); tiles[i] = tile;
        }

        // sub-panels (dispenser / sell / crusher)
        TextMeshProUGUI SubPanel(string name, int iconKind, string title, string desc, out RectTransform root, out CanvasGroup group)
        {
            root = RT(name, content, Vector2.zero, new Vector2(600, 400)); group = root.gameObject.AddComponent<CanvasGroup>();
            Img("Glass", root, Vector2.zero, new Vector2(600, 400), Glass, rounded);
            Txt("Title", root, new Vector2(0, 172), new Vector2(560, 44), title, 30, Cyan, TextAlignmentOptions.Center, true);
            Img("Header Line", root, new Vector2(0, 146), new Vector2(570, 3), new Color(Cyan.r, Cyan.g, Cyan.b, 0.6f));
            var ic = RT("Big Icon", root, new Vector2(-205, 50), new Vector2(96, 96)); ic.localScale = Vector3.one * 1.4f; Icon(iconKind, ic);
            Txt("Info", root, new Vector2(70, 55), new Vector2(400, 150), desc, 20, new Color(0.85f, 0.97f, 1f), TextAlignmentOptions.Left);
            return Txt("Status", root, new Vector2(0, -150), new Vector2(560, 70), "", 22, Color.white, TextAlignmentOptions.Center);
        }
        var dispStatus = SubPanel("Dispenser", 1, "HOLO DROP PORTAL", "Gear bought in the OMNI shop materializes in a holographic portal <b>right beside you</b> - grab it straight out of the air.\nItems waiting in the Hub's catch trays can be recalled here.", out var dispRoot, out var dispGroup);
        Button("Recall Button", dispRoot, new Vector2(70, -60), new Vector2(320, 64), "RECALL TRAY ITEMS", 26, out var recallZone);
        var sellStatus = SubPanel("Sell", 2, "HOLO SELL BIN", "Bring ore, crystals or refined gems to the <b><color=#FFD24D>golden orb</color></b> by your wrist - they sell instantly.\nReach the orb over your shoulder to your <b>backpack</b> to sell the whole bag.", out var sellRoot, out var sellGroup);
        var crushStatus = SubPanel("Crusher", 3, "HOLO GEODE CRUSHER", "Drop raw ore / crystals into the glowing <b>crusher slot</b> by your wrist: they're crushed into <b><color=#7CFC00>x2.5 value</color></b> ingots and cut gems that float up, ready to grab.", out var crushRoot, out var crushGroup);

        // frame, scanline, top bar
        var frame = RT("Frame", content, Vector2.zero, new Vector2(600, 400));
        var borders = new List<Graphic>
        {
            Img("Edge Top", frame, new Vector2(0, 200), new Vector2(600, 4), Cyan), Img("Edge Bottom", frame, new Vector2(0, -200), new Vector2(600, 4), Cyan),
            Img("Edge Left", frame, new Vector2(-300, 0), new Vector2(4, 400), Cyan), Img("Edge Right", frame, new Vector2(300, 0), new Vector2(4, 400), Cyan),
        };
        foreach (var (x, y) in new[] { (-1, 1), (1, 1), (-1, -1), (1, -1) })
        {
            borders.Add(Img("Bracket H", frame, new Vector2(x * 280, y * 197), new Vector2(46, 8), Color.white));
            borders.Add(Img("Bracket V", frame, new Vector2(x * 297, y * 180), new Vector2(8, 46), Color.white));
        }
        var scan = RT("Scanline", content, new Vector2(0, 200), new Vector2(600, 44));
        Img("Scan Glow", scan, Vector2.zero, new Vector2(600, 44), new Color(Cyan.r, Cyan.g, Cyan.b, 0.16f));
        Img("Scan Line", scan, Vector2.zero, new Vector2(600, 5), new Color(0.85f, 1f, 1f, 0.9f));
        var topBar = RT("Top Bar", canvasRt, new Vector2(0, 205), new Vector2(600, 44));
        Button("Back Button", topBar, new Vector2(-232, 0), new Vector2(130, 42), "< BACK", 22, out var backZone);
        Button("Close Button", canvasRt, new Vector2(255, 205), new Vector2(88, 42), "CLOSE", 20, out var closeZone);

        // virtual shop: a clone of the Tech Panel (same catalog + hold-to-buy), dispensing through the drop portal
        var shopClone = Object.Instantiate(shopPanel.gameObject, holo, true).transform; shopClone.name = "Holo Shop";
        foreach (var n in new[] { "Back Plate", "Glow Edge Top", "Glow Edge Bottom", "Glow Edge L", "Glow Edge R", "Panel Glow" })
        { var t = shopClone.Find(n); if (t != null) Object.DestroyImmediate(t.gameObject); }
        var content2 = shopClone.Find("Panel Canvas/Root/Catalog/Viewport/Content");
        for (int i = content2.childCount - 1; i >= 0; i--) if (content2.GetChild(i).name != "Row Template") Object.DestroyImmediate(content2.GetChild(i).gameObject);
        var pc = (RectTransform)shopClone.Find("Panel Canvas");
        shopClone.rotation = Quaternion.Inverse(pc.localRotation);
        float worldW = pc.rect.width * pc.lossyScale.x;
        shopClone.localScale *= 0.48f / worldW;
        shopClone.position += holo.TransformPoint(new Vector3(0, -30 * CanvasScale, 0)) - pc.TransformPoint(pc.rect.center);
        var shopGroup = pc.gameObject.AddComponent<CanvasGroup>();
        pc.GetComponent<Canvas>().sortingOrder = 5;
        var glass = shopClone.Find("Panel Canvas/Root/Glass").GetComponent<Image>(); glass.color = Glass;
        shopClone.Find("Panel Canvas/Root/Header/Title").GetComponent<TMP_Text>().text = "OMNI SHOP · HOLO";

        // drop portal (materializes purchases beside the player)
        var portal = new GameObject("Holo Drop Portal").transform; portal.SetParent(st, false);
        for (int i = 0; i < 18; i++)
        {
            float a = i * 20f * Mathf.Deg2Rad;
            Part(PrimitiveType.Cube, "Portal Ring", portal, new Vector3(Mathf.Cos(a) * 0.15f, Mathf.Sin(a) * 0.15f, 0), new Vector3(0, 0, i * 20f), new Vector3(0.012f, 0.05f, 0.012f), glowMat, 2);
        }
        Part(PrimitiveType.Cylinder, "Portal Disc", portal, Vector3.zero, new Vector3(90, 0, 0), new Vector3(0.28f, 0.002f, 0.28f), holoGlassMat, 2);
        var pl = new GameObject("Portal Light"); pl.transform.SetParent(portal, false);
        var plight = pl.AddComponent<Light>(); plight.type = LightType.Point; plight.color = Cyan; plight.range = 1.2f; plight.intensity = 1.2f; plight.shadows = LightShadows.None;
        var pspawn = new GameObject("Portal Spawn Point").transform; pspawn.SetParent(portal, false);
        var pd = new GameObject("Portal Dispenser").AddComponent<ShopDispenser>(); pd.transform.SetParent(portal, false);
        var mso = new SerializedObject(mainDispenser); var pso = new SerializedObject(pd);
        pso.FindProperty("isMainShopDispenser").boolValue = false;
        pso.FindProperty("hoverAtSpawn").boolValue = true;
        pso.FindProperty("spawnPoint").objectReferenceValue = pspawn;
        pso.FindProperty("dropSpacing").floatValue = 0.5f;
        foreach (var p in new[] { "pickaxePrefab", "backpackPrefab", "headlampPrefab" }) pso.FindProperty(p).objectReferenceValue = mso.FindProperty(p).objectReferenceValue;
        pso.ApplyModifiedPropertiesWithoutUndo();
        portal.gameObject.SetActive(false);

        // shop clone settings: virtual + portal dispenser
        var vshop = shopClone.GetComponent<TechShopPanel>();
        var vso = new SerializedObject(vshop);
        vso.FindProperty("isVirtual").boolValue = true;
        vso.FindProperty("dispenser").objectReferenceValue = pd;
        vso.FindProperty("watchPrefab").objectReferenceValue = itemPrefab;
        vso.ApplyModifiedPropertiesWithoutUndo();

        // sell orb (left) + crusher slot (right), below the panel by the wrist
        var orb = Part(PrimitiveType.Sphere, "Holo Sell Orb", holo, new Vector3(-0.3f, -0.2f, 0f), Vector3.zero, Vector3.one * 0.13f, goldMat, 2);
        var oc = orb.AddComponent<SphereCollider>(); oc.isTrigger = true; oc.radius = 0.6f;
        var orbRb = orb.AddComponent<Rigidbody>(); orbRb.isKinematic = true; orbRb.useGravity = false;
        var core = Part(PrimitiveType.Sphere, "Orb Core", orb.transform, Vector3.zero, Vector3.zero, Vector3.one * 0.45f, M("Assets/Materials/Mining/Vault Gold.mat") ?? goldMat, 2);
        var orbLabel = new GameObject("Orb Label"); orbLabel.transform.SetParent(orb.transform, false); orbLabel.transform.localPosition = new Vector3(0, 0.75f, 0); orbLabel.transform.localScale = Vector3.one / 0.13f;
        var ot = orbLabel.AddComponent<TextMeshPro>(); ot.text = "SELL"; ot.fontSize = 0.25f; ot.alignment = TextAlignmentOptions.Center; ot.color = new Color(1f, 0.85f, 0.4f); ot.fontStyle = FontStyles.Bold; ot.rectTransform.sizeDelta = new Vector2(0.12f, 0.04f);
        var sellOrb = orb.AddComponent<HoloSellOrb>();
        var oso = new SerializedObject(sellOrb); oso.FindProperty("glow").objectReferenceValue = orb.GetComponent<Renderer>(); oso.ApplyModifiedPropertiesWithoutUndo();
        orb.SetActive(false);

        var slot = new GameObject("Holo Crusher Slot").transform; slot.SetParent(holo, false); slot.localPosition = new Vector3(0.3f, -0.22f, 0f); slot.gameObject.layer = 2;
        Part(PrimitiveType.Cube, "Slot Floor", slot, new Vector3(0, -0.05f, 0), Vector3.zero, new Vector3(0.14f, 0.006f, 0.14f), holoGlassMat, 2);
        foreach (var (p, s) in new[] { (new Vector3(0, 0, 0.07f), new Vector3(0.14f, 0.1f, 0.004f)), (new Vector3(0, 0, -0.07f), new Vector3(0.14f, 0.1f, 0.004f)), (new Vector3(0.07f, 0, 0), new Vector3(0.004f, 0.1f, 0.14f)), (new Vector3(-0.07f, 0, 0), new Vector3(0.004f, 0.1f, 0.14f)) })
            Part(PrimitiveType.Cube, "Slot Wall", slot, p, Vector3.zero, s, holoGlassMat, 2);
        foreach (var y in new[] { 0.05f, -0.05f })
            foreach (var (p, s) in new[] { (new Vector3(0, y, 0.07f), new Vector3(0.145f, 0.006f, 0.006f)), (new Vector3(0, y, -0.07f), new Vector3(0.145f, 0.006f, 0.006f)), (new Vector3(0.07f, y, 0), new Vector3(0.006f, 0.006f, 0.145f)), (new Vector3(-0.07f, y, 0), new Vector3(0.006f, 0.006f, 0.145f)) })
                Part(PrimitiveType.Cube, "Slot Edge", slot, p, Vector3.zero, s, glowMat, 2);
        var spinner = new GameObject("Crusher Spinner").transform; spinner.SetParent(slot, false); spinner.localPosition = new Vector3(0, -0.035f, 0);
        Part(PrimitiveType.Cube, "Blade A", spinner, Vector3.zero, Vector3.zero, new Vector3(0.11f, 0.008f, 0.014f), M("Assets/Materials/Forge/Forge Furnace Glow.mat") ?? glowMat, 2);
        Part(PrimitiveType.Cube, "Blade B", spinner, Vector3.zero, new Vector3(0, 90, 0), new Vector3(0.11f, 0.008f, 0.014f), M("Assets/Materials/Forge/Forge Furnace Glow.mat") ?? glowMat, 2);
        var outPt = new GameObject("Crusher Output").transform; outPt.SetParent(slot, false); outPt.localPosition = new Vector3(0, 0.14f, 0);
        var slotLabel = new GameObject("Slot Label"); slotLabel.transform.SetParent(slot, false); slotLabel.transform.localPosition = new Vector3(0, 0.08f, 0.0f);
        var stt = slotLabel.AddComponent<TextMeshPro>(); stt.text = "CRUSH"; stt.fontSize = 0.25f; stt.alignment = TextAlignmentOptions.Center; stt.color = new Color(1f, 0.6f, 0.25f); stt.fontStyle = FontStyles.Bold; stt.rectTransform.sizeDelta = new Vector2(0.14f, 0.04f);
        var sbc = slot.gameObject.AddComponent<BoxCollider>(); sbc.isTrigger = true; sbc.size = new Vector3(0.13f, 0.1f, 0.13f);
        var srb = slot.gameObject.AddComponent<Rigidbody>(); srb.isKinematic = true; srb.useGravity = false;
        var crusher = slot.gameObject.AddComponent<HoloCrusherSlot>();
        var smelter = Object.FindFirstObjectByType<GeodeSmelter>();
        var refined = new SerializedObject(smelter).FindProperty("refinedPrefabs");
        var cso = new SerializedObject(crusher);
        var rp = cso.FindProperty("refinedPrefabs"); rp.arraySize = refined.arraySize;
        for (int i = 0; i < refined.arraySize; i++) rp.GetArrayElementAtIndex(i).objectReferenceValue = refined.GetArrayElementAtIndex(i).objectReferenceValue;
        cso.FindProperty("output").objectReferenceValue = outPt; cso.FindProperty("spinner").objectReferenceValue = spinner;
        cso.ApplyModifiedPropertiesWithoutUndo();
        slot.gameObject.SetActive(false);

        // wire the station
        var so = new SerializedObject(station);
        so.FindProperty("watch").objectReferenceValue = watch;
        so.FindProperty("faceZone").objectReferenceValue = faceZone;
        Arr(so, "watchGlow", watchGlows.Cast<Object>().ToArray());
        so.FindProperty("wristOffset").vector3Value = new Vector3(0f, 0f, -0.08f);
        so.FindProperty("hologram").objectReferenceValue = holo;
        Arr(so, "modeRoots", new Object[] { home.gameObject, shopClone.gameObject, dispRoot.gameObject, sellRoot.gameObject, crushRoot.gameObject });
        Arr(so, "modeGroups", new Object[] { homeGroup, shopGroup, dispGroup, sellGroup, crushGroup });
        so.FindProperty("topBar").objectReferenceValue = topBar.gameObject;
        Arr(so, "iconZones", iconZones); Arr(so, "iconTiles", tiles);
        so.FindProperty("backZone").objectReferenceValue = backZone; so.FindProperty("closeZone").objectReferenceValue = closeZone; so.FindProperty("recallZone").objectReferenceValue = recallZone;
        so.FindProperty("scanline").objectReferenceValue = scan; so.FindProperty("scanlineHalfHeight").floatValue = 200f;
        Arr(so, "borderGlows", borders.Cast<Object>().ToArray());
        so.FindProperty("homeStatus").objectReferenceValue = homeStatus; so.FindProperty("dispenserStatus").objectReferenceValue = dispStatus;
        so.FindProperty("sellStatus").objectReferenceValue = sellStatus; so.FindProperty("crusherStatus").objectReferenceValue = crushStatus;
        so.FindProperty("portal").objectReferenceValue = pd; so.FindProperty("portalVisual").objectReferenceValue = portal;
        so.FindProperty("sellOrb").objectReferenceValue = sellOrb; so.FindProperty("crusherSlot").objectReferenceValue = crusher;
        so.FindProperty("sfx").objectReferenceValue = sfx;
        so.ApplyModifiedPropertiesWithoutUndo();
        holo.gameObject.SetActive(false);

        // the real shop sells it
        var mso2 = new SerializedObject(shopPanel); mso2.FindProperty("watchPrefab").objectReferenceValue = itemPrefab; mso2.FindProperty("watchCost").intValue = 5000; mso2.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine("OMNI watch station on the rig: wrist watch, hologram (home + shop clone + 3 sub-panels), drop portal, sell orb, crusher slot");
        sb.AppendLine($"shop clone canvas width {pc.rect.width * pc.lossyScale.x:0.000} m; refined prefabs copied: {refined.arraySize}");

        // network avatar watch
        const string path = "Assets/Prefabs/Network/NetworkPlayerPrefab.prefab";
        var pr = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var left = pr.transform.Find("Left Hand");
            var oldW = left.Find("Omni Watch"); if (oldW != null) Object.DestroyImmediate(oldW.gameObject);
            var w = new GameObject("Omni Watch").transform; w.SetParent(left, false); w.localPosition = new Vector3(0, 0, -0.08f);
            WatchMesh(w, 0);
            w.gameObject.SetActive(false);
            var g = new SerializedObject(pr.GetComponent<NetworkPlayerGear>()); g.FindProperty("watchVisual").objectReferenceValue = w.gameObject; g.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(pr, path);
            sb.AppendLine("network avatar: watch on the Left Hand, shown while worn");
        }
        finally { PrefabUtility.UnloadPrefabContents(pr); }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }

    static void Arr(SerializedObject so, string name, Object[] values)
    {
        var p = so.FindProperty(name); p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    public static string Save()
    {
        var s = EditorSceneManager.GetActiveScene();
        return $"saved {s.path}: {EditorSceneManager.SaveScene(s)}";
    }
}
