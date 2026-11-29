using System.Linq;
using System.Text;
using GarMonkz.Mining;
using GarMonkz.Networking;
using GarMonkz.Shop;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Physical-gear overhaul (scene + prefabs):
///  - Pickaxe Item / Backpack Item / Headlamp Item prefabs (grabbable, layer Ignore Raycast so locomotion never hits them)
///  - removes the pickaxe permanently mounted on the rig's right hand (players start with empty hands)
///  - 7 pickaxe tiers (T1 Wooden free ... T7 Prismatic) + backpack caps 0/10/20/35/50 on the PlayerEconomyManager
///  - replaces the tiny dispenser cabinet with a gear chute: hopper behind the Tech Panel -> slide under it -> catch tray
///  - NetworkPlayerPrefab: 7 tier materials, hand refs for the held pickaxe
/// Run Build(), then Save().
public static class BuildGear
{
    const string MatDir = "Assets/Materials/Gear";
    const string PrefabDir = "Assets/Prefabs/Shop";
    static StringBuilder sb;
    static int itemLayer = 2;

    static Material M(string path) => AssetDatabase.LoadAssetAtPath<Material>(path);

    static Material MakeMat(string name, string templatePath, Color c, Color? emission = null, float smooth = 0.2f, float metal = 0f)
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Gear");
        var path = MatDir + "/" + name + ".mat";
        var t = M(templatePath);
        var m = M(path);
        if (m == null) { m = new Material(t); AssetDatabase.CreateAsset(m, path); } else m.CopyPropertiesFromMaterial(t);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
        m.SetColor("_BaseColor", c); if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
        else { m.DisableKeyword("_EMISSION"); if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black); }
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Box(string name, Transform parent, Vector3 worldPos, Quaternion worldRot, Vector3 size, Material mat, bool collide = true, PhysicsMaterial pm = null)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(worldPos, worldRot);
        g.transform.localScale = size;
        g.GetComponent<Renderer>().sharedMaterial = mat;
        var col = g.GetComponent<BoxCollider>();
        if (!collide) Object.DestroyImmediate(col); else if (pm != null) col.sharedMaterial = pm;
        GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.BatchingStatic);
        return g;
    }

    static GameObject Part(PrimitiveType t, string name, Transform parent, Vector3 lpos, Vector3 leuler, Vector3 lscale, Material mat)
    {
        var g = GameObject.CreatePrimitive(t); g.name = name;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = lpos; g.transform.localEulerAngles = leuler; g.transform.localScale = lscale;
        g.GetComponent<Renderer>().sharedMaterial = mat;
        g.layer = itemLayer;
        return g;
    }

    static void SetLayer(GameObject g, int layer) { foreach (var t in g.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer; }

    static Material[] TierMaterials(Material wood) => new[]
    {
        wood,
        M("Assets/Materials/Mining/Pickaxe Head.mat"),            // Metal (the old Tier 1 iron head)
        M("Assets/Materials/Mining/Pickaxe Head T2 Gold.mat"),
        M("Assets/Materials/Mining/Pickaxe Head T3 Emerald.mat"),
        M("Assets/Materials/Mining/Pickaxe Head T4 Amethyst.mat"),
        M("Assets/Materials/Mining/Pickaxe Head T5 Void.mat"),
        M("Assets/Materials/Mining/Pickaxe Head T6 Prismatic.mat"),
    };

    static void SetMaterialArray(SerializedObject so, string prop, Material[] mats)
    {
        var p = so.FindProperty(prop); p.arraySize = mats.Length;
        for (int i = 0; i < mats.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = mats[i];
    }

    static void SetIntArray(SerializedObject so, string prop, int[] values)
    {
        var p = so.FindProperty(prop); p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).intValue = values[i];
    }

    // ------------------------------------------------------------------ prefabs
    static PickaxeItem BuildPickaxePrefab(Transform rigPickaxe, Material wood, Material rope)
    {
        var go = Object.Instantiate(rigPickaxe.gameObject);
        go.name = "Pickaxe Item";
        go.transform.SetParent(null, false);
        go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
        Object.DestroyImmediate(go.GetComponent<HandToolMount>());
        var rb = go.GetComponent<Rigidbody>() ?? go.AddComponent<Rigidbody>();
        rb.isKinematic = false; rb.useGravity = true; rb.mass = 1.2f; rb.linearDamping = 0.05f; rb.angularDamping = 0.3f;
        rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        // solid colliders for tumbling down the chute (the head trigger + PickaxeMiner stay as they were)
        var handle = go.AddComponent<BoxCollider>(); handle.center = new Vector3(0f, 0.2f, 0f); handle.size = new Vector3(0.05f, 0.62f, 0.05f);
        var headSolid = new GameObject("Head Solid"); headSolid.transform.SetParent(go.transform, false);
        var hs = headSolid.AddComponent<BoxCollider>(); hs.center = new Vector3(0f, 0.48f, 0f); hs.size = new Vector3(0.06f, 0.1f, 0.46f);

        var vis = go.GetComponent<PickaxeVisual>();
        var vso = new SerializedObject(vis);
        SetMaterialArray(vso, "tierMaterials", TierMaterials(wood));
        vso.FindProperty("followLocalEconomy").boolValue = false;
        vso.ApplyModifiedPropertiesWithoutUndo();

        // rustic rope bindings (Tier 1 only)
        var rustic = new GameObject("Rustic Rope"); rustic.transform.SetParent(go.transform, false);
        Part(PrimitiveType.Cylinder, "Head Binding A", rustic.transform, new Vector3(0, 0.46f, 0), Vector3.zero, new Vector3(0.075f, 0.012f, 0.075f), rope);
        Part(PrimitiveType.Cylinder, "Head Binding B", rustic.transform, new Vector3(0, 0.535f, 0), Vector3.zero, new Vector3(0.075f, 0.012f, 0.075f), rope);
        Part(PrimitiveType.Cylinder, "Head Lashing", rustic.transform, new Vector3(0, 0.5f, 0), new Vector3(90f, 0, 45f), new Vector3(0.02f, 0.05f, 0.02f), rope);
        Part(PrimitiveType.Cylinder, "Grip Wrap", rustic.transform, new Vector3(0, 0.02f, 0), Vector3.zero, new Vector3(0.052f, 0.07f, 0.052f), rope);

        var item = go.AddComponent<PickaxeItem>();
        var so = new SerializedObject(item);
        so.FindProperty("tier").intValue = 1;
        so.FindProperty("visual").objectReferenceValue = vis;
        var rp = so.FindProperty("rusticParts"); rp.arraySize = 1; rp.GetArrayElementAtIndex(0).objectReferenceValue = rustic;
        so.ApplyModifiedPropertiesWithoutUndo();

        SetLayer(go, itemLayer);
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/Pickaxe Item.prefab");
        Object.DestroyImmediate(go);
        return prefab.GetComponent<PickaxeItem>();
    }

    static BackpackItem BuildBackpackPrefab(Transform rigBagMesh)
    {
        var go = new GameObject("Backpack Item");
        foreach (Transform c in rigBagMesh)
        {
            var copy = Object.Instantiate(c.gameObject, go.transform, false);
            copy.name = c.name;
            foreach (var col in copy.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
        }
        var rb = go.AddComponent<Rigidbody>(); rb.mass = 1f; rb.angularDamping = 0.4f;
        rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, 0f, -0.02f); bc.size = new Vector3(0.28f, 0.34f, 0.17f);

        var lg = new GameObject("Level Tag"); lg.transform.SetParent(go.transform, false); lg.transform.localPosition = new Vector3(0f, -0.07f, -0.118f);
        var t = lg.AddComponent<TextMeshPro>(); t.text = "LV1"; t.fontSize = 0.55f; t.alignment = TextAlignmentOptions.Center; t.fontStyle = FontStyles.Bold;
        t.color = new Color(1f, 0.92f, 0.65f); t.rectTransform.sizeDelta = new Vector2(0.17f, 0.11f);
        t.enableAutoSizing = true; t.fontSizeMin = 0.2f; t.fontSizeMax = 0.55f;

        var item = go.AddComponent<BackpackItem>();
        var so = new SerializedObject(item);
        so.FindProperty("level").intValue = 1;
        so.FindProperty("tintRoot").objectReferenceValue = go.transform;
        so.FindProperty("levelLabel").objectReferenceValue = t;
        so.ApplyModifiedPropertiesWithoutUndo();
        SetLayer(go, itemLayer);
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/Backpack Item.prefab");
        Object.DestroyImmediate(go);
        return prefab.GetComponent<BackpackItem>();
    }

    static HeadlampItem BuildHeadlampPrefab()
    {
        var strap = M("Assets/Materials/Mining/Backpack Strap.mat");
        var body = M("Assets/Materials/Mining/Machine Body.mat");
        var lensMat = MakeMat("Headlamp Lens", "Assets/Materials/Mining/Glowing Crystal.mat", new Color(1f, 0.95f, 0.8f), new Color(1.6f, 1.45f, 1.1f), 0.9f);
        var go = new GameObject("Headlamp Item");
        Part(PrimitiveType.Cylinder, "Head Strap", go.transform, Vector3.zero, Vector3.zero, new Vector3(0.19f, 0.014f, 0.19f), strap);
        Part(PrimitiveType.Cylinder, "Strap Hole", go.transform, new Vector3(0, 0.001f, 0), Vector3.zero, new Vector3(0.15f, 0.015f, 0.15f), body).GetComponent<Renderer>().sharedMaterial = M("Assets/Materials/Mining/Drone Dark.mat") ?? body;
        Part(PrimitiveType.Cube, "Mount Plate", go.transform, new Vector3(0, 0.012f, 0.093f), Vector3.zero, new Vector3(0.06f, 0.035f, 0.02f), body);
        Part(PrimitiveType.Cylinder, "Lamp Housing", go.transform, new Vector3(0, 0.02f, 0.115f), new Vector3(90f, 0, 0), new Vector3(0.07f, 0.025f, 0.07f), body);
        var lens = Part(PrimitiveType.Cylinder, "Lens", go.transform, new Vector3(0, 0.02f, 0.141f), new Vector3(90f, 0, 0), new Vector3(0.058f, 0.003f, 0.058f), lensMat);
        var rb = go.AddComponent<Rigidbody>(); rb.mass = 0.3f; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.005f, 0.02f); bc.size = new Vector3(0.19f, 0.05f, 0.25f);
        var item = go.AddComponent<HeadlampItem>();
        var so = new SerializedObject(item); so.FindProperty("level").intValue = 1; so.FindProperty("lens").objectReferenceValue = lens.GetComponent<Renderer>(); so.ApplyModifiedPropertiesWithoutUndo();
        SetLayer(go, itemLayer);
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/Headlamp Item.prefab");
        Object.DestroyImmediate(go);
        return prefab.GetComponent<HeadlampItem>();
    }

    static void UpdateNetworkPrefab(Material wood)
    {
        const string path = "Assets/Prefabs/Network/NetworkPlayerPrefab.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var gear = root.GetComponent<NetworkPlayerGear>();
            var vis = root.GetComponentInChildren<PickaxeVisual>(true);
            var vso = new SerializedObject(vis); SetMaterialArray(vso, "tierMaterials", TierMaterials(wood)); vso.ApplyModifiedPropertiesWithoutUndo();
            var gso = new SerializedObject(gear);
            gso.FindProperty("leftHand").objectReferenceValue = root.transform.Find("Left Hand");
            gso.FindProperty("rightHand").objectReferenceValue = root.transform.Find("Right Hand");
            if (gso.FindProperty("pickaxeVisual").objectReferenceValue == null) gso.FindProperty("pickaxeVisual").objectReferenceValue = vis;
            gso.ApplyModifiedPropertiesWithoutUndo();
            vis.gameObject.SetActive(false); // shown only while the owner actually holds a pickaxe
            PrefabUtility.SaveAsPrefabAsset(root, path);
            sb.AppendLine("network prefab: 7 tier mats, hand refs set, pickaxe hidden until held");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // ------------------------------------------------------------------ gear chute
    static void BuildChute(ShopDispenser dispenser, PickaxeItem pick, BackpackItem bag, HeadlampItem lamp)
    {
        var machine = GameObject.Find("Mining Shop/Upgrade Machine").transform;
        if ((machine.lossyScale - Vector3.one).sqrMagnitude > 1e-4f || Quaternion.Angle(machine.rotation, Quaternion.identity) > 0.1f)
            sb.AppendLine("WARNING: Upgrade Machine is rotated/scaled - chute built in world axes");

        var oldCab = machine.Find("Dispenser Cabinet"); if (oldCab != null) Object.DestroyImmediate(oldCab.gameObject);
        var stand = machine.Find("Panel Stand"); if (stand != null) Object.DestroyImmediate(stand.gameObject);
        var old = machine.Find("Gear Chute"); if (old != null) Object.DestroyImmediate(old.gameObject);
        var panel = machine.Find("Tech Panel");
        const float PanelRaise = 0.15f;
        if (!SessionState.GetBool("BuildGear.PanelRaised", false) && panel.position.y < 0f) { panel.position += Vector3.up * PanelRaise; }
        SessionState.SetBool("BuildGear.PanelRaised", true);

        var root = new GameObject("Gear Chute").transform; root.SetParent(machine, true); root.position = Vector3.zero;
        var steel = M("Assets/Materials/Forge/Forge Steel.mat") ?? M("Assets/Materials/Mining/Machine Body.mat");
        var body = M("Assets/Materials/Mining/Machine Body.mat");
        var glow = M("Assets/Materials/Mining/Tech Panel Glow.mat");
        var glass = M("Assets/Materials/Mining/Dispenser Glass.mat");
        var hazard = M("Assets/Materials/Forge/Forge Hazard Yellow.mat") ?? glow;
        var slick = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(MatDir + "/Gear Chute Slide.physicMaterial");
        if (slick == null) { slick = new PhysicsMaterial("Gear Chute Slide"); AssetDatabase.CreateAsset(slick, MatDir + "/Gear Chute Slide.physicMaterial"); }
        slick.dynamicFriction = 0.04f; slick.staticFriction = 0.04f; slick.bounciness = 0.05f;
        slick.frictionCombine = PhysicsMaterialCombine.Minimum; slick.bounceCombine = PhysicsMaterialCombine.Minimum; EditorUtility.SetDirty(slick);

        const float X = 3.35f, F = -0.88f, xL = 2.90f, xR = 3.80f, W = 0.86f;
        var id = Quaternion.identity;
        // hopper behind the panel, against the Hub wall
        Box("Hopper Back", root, new Vector3(X, -0.065f, 5.54f), id, new Vector3(W + 0.08f, 1.63f, 0.04f), body, true, slick);
        // front wall stops well above the slide (bottom edge y 0.30) so wide pickaxe heads can't hook on it
        Box("Hopper Front", root, new Vector3(X, 0.545f, 4.76f), id, new Vector3(W + 0.08f, 0.49f, 0.04f), body, true, slick);
        Box("Hopper Lid", root, new Vector3(X, 0.79f, 5.15f), id, new Vector3(W + 0.12f, 0.04f, 0.86f), steel);
        foreach (var x in new[] { xL, xR })
        {
            Box("Hopper Side", root, new Vector3(x, -0.065f, 5.15f), id, new Vector3(0.04f, 1.63f, 0.8f), body, true, slick);
            Box("Chute Side", root, new Vector3(x, (F + -0.2f) * 0.5f, 4.375f), id, new Vector3(0.04f, -0.2f - F, 0.81f), steel, true, slick);
        }
        // slide: (z 5.50, y 0.00) -> (z 4.00, y -0.80)
        var top = new Vector3(X, 0f, 5.5f); var bot = new Vector3(X, F + 0.03f, 3.95f); // runs flush into the tray floor
        var up = (top - bot).normalized; var rot = Quaternion.LookRotation(up, Vector3.up);
        var normal = rot * Vector3.up;
        Box("Chute Slide", root, (top + bot) * 0.5f - normal * 0.02f, rot, new Vector3(W, 0.04f, (top - bot).magnitude + 0.02f), steel, true, slick);
        foreach (var x in new[] { xL + 0.03f, xR - 0.03f })
            Box("Slide Glow", root, new Vector3(x, 0f, 0f) + new Vector3(0, ((top + bot) * 0.5f).y, ((top + bot) * 0.5f).z) + normal * 0.005f, rot, new Vector3(0.012f, 0.012f, (top - bot).magnitude), glow, false);
        // catch tray
        Box("Catch Tray Floor", root, new Vector3(X, F + 0.015f, 3.775f), id, new Vector3(1.0f, 0.03f, 0.55f), steel);
        Box("Tray Lip Front", root, new Vector3(X, F + 0.05f, 3.49f), id, new Vector3(1.06f, 0.1f, 0.03f), hazard);
        foreach (var x in new[] { 2.835f, 3.865f }) Box("Tray Lip Side", root, new Vector3(x, F + 0.05f, 3.775f), id, new Vector3(0.03f, 0.1f, 0.57f), hazard);
        Box("Tray Glow", root, new Vector3(X, F + 0.102f, 3.49f), id, new Vector3(1.06f, 0.008f, 0.008f), glow, false);

        // sign on the hopper face, above the panel
        var sg = new GameObject("Gear Chute Sign"); sg.transform.SetParent(root, false); sg.transform.position = new Vector3(X, 0.6f, 4.735f);
        var t = sg.AddComponent<TextMeshPro>(); t.text = "GEAR CHUTE\n<size=55%>purchases drop into the tray below</size>"; t.alignment = TextAlignmentOptions.Center;
        t.fontStyle = FontStyles.Bold; t.color = new Color(0.4f, 0.95f, 1f); t.rectTransform.sizeDelta = new Vector2(0.72f, 0.22f);
        t.enableAutoSizing = true; t.fontSizeMin = 0.3f; t.fontSizeMax = 1.2f;

        // dispenser wiring
        var spawn = dispenser.transform.Find("Chute Spawn Point");
        spawn.SetPositionAndRotation(new Vector3(X, 0.55f, 5.15f), Quaternion.LookRotation(Vector3.back, Vector3.right)); // pickaxe: lying flat, handle across the chute, picks down the slope
        var flashT = dispenser.transform.Find("Dispense Flash"); if (flashT != null) flashT.position = new Vector3(X, -0.55f, 3.85f);
        var tray = dispenser.transform.Find("Tray Point") ?? new GameObject("Tray Point").transform;
        tray.SetParent(dispenser.transform, false); tray.position = new Vector3(X, F + 0.1f, 3.78f);
        var so = new SerializedObject(dispenser);
        so.FindProperty("spawnPoint").objectReferenceValue = spawn;
        so.FindProperty("trayPoint").objectReferenceValue = tray;
        so.FindProperty("pickaxePrefab").objectReferenceValue = pick;
        so.FindProperty("backpackPrefab").objectReferenceValue = bag;
        so.FindProperty("headlampPrefab").objectReferenceValue = lamp;
        so.FindProperty("chuteBounds").boundsValue = new Bounds(new Vector3(X, -0.045f, 4.905f), new Vector3(W, 1.65f, 1.31f));
        so.FindProperty("slideDirection").vector3Value = (bot - top).normalized;
        so.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine($"gear chute built; panel at {panel.position}; spawn {spawn.position}; tray {tray.position}");
    }

    // ------------------------------------------------------------------ entry
    public static string Build()
    {
        sb = new StringBuilder();
        var wood = MakeMat("Pickaxe Head T1 Wood", "Assets/Materials/Mining/Pickaxe Head.mat", new Color(0.46f, 0.3f, 0.16f), null, 0.15f, 0f);
        var rope = MakeMat("Pickaxe Rope", "Assets/Materials/Mining/Pickaxe Handle.mat", new Color(0.78f, 0.66f, 0.42f), null, 0.05f, 0f);

        // 1. clean slate: the right hand's permanently mounted pickaxe is turned into the physical Pickaxe Item prefab
        var rigPick = Object.FindObjectsByType<PickaxeVisual>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Select(v => v.transform).FirstOrDefault(t => t.root.name == "Gorilla Rig");
        PickaxeItem pick;
        if (rigPick != null)
        {
            pick = BuildPickaxePrefab(rigPick, wood, rope);
            Object.DestroyImmediate(rigPick.gameObject);
            sb.AppendLine("removed hand-mounted pickaxe from the rig; built Pickaxe Item prefab");
        }
        else
        {
            pick = AssetDatabase.LoadAssetAtPath<PickaxeItem>(PrefabDir + "/Pickaxe Item.prefab");
            sb.AppendLine("rig has no mounted pickaxe (already removed); reusing Pickaxe Item prefab");
        }
        var bagSocket = Object.FindFirstObjectByType<BackpackInventory>(FindObjectsInactive.Include);
        var bagMesh = new SerializedObject(bagSocket).FindProperty("backpackMesh").objectReferenceValue as GameObject;
        var bag = BuildBackpackPrefab(bagMesh.transform);
        var lamp = BuildHeadlampPrefab();
        sb.AppendLine("built Backpack Item + Headlamp Item prefabs");

        // stray gear in the scene (nothing may be pre-given)
        foreach (var g in Object.FindObjectsByType<HandGrabbable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!(g is GearItem) && !(g is HazardScannerGadget)) continue;
            sb.AppendLine("removed pre-placed " + g.name); Object.DestroyImmediate(g.gameObject);
        }

        // 2. economy: 7 tiers (T1 Wooden free), strict bag caps
        var econ = Object.FindFirstObjectByType<PlayerEconomyManager>(FindObjectsInactive.Include);
        var eso = new SerializedObject(econ);
        SetIntArray(eso, "backpackCapacities", new[] { 0, 10, 20, 35, 50 });
        SetIntArray(eso, "backpackUpgradeCosts", new[] { 25, 75, 200, 500 });
        SetIntArray(eso, "pickaxeDamageByTier", new[] { 1, 2, 3, 5, 8, 12, 18 });
        SetIntArray(eso, "pickaxeUpgradeCosts", new[] { 40, 120, 300, 750, 1800, 4000 });
        eso.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine("economy: bag caps 0/10/20/35/50, pickaxe tiers 1-7 dmg 1/2/3/5/8/12/18, costs FREE/40/120/300/750/1800/4000");

        // 3. chute + network prefab
        BuildChute(Object.FindFirstObjectByType<ShopDispenser>(), pick, bag, lamp);
        UpdateNetworkPrefab(wood);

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
