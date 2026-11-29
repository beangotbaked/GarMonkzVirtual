using System.Linq;
using System.Text;
using GarMonkz.Mining;
using GarMonkz.Shop;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Builds the Storage Locker Station in the Cave Hub Room (north wall, west of the cave entrance - mirroring the Tech
/// Shop on the other side): withdraw chute (same geometry as the proven gear chute), locker cabinet, a clone of the
/// Tech Panel driven by StorageLockerPanel, and the glowing DEPOSIT tray. Moves the static "Ore: 0" sign to the west
/// wall to make room. Re-runnable. Run Build(), then Save().
public static class BuildLocker
{
    const string GearMatDir = "Assets/Materials/Gear";
    static StringBuilder sb;
    static Material M(string p) => AssetDatabase.LoadAssetAtPath<Material>(p);

    static GameObject Box(string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 size, Material mat, bool collide = true, PhysicsMaterial pm = null, int layer = 0)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, rot);
        g.transform.localScale = size;
        g.GetComponent<Renderer>().sharedMaterial = mat;
        var col = g.GetComponent<BoxCollider>();
        if (!collide) Object.DestroyImmediate(col); else if (pm != null) col.sharedMaterial = pm;
        g.layer = layer;
        GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.BatchingStatic);
        return g;
    }

    static TextMeshPro Label(string name, Transform parent, Vector3 pos, string text, Color color, Vector2 size, float maxFont)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.position = pos; // faces -z (readable from the room)
        var t = g.AddComponent<TextMeshPro>(); t.text = text; t.alignment = TextAlignmentOptions.Center; t.fontStyle = FontStyles.Bold;
        t.color = color; t.rectTransform.sizeDelta = size; t.enableAutoSizing = true; t.fontSizeMin = 0.2f; t.fontSizeMax = maxFont;
        return t;
    }

    static Material GlowMat()
    {
        var path = GearMatDir + "/Deposit Glow.mat";
        var m = M(path);
        if (m == null) { m = new Material(M("Assets/Materials/Mining/Glowing Crystal.mat")); AssetDatabase.CreateAsset(m, path); }
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
        m.SetColor("_BaseColor", new Color(0.3f, 1f, 0.78f));
        m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.35f, 1.4f, 1.05f));
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ withdraw chute (same geometry as the shop's)
    static ShopDispenser BuildChute(Transform root, float X, ShopDispenser mainDispenser, Material body, Material steel, Material glow, Material hazard, PhysicsMaterial slick)
    {
        const float F = -0.88f, W = 0.86f;
        float xL = X - 0.45f, xR = X + 0.45f;
        var id = Quaternion.identity;
        var g = new GameObject("Locker Chute").transform; g.SetParent(root, false);
        Box("Hopper Back", g, new Vector3(X, -0.065f, 5.54f), id, new Vector3(W + 0.08f, 1.63f, 0.04f), body, true, slick);
        Box("Hopper Front", g, new Vector3(X, 0.545f, 4.76f), id, new Vector3(W + 0.08f, 0.49f, 0.04f), body, true, slick);
        Box("Hopper Lid", g, new Vector3(X, 0.79f, 5.15f), id, new Vector3(W + 0.12f, 0.04f, 0.86f), steel);
        foreach (var x in new[] { xL, xR })
        {
            Box("Hopper Side", g, new Vector3(x, -0.065f, 5.15f), id, new Vector3(0.04f, 1.63f, 0.8f), body, true, slick);
            Box("Chute Side", g, new Vector3(x, (F - 0.2f) * 0.5f, 4.375f), id, new Vector3(0.04f, -0.2f - F, 0.81f), steel, true, slick);
        }
        var top = new Vector3(X, 0f, 5.5f); var bot = new Vector3(X, F + 0.03f, 3.95f);
        var rot = Quaternion.LookRotation((top - bot).normalized, Vector3.up); var normal = rot * Vector3.up; var mid = (top + bot) * 0.5f;
        Box("Chute Slide", g, mid - normal * 0.02f, rot, new Vector3(W, 0.04f, (top - bot).magnitude + 0.02f), steel, true, slick);
        foreach (var x in new[] { xL + 0.03f, xR - 0.03f })
            Box("Slide Glow", g, new Vector3(x, mid.y, mid.z) + normal * 0.005f, rot, new Vector3(0.012f, 0.012f, (top - bot).magnitude), glow, false);
        Box("Catch Tray Floor", g, new Vector3(X, F + 0.015f, 3.775f), id, new Vector3(1.0f, 0.03f, 0.55f), steel);
        Box("Tray Lip Front", g, new Vector3(X, F + 0.05f, 3.49f), id, new Vector3(1.06f, 0.1f, 0.03f), hazard);
        foreach (var x in new[] { X - 0.515f, X + 0.515f }) Box("Tray Lip Side", g, new Vector3(x, F + 0.05f, 3.775f), id, new Vector3(0.03f, 0.1f, 0.57f), hazard);
        Box("Tray Glow", g, new Vector3(X, F + 0.102f, 3.49f), id, new Vector3(1.06f, 0.008f, 0.008f), glow, false);
        Label("Chute Sign", g, new Vector3(X, 0.55f, 4.735f), "LOCKER CHUTE\n<size=55%>withdrawals drop into the tray below</size>", new Color(0.4f, 0.95f, 1f), new Vector2(0.78f, 0.24f), 1.2f);

        var dGo = new GameObject("Locker Chute Dispenser"); dGo.transform.SetParent(g, false);
        var spawn = new GameObject("Chute Spawn Point").transform; spawn.SetParent(dGo.transform, false);
        spawn.SetPositionAndRotation(new Vector3(X, 0.55f, 5.15f), Quaternion.LookRotation(Vector3.back, Vector3.right));
        var tray = new GameObject("Tray Point").transform; tray.SetParent(dGo.transform, false); tray.position = new Vector3(X, F + 0.1f, 3.78f);
        var lg = new GameObject("Dispense Flash"); lg.transform.SetParent(dGo.transform, false); lg.transform.position = new Vector3(X, -0.55f, 3.85f);
        var light = lg.AddComponent<Light>(); light.type = LightType.Point; light.color = new Color(0.4f, 0.95f, 1f); light.range = 1.6f; light.intensity = 0f; light.enabled = false;
        var d = dGo.AddComponent<ShopDispenser>();
        var mso = new SerializedObject(mainDispenser);
        var so = new SerializedObject(d);
        so.FindProperty("isMainShopDispenser").boolValue = false;
        so.FindProperty("spawnPoint").objectReferenceValue = spawn;
        so.FindProperty("trayPoint").objectReferenceValue = tray;
        so.FindProperty("flashLight").objectReferenceValue = light;
        foreach (var p in new[] { "pickaxePrefab", "backpackPrefab", "headlampPrefab" }) so.FindProperty(p).objectReferenceValue = mso.FindProperty(p).objectReferenceValue;
        so.FindProperty("chuteBounds").boundsValue = new Bounds(new Vector3(X, -0.045f, 4.905f), new Vector3(W, 1.65f, 1.31f));
        so.FindProperty("slideDirection").vector3Value = (bot - top).normalized;
        so.ApplyModifiedPropertiesWithoutUndo();
        return d;
    }

    // ------------------------------------------------------------------ panel clone
    static readonly string[] PanelFields =
    {
        "scrollRect", "listViewport", "listContent", "rowTemplate", "listZone", "scrollUpPad", "scrollDownPad", "scrollUpGlow", "scrollDownGlow",
        "detailBadge", "detailBadgeLabel", "detailName", "detailStats", "detailPrice", "detailStatus", "moneyText",
        "holdPad", "holdBackground", "holdFill", "holdLabel", "holdAudio",
    };

    static string RelPath(Transform t, Transform root)
    {
        if (t == root) return "";
        var s = t.name; while (t.parent != root) { t = t.parent; s = t.name + "/" + s; }
        return s;
    }

    static StorageLockerPanel ClonePanel(Transform root, TechShopPanel shopPanel, StorageLocker locker, Vector3 pos)
    {
        var src = shopPanel.transform;
        var clone = Object.Instantiate(src.gameObject, root, true).transform;
        clone.name = "Storage Panel";
        clone.SetPositionAndRotation(pos, src.rotation);
        // runtime-built rows never exist in edit mode, but be safe: keep only the template
        var content = clone.Find("Panel Canvas/Root/Catalog/Viewport/Content");
        for (int i = content.childCount - 1; i >= 0; i--) if (content.GetChild(i).name != "Row Template") Object.DestroyImmediate(content.GetChild(i).gameObject);
        Object.DestroyImmediate(clone.GetComponent<TechShopPanel>());
        var panel = clone.gameObject.AddComponent<StorageLockerPanel>();

        var from = new SerializedObject(shopPanel);
        var to = new SerializedObject(panel);
        to.FindProperty("locker").objectReferenceValue = locker;
        foreach (var f in PanelFields)
        {
            var c = from.FindProperty(f).objectReferenceValue as Component;
            if (c == null) { sb.AppendLine("  panel field " + f + " has no source"); continue; }
            var path = RelPath(c.transform, src);
            var target = path == "" ? clone : clone.Find(path);
            to.FindProperty(f).objectReferenceValue = target != null ? target.GetComponent(c.GetType()) : null;
            if (target == null) sb.AppendLine("  panel field " + f + " NOT mapped (" + path + ")");
        }
        to.ApplyModifiedPropertiesWithoutUndo();

        clone.Find("Panel Canvas/Root/Header/Title").GetComponent<TMP_Text>().text = "STORAGE LOCKER";
        clone.Find("Panel Canvas/Root/Header/Money").GetComponent<TMP_Text>().text = "0 items stored";
        clone.Find("Panel Canvas/Root/Hold To Buy Pad").name = "Hold To Withdraw Pad";
        clone.Find("Panel Canvas/Root/Hold To Withdraw Pad/Label").GetComponent<TMP_Text>().text = "HOLD TO WITHDRAW";
        var details = clone.Find("Panel Canvas/Root/Details");
        details.Find("Name").GetComponent<TMP_Text>().text = "Locker is empty";
        details.Find("Price").GetComponent<TMP_Text>().text = "";
        return panel;
    }

    // ------------------------------------------------------------------ entry
    public static string Build()
    {
        sb = new StringBuilder();
        var shopRoot = GameObject.Find("Mining Shop").transform;
        var old = shopRoot.Find("Storage Locker"); if (old != null) Object.DestroyImmediate(old.gameObject);

        var body = M("Assets/Materials/Mining/Machine Body.mat");
        var steel = M("Assets/Materials/Forge/Forge Steel.mat") ?? body;
        var glow = M("Assets/Materials/Mining/Tech Panel Glow.mat");
        var hazard = M("Assets/Materials/Forge/Forge Hazard Yellow.mat") ?? glow;
        var dark = M("Assets/Materials/Mining/Drone Dark.mat") ?? body;
        var slick = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(GearMatDir + "/Gear Chute Slide.physicMaterial");
        var depositGlow = GlowMat();

        // make room: the static "Ore: 0" sign moves to the west wall
        var sign = GameObject.Find("Ore Counter Sign");
        if (sign != null)
        {
            sign.transform.SetPositionAndRotation(new Vector3(-2.17f, 0.02f, 4.55f), Quaternion.Euler(0f, 270f, 0f));
            sb.AppendLine("moved 'Ore Counter Sign' to the west wall at " + sign.transform.position);
        }

        var root = new GameObject("Storage Locker").transform; root.SetParent(shopRoot, true); root.position = Vector3.zero;
        var mainDispenser = Object.FindObjectsByType<ShopDispenser>(FindObjectsSortMode.None).First(d => new SerializedObject(d).FindProperty("isMainShopDispenser").boolValue);
        var locker = root.gameObject.AddComponent<StorageLocker>();

        // 1. withdraw chute (west part)
        var chute = BuildChute(root, -1.48f, mainDispenser, body, steel, glow, hazard, slick);

        // 2. cabinet with locker doors
        const float F = -0.88f, CX = -0.47f;
        var id = Quaternion.identity;
        var cab = new GameObject("Locker Cabinet").transform; cab.SetParent(root, false);
        Box("Cabinet Body", cab, new Vector3(CX, 0.02f, 5.03f), id, new Vector3(0.9f, 1.8f, 1.06f), body);
        Box("Cabinet Top Trim", cab, new Vector3(CX, 0.93f, 5.0f), id, new Vector3(0.94f, 0.03f, 1.1f), steel, false);
        for (int i = 0; i < 2; i++)
        {
            float x = CX - 0.215f + i * 0.43f;
            Box("Locker Door", cab, new Vector3(x, 0.66f, 4.495f), id, new Vector3(0.4f, 0.44f, 0.02f), steel, false);
            for (int v = 0; v < 4; v++) Box("Door Vent", cab, new Vector3(x, 0.8f - v * 0.04f, 4.483f), id, new Vector3(0.26f, 0.012f, 0.008f), dark, false);
            Box("Door Handle", cab, new Vector3(x + 0.14f, 0.6f, 4.477f), id, new Vector3(0.025f, 0.12f, 0.025f), steel, false);
            Box("Lock LED", cab, new Vector3(x - 0.14f, 0.52f, 4.482f), id, new Vector3(0.03f, 0.03f, 0.01f), depositGlow, false);
        }
        Box("Header Plate", cab, new Vector3(CX, 1.03f, 4.53f), id, new Vector3(0.94f, 0.16f, 0.04f), dark, false);
        Box("Header Glow", cab, new Vector3(CX, 0.952f, 4.508f), id, new Vector3(0.94f, 0.01f, 0.01f), depositGlow, false);
        Label("Header Sign", cab, new Vector3(CX, 1.03f, 4.505f), "STORAGE LOCKER", new Color(0.45f, 1f, 0.8f), new Vector2(0.88f, 0.13f), 1.1f);

        // 3. panel (clone of the Tech Panel, same height + tilt)
        var shopPanel = Object.FindFirstObjectByType<TechShopPanel>();
        var panel = ClonePanel(root, shopPanel, locker, new Vector3(CX, shopPanel.transform.position.y, shopPanel.transform.position.z));

        // 4. glowing deposit tray, in front of the cabinet under the panel
        var bin = new GameObject("Deposit Tray").transform; bin.SetParent(root, false);
        const float BW = 0.76f, BZ0 = 3.95f, BZ1 = 4.46f, Rim = -0.5f;
        float bz = (BZ0 + BZ1) * 0.5f, depth = BZ1 - BZ0, h = Rim - F;
        Box("Tray Floor", bin, new Vector3(CX, F + 0.015f, bz), id, new Vector3(BW, 0.03f, depth), steel);
        Box("Tray Front", bin, new Vector3(CX, F + h * 0.5f, BZ0 + 0.015f), id, new Vector3(BW, h, 0.03f), steel);
        Box("Tray Back", bin, new Vector3(CX, F + h * 0.5f, BZ1 - 0.015f), id, new Vector3(BW, h, 0.03f), steel);
        foreach (var x in new[] { CX - BW * 0.5f + 0.015f, CX + BW * 0.5f - 0.015f })
            Box("Tray Side", bin, new Vector3(x, F + h * 0.5f, bz), id, new Vector3(0.03f, h, depth), steel);
        var glows = new[]
        {
            Box("Rim Glow Front", bin, new Vector3(CX, Rim + 0.005f, BZ0 + 0.015f), id, new Vector3(BW + 0.01f, 0.012f, 0.036f), depositGlow, false),
            Box("Rim Glow Back", bin, new Vector3(CX, Rim + 0.005f, BZ1 - 0.015f), id, new Vector3(BW + 0.01f, 0.012f, 0.036f), depositGlow, false),
            Box("Rim Glow L", bin, new Vector3(CX - BW * 0.5f + 0.015f, Rim + 0.005f, bz), id, new Vector3(0.036f, 0.012f, depth), depositGlow, false),
            Box("Rim Glow R", bin, new Vector3(CX + BW * 0.5f - 0.015f, Rim + 0.005f, bz), id, new Vector3(0.036f, 0.012f, depth), depositGlow, false),
            Box("Floor Glow", bin, new Vector3(CX, F + 0.032f, bz), id, new Vector3(BW - 0.12f, 0.004f, depth - 0.12f), depositGlow, false),
        };
        foreach (var gr in glows) GameObjectUtility.SetStaticEditorFlags(gr, 0); // emission is animated
        var lgo = new GameObject("Deposit Glow Light"); lgo.transform.SetParent(bin, false); lgo.transform.position = new Vector3(CX, -0.6f, bz);
        var light = lgo.AddComponent<Light>(); light.type = LightType.Point; light.color = new Color(0.35f, 1f, 0.75f); light.range = 1.2f; light.intensity = 0.8f; light.shadows = LightShadows.None;
        var count = Label("Deposit Label", bin, new Vector3(CX, -0.69f, BZ0 - 0.003f), "DEPOSIT\n<size=55%>0 items in locker</size>", new Color(0.45f, 1f, 0.8f), new Vector2(0.7f, 0.3f), 1.1f);
        var trig = new GameObject("Deposit Trigger"); trig.transform.SetParent(bin, false); trig.layer = 2;
        trig.transform.position = new Vector3(CX, F + 0.21f, bz);
        var tc = trig.AddComponent<BoxCollider>(); tc.isTrigger = true; tc.size = new Vector3(BW - 0.06f, 0.42f, depth - 0.06f);
        var slot = trig.AddComponent<DepositSlot>();
        var dso = new SerializedObject(slot);
        dso.FindProperty("locker").objectReferenceValue = locker;
        var gp = dso.FindProperty("glowRenderers"); gp.arraySize = glows.Length;
        for (int i = 0; i < glows.Length; i++) gp.GetArrayElementAtIndex(i).objectReferenceValue = glows[i].GetComponent<Renderer>();
        dso.FindProperty("glowLight").objectReferenceValue = light;
        dso.FindProperty("countText").objectReferenceValue = count;
        dso.ApplyModifiedPropertiesWithoutUndo();

        // 5. locker wiring: withdraw chute, gadget prefabs (same as the shop's), one prefab per ore/crystal type
        var shopSo = new SerializedObject(shopPanel);
        var lso = new SerializedObject(locker);
        lso.FindProperty("chute").objectReferenceValue = chute;
        foreach (var p in new[] { "scannerPrefab", "dynamitePrefab", "droneCorePrefab" }) lso.FindProperty(p).objectReferenceValue = shopSo.FindProperty(p).objectReferenceValue;
        var chunks = AssetDatabase.FindAssets("t:Prefab").Select(AssetDatabase.GUIDToAssetPath)
            .Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p).GetComponent<OreChunk>()).Where(c => c != null)
            .GroupBy(c => c.Type).Select(g => g.First()).OrderBy(c => (int)c.Type).ToArray();
        var cp = lso.FindProperty("chunkPrefabs"); cp.arraySize = chunks.Length;
        for (int i = 0; i < chunks.Length; i++) cp.GetArrayElementAtIndex(i).objectReferenceValue = chunks[i];
        lso.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine($"storage locker built: chute at x=-1.48, cabinet + panel at x={CX}, deposit tray; {chunks.Length}/{ChunkInfo.Count} chunk types wired");

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }

    public static string Save()
    {
        var s = EditorSceneManager.GetActiveScene();
        return $"saved {s.path}: {EditorSceneManager.SaveScene(s)}";
    }
}
