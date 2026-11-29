using System.Linq;
using System.Text;
using GarMonkz.Events;
using GarMonkz.Mining;
using GarMonkz.Shop;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildFeatures
{
    const string MatDir = "Assets/Materials/WeakSpot";

    static Material CopyMat(string src, string dst, bool zwrite)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Material>(dst);
        if (existing != null) return existing;
        var m = new Material(AssetDatabase.LoadAssetAtPath<Material>(src));
        m.SetTexture("_BaseMap", null);
        m.SetColor("_BaseColor", Color.white);
        if (zwrite && m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 1f);
        AssetDatabase.CreateAsset(m, dst);
        return m;
    }

    static void Set(Object o, string field, object value)
    {
        var so = new SerializedObject(o);
        var p = so.FindProperty(field);
        if (p == null) throw new System.Exception("No field " + field + " on " + o);
        switch (value)
        {
            case Object r: p.objectReferenceValue = r; break;
            case float f: p.floatValue = f; break;
            case int i: p.intValue = i; break;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static Bounds RendererBounds(GameObject root)
    {
        var rs = root.GetComponentsInChildren<Renderer>(true);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    public static string All()
    {
        var sb = new StringBuilder();
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "WeakSpot");
        var starMat = CopyMat("Assets/Materials/Mining/Ambient Particles (Alpha).mat", MatDir + "/Weak Spot Star.mat", true);
        var glowMat = CopyMat("Assets/Materials/Mining/Ambient Particles (Additive).mat", MatDir + "/Weak Spot Glow.mat", false);
        var sparkMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/Ambient Particles (Additive).mat");

        // ---- 1. Weak spots on every mining node ----
        int added = 0;
        var targets = Object.FindObjectsByType<OreNode>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(n => n.gameObject)
            .Concat(Object.FindObjectsByType<EventCrystalNode>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(n => n.gameObject));
        foreach (var go in targets)
        {
            var w = go.GetComponent<WeakSpotTarget>();
            if (w == null) { w = go.AddComponent<WeakSpotTarget>(); added++; }
            Set(w, "starMaterial", starMat);
            Set(w, "glowMaterial", glowMat);
            Set(w, "sparkMaterial", sparkMat);
            bool big = go.GetComponent<EventCrystalNode>() != null;
            Set(w, "starRadius", big ? 0.18f : 0.09f);
            Set(w, "hitRadius", big ? 0.24f : 0.13f);
            EditorUtility.SetDirty(go);
        }
        sb.AppendLine("WeakSpotTargets added: " + added + " (total " + targets.Count() + ")");

        // ---- 2. Headlamp on the Gorilla Rig head ----
        var player = Object.FindFirstObjectByType<GorillaLocomotion.Player>();
        var head = player.headCollider.transform;
        var lampT = head.Find("Headlamp");
        if (lampT == null)
        {
            lampT = new GameObject("Headlamp").transform;
            lampT.SetParent(head, false);
        }
        lampT.localPosition = new Vector3(0f, 0.07f, 0.05f);
        lampT.localRotation = Quaternion.Euler(4f, 0f, 0f); // tilted a touch down, like a real headlamp
        var light = lampT.GetComponent<Light>(); if (light == null) light = lampT.gameObject.AddComponent<Light>();
        light.type = LightType.Spot;
        light.lightmapBakeType = LightmapBakeType.Realtime;
        light.shadows = LightShadows.None;
        light.range = 10f; light.spotAngle = 42f; light.innerSpotAngle = 23f; light.intensity = 6f;
        light.color = new Color(1f, 0.94f, 0.82f);
        light.enabled = false; // turned on by HeadlampController once owned
        var lamp = lampT.GetComponent<HeadlampController>(); if (lamp == null) lamp = lampT.gameObject.AddComponent<HeadlampController>();
        Set(lamp, "spotLight", light);

        // ---- 3. Zone lighting profiles ----
        var pp = Object.FindFirstObjectByType<PlayerProgress>();
        var zb = new SerializedObject(pp).FindProperty("zoneBounds");
        var surfaceAmbient = new Color(0.2f, 0.16f, 0.12f);
        var hub = GameObject.Find("Cave Map/Hub Room");
        string[] zoneRoots = { null, null, "Zone 3 - Amethyst Geode Rift", "Zone 4 - Molten Magma Chasm", "Zone 5 - Void Crystal Abyss", "Zone 6 - Core Titan Vault" };
        string[] names = { "Zone 1", "Zone 2", "Zone 3 - Amethyst Geode Rift", "Zone 4 - Molten Magma Chasm", "Zone 5 - Void Crystal Abyss", "Zone 6 - Core Titan Vault" };
        // ambient, fog colour, fog density, light intensity scale, light range scale (deeper = darker, moodier)
        Color[] amb = { surfaceAmbient, surfaceAmbient, new Color(0.10f, 0.075f, 0.13f), new Color(0.075f, 0.04f, 0.03f), new Color(0.04f, 0.02f, 0.065f), new Color(0.022f, 0.018f, 0.035f) };
        Color[] fog = { Color.black, Color.black, new Color(0.06f, 0.025f, 0.09f), new Color(0.09f, 0.025f, 0.01f), new Color(0.025f, 0.006f, 0.05f), new Color(0.012f, 0.008f, 0.02f) };
        float[] dens = { 0f, 0f, 0.03f, 0.04f, 0.055f, 0.065f };
        float[] li = { 1f, 1f, 0.8f, 0.68f, 0.55f, 0.45f };
        float[] lr = { 1f, 1f, 0.92f, 0.85f, 0.78f, 0.72f };

        var so = new SerializedObject(lamp);
        var surface = so.FindProperty("surface");
        surface.FindPropertyRelative("name").stringValue = "Hub / Surface";
        surface.FindPropertyRelative("ambient").colorValue = surfaceAmbient;
        surface.FindPropertyRelative("fogColor").colorValue = Color.black;
        surface.FindPropertyRelative("fogDensity").floatValue = 0f;
        var zones = so.FindProperty("zones");
        zones.arraySize = 7;
        for (int i = 0; i < 7; i++)
        {
            var z = zones.GetArrayElementAtIndex(i);
            if (i == 0)
            {
                var hb = RendererBounds(hub);
                z.FindPropertyRelative("name").stringValue = "Hub Room";
                z.FindPropertyRelative("bounds").boundsValue = hb;
                z.FindPropertyRelative("lightsRoot").objectReferenceValue = null;
                z.FindPropertyRelative("ambient").colorValue = surfaceAmbient;
                z.FindPropertyRelative("fogColor").colorValue = Color.black;
                z.FindPropertyRelative("fogDensity").floatValue = 0f;
                z.FindPropertyRelative("lightIntensityScale").floatValue = 1f;
                z.FindPropertyRelative("lightRangeScale").floatValue = 1f;
                sb.AppendLine("Hub bounds " + hb);
                continue;
            }
            int k = i - 1;
            z.FindPropertyRelative("name").stringValue = names[k];
            z.FindPropertyRelative("bounds").boundsValue = zb.GetArrayElementAtIndex(k).boundsValue;
            z.FindPropertyRelative("lightsRoot").objectReferenceValue = zoneRoots[k] != null ? GameObject.Find("Cave Map/" + zoneRoots[k]).transform : null;
            z.FindPropertyRelative("ambient").colorValue = amb[k];
            z.FindPropertyRelative("fogColor").colorValue = fog[k];
            z.FindPropertyRelative("fogDensity").floatValue = dens[k];
            z.FindPropertyRelative("lightIntensityScale").floatValue = li[k];
            z.FindPropertyRelative("lightRangeScale").floatValue = lr[k];
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        // Keep fog enabled in the scene (density 0 = invisible) so fog shader variants are never stripped from builds.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0f;
        RenderSettings.fogColor = Color.black;

        // ---- 4. Shop panel reference ----
        var panel = Object.FindFirstObjectByType<TechShopPanel>();
        Set(panel, "headlamp", lamp);

        AssetDatabase.SaveAssets();
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        sb.AppendLine("Saved: " + EditorSceneManager.SaveScene(scene));
        return sb.ToString();
    }
}
