using System.Collections.Generic;
using System.Linq;
using System.Text;
using GarMonkz.Mining;
using GarMonkz.Overworld;
using GarMonkz.Survival;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Builds the Overworld Sky-Pillar above an ocean, its 4 summit portals (THE MINES + 3 sealedMat "???"), the matching
/// return portal in the Cave Hub Room, moves the player spawn to the summit plaza, and applies the two cave fixes
/// (zone triggers never block locomotion; lift call buttons at gorilla reach). Re-runnable: rebuilds from scratch.
/// All walkable/climbable stone uses the first layer of GorillaLocomotion.Player.locomotionEnabledLayers.
public static class BuildOverworld
{
    static readonly Vector3 C = new Vector3(-600f, 0f, -600f);   // pillar axis (x,z)
    const float WaterY = 30f, TopY = 95f, PlazaR = 13f, OceanSize = 1000f;
    const float StairStartPhi = 135f, StairDPhi = 7.5f, StairRise = 0.42f; const int StairSteps = 72;
    const string MatDir = "Assets/Materials/Overworld";

    static System.Random rng;
    static int walkLayer;
    static int objects;
    static Material stone, stoneAlt, stoneDark, carved, carvedAlt, moss, mossLight, vine, leaf, runeGlow, gold, crystalCyan, crystalGold,
        crystalPurple, darkEnergy, sealedMat, water, waterDeep, foam, veilCyan, veilGold, veilPurple, iron, partAdd, partAlpha;

    static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
    static Vector3 Out(float phiDeg) { float a = phiDeg * Mathf.Deg2Rad; return new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)); }
    static Vector3 At(float phiDeg, float radius, float y) => C + Out(phiDeg) * radius + Vector3.up * y;

    static float PR(float y)
    {
        float t = Mathf.Clamp01((y - 18f) / (TopY - 18f));
        float r = Mathf.Lerp(17.5f, 10.8f, Mathf.Pow(t, 0.85f)) + 0.7f * Mathf.Sin(y * 0.23f);
        return r + Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(85f, 93f, y)) * 1.0f;
    }

    // ------------------------------------------------------------------ helpers
    static GameObject Prim(PrimitiveType t, string name, Transform parent, Vector3 lpos, Quaternion lrot, Vector3 lscale, Material m, bool collide, bool isStatic = true)
    {
        var g = GameObject.CreatePrimitive(t); g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = lpos; g.transform.localRotation = lrot; g.transform.localScale = lscale;
        g.GetComponent<Renderer>().sharedMaterial = m;
        var col = g.GetComponent<Collider>();
        if (!collide) Object.DestroyImmediate(col);
        else
        {
            if (t == PrimitiveType.Cylinder || t == PrimitiveType.Sphere || t == PrimitiveType.Capsule)
            {
                Object.DestroyImmediate(col);
                g.AddComponent<MeshCollider>().sharedMesh = g.GetComponent<MeshFilter>().sharedMesh;
            }
            g.layer = walkLayer;
        }
        if (isStatic) GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.BatchingStatic);
        objects++;
        return g;
    }

    static Transform Group(string name, Transform parent)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false); return g.transform;
    }

    static Material MakeMat(string name, Material template, Color baseCol, Color? emission = null, float smooth = -1f, float metallic = -1f)
    {
        var path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(template); AssetDatabase.CreateAsset(m, path); }
        else { m.shader = template.shader; m.CopyPropertiesFromMaterial(template); }
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", null);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseCol);
        if (m.HasProperty("_Color")) m.SetColor("_Color", baseCol);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else
        {
            m.DisableKeyword("_EMISSION"); if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }
        if (smooth >= 0f && m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (metallic >= 0f && m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void Materials()
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Overworld");
        var opaque = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/Hub Stone.mat");
        var glow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/Glowing Crystal.mat");
        var glass = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/Dispenser Glass.mat");
        partAdd = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/Ambient Particles (Additive).mat");
        partAlpha = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mining/Ambient Particles (Alpha).mat");
        iron = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Shaft/Door Iron.mat");

        stone = MakeMat("Pillar Stone", opaque, new Color(0.50f, 0.48f, 0.44f), null, 0.12f, 0f);
        stoneAlt = MakeMat("Pillar Stone Alt", opaque, new Color(0.40f, 0.39f, 0.37f), null, 0.1f, 0f);
        stoneDark = MakeMat("Pillar Core Stone", opaque, new Color(0.24f, 0.24f, 0.26f), null, 0.08f, 0f);
        carved = MakeMat("Carved Stone", opaque, new Color(0.66f, 0.63f, 0.57f), null, 0.2f, 0f);
        carvedAlt = MakeMat("Carved Stone Alt", opaque, new Color(0.57f, 0.55f, 0.50f), null, 0.18f, 0f);
        moss = MakeMat("Moss", opaque, new Color(0.20f, 0.40f, 0.12f), null, 0.05f, 0f);
        mossLight = MakeMat("Moss Light", opaque, new Color(0.34f, 0.55f, 0.18f), null, 0.05f, 0f);
        vine = MakeMat("Vine", opaque, new Color(0.15f, 0.33f, 0.10f), null, 0.1f, 0f);
        leaf = MakeMat("Vine Leaf", opaque, new Color(0.26f, 0.52f, 0.16f), null, 0.15f, 0f);
        sealedMat = MakeMat("Sealed Stone", opaque, new Color(0.09f, 0.08f, 0.12f), null, 0.6f, 0.1f);
        gold = MakeMat("Ancient Gold", opaque, new Color(0.86f, 0.66f, 0.22f), new Color(0.12f, 0.08f, 0.01f), 0.75f, 0.85f);
        runeGlow = MakeMat("Rune Glow", glow, new Color(0.35f, 0.95f, 1f), new Color(0.25f, 1.6f, 2.0f), 0.6f, 0f);
        crystalCyan = MakeMat("Portal Crystal Cyan", glow, new Color(0.4f, 0.95f, 1f), new Color(0.3f, 1.5f, 2.0f), 0.95f, 0f);
        crystalGold = MakeMat("Portal Crystal Gold", glow, new Color(1f, 0.82f, 0.35f), new Color(2.0f, 1.3f, 0.3f), 0.95f, 0f);
        crystalPurple = MakeMat("Portal Crystal Purple", glow, new Color(0.6f, 0.3f, 0.95f), new Color(0.9f, 0.25f, 1.8f), 0.95f, 0f);
        darkEnergy = MakeMat("Dark Energy", glow, new Color(0.55f, 0.15f, 0.9f), new Color(1.2f, 0.2f, 2.2f), 0.5f, 0f);
        water = MakeMat("Ocean Water", glass, new Color(0.10f, 0.42f, 0.58f, 0.72f), null, 0.96f, 0f);
        waterDeep = MakeMat("Ocean Depths", opaque, new Color(0.02f, 0.10f, 0.18f), null, 0.3f, 0f);
        foam = MakeMat("Sea Foam", glass, new Color(0.9f, 0.97f, 1f, 0.55f), null, 0.5f, 0f);
        veilCyan = MakeMat("Portal Veil Cyan", glass, new Color(0.25f, 0.85f, 1f, 0.55f), new Color(0.2f, 1.1f, 1.6f), 0.9f, 0f);
        veilGold = MakeMat("Portal Veil Gold", glass, new Color(1f, 0.8f, 0.3f, 0.7f), new Color(1.6f, 1.0f, 0.2f), 0.9f, 0f);
        veilPurple = MakeMat("Sealed Veil Purple", glass, new Color(0.35f, 0.1f, 0.6f, 0.35f), new Color(0.5f, 0.1f, 0.9f), 0.9f, 0f);
    }

    // ------------------------------------------------------------------ stair helix test (carves rock out of the step band)
    static bool InStairBand(float phi, float yLow, float yHigh)
    {
        float d = Mathf.Repeat(phi - StairStartPhi, 360f);
        for (int k = 0; k < 3; k++)
        {
            float i = (d + 360f * k) / StairDPhi;
            if (i < -1.5f || i > StairSteps + 1.5f) continue;
            float sy = TopY - StairRise * (i + 1f);
            if (yLow < sy + 2.8f && yHigh > sy - 0.6f) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ entry
    public static string Run()
    {
        rng = new System.Random(20261128);
        objects = 0;
        var sb = new StringBuilder();
        var scene = EditorSceneManager.GetActiveScene();
        var player = Object.FindFirstObjectByType<GorillaLocomotion.Player>();
        int mask = player.locomotionEnabledLayers.value;
        walkLayer = 0; for (int i = 0; i < 32; i++) if ((mask & (1 << i)) != 0) { walkLayer = i; break; }
        sb.AppendLine($"locomotion mask={mask} -> walkable layer {walkLayer} ({LayerMask.LayerToName(walkLayer)})");

        foreach (var r in scene.GetRootGameObjects()) if (r.name == "Overworld") Object.DestroyImmediate(r);
        var hub = GameObject.Find("Cave Map/Hub Room").transform;
        var oldRet = hub.Find("Overworld Return Portal"); if (oldRet != null) Object.DestroyImmediate(oldRet.gameObject);

        Materials();
        var root = new GameObject("Overworld").transform;

        var spawn = new GameObject("Overworld Plaza Spawn").transform; spawn.SetParent(root, false);
        spawn.position = C + Vector3.up * (TopY + 0.9f);

        BuildOcean(root, spawn);
        BuildPillar(root);
        BuildPlaza(root);
        BuildStairs(root);
        BuildVines(root);
        var portals = BuildSummitPortals(root, hub.Find("Hub Respawn Point"));
        BuildReturnPortal(hub, spawn, sb);
        BuildLighting(root);

        // player now starts on the summit plaza (facing THE MINES)
        var rig = player.transform.root;
        rig.position += spawn.position - player.transform.position;
        sb.AppendLine($"player spawn -> {player.transform.position}");

        sb.AppendLine("overworld objects: " + objects);
        sb.Append(CaveFixes());

        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }

    public static string Save()
    {
        var scene = EditorSceneManager.GetActiveScene();
        bool ok = EditorSceneManager.SaveScene(scene);
        return $"saved {scene.path}: {ok}";
    }

    // ------------------------------------------------------------------ ocean
    static void BuildOcean(Transform root, Transform spawn)
    {
        var ocean = Group("Ocean", root);
        var surf = Prim(PrimitiveType.Cube, "Water Surface", ocean, C + Vector3.up * (WaterY - 0.05f), Quaternion.identity, new Vector3(OceanSize, 0.1f, OceanSize), water, false);
        surf.layer = 4;
        surf.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var deep = Prim(PrimitiveType.Cube, "Ocean Depths", ocean, C + Vector3.up * (WaterY - 4.5f), Quaternion.identity, new Vector3(OceanSize, 0.1f, OceanSize), waterDeep, false);
        deep.layer = 4;

        // foam collar around the pillar base
        float rb = PR(WaterY) + 0.9f;
        for (int i = 0; i < 40; i++)
        {
            float phi = i * 9f + R(-3f, 3f);
            Prim(PrimitiveType.Cylinder, "Sea Foam", ocean, At(phi, rb + R(-0.4f, 1.4f), WaterY + 0.02f), Quaternion.Euler(0, phi + 90f, 0), new Vector3(R(3.5f, 5.5f), 0.01f, R(1.6f, 2.6f)), foam, false);
        }

        // rocky sea stacks poking out of the water
        var stacks = Group("Sea Stacks", ocean);
        for (int s = 0; s < 14; s++)
        {
            float phi = s * (360f / 14f) + R(-10f, 10f), rad = R(24f, 52f);
            var c = At(phi, rad, WaterY);
            int n = rng.Next(2, 5);
            for (int k = 0; k < n; k++)
            {
                var sz = new Vector3(R(1.6f, 3.6f), R(1.8f, 3.4f), R(1.6f, 3.4f));
                var p = c + new Vector3(R(-1.6f, 1.6f), R(-0.9f, 0.1f), R(-1.6f, 1.6f));
                var rot = Quaternion.Euler(R(-18f, 18f), R(0f, 360f), R(-18f, 18f));
                var g = Prim(PrimitiveType.Cube, "Sea Rock", stacks, p, rot, sz, k % 2 == 0 ? stone : stoneAlt, true);
                if (rng.NextDouble() < 0.6) Prim(PrimitiveType.Cube, "Rock Moss", stacks, g.transform.TransformPoint(0, 0.5f, 0) + g.transform.up * 0.04f, rot, new Vector3(sz.x * 0.8f, 0.12f, sz.z * 0.75f), moss, false);
            }
        }

        // water trigger + fallback rescue
        var trig = new GameObject("Ocean Water Trigger"); trig.transform.SetParent(ocean, false);
        trig.transform.position = C + Vector3.up * (WaterY - 7.7f);
        trig.layer = 2;
        var bc = trig.AddComponent<BoxCollider>(); bc.isTrigger = true; bc.size = new Vector3(OceanSize, 16f, OceanSize);
        var splash = MakePS("Splash", trig.transform, Vector3.zero, Quaternion.identity, partAlpha);
        {
            var main = splash.main; main.loop = false; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.3f); main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.38f); main.gravityModifier = 1.6f; main.maxParticles = 200;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, 0.95f), new Color(0.6f, 0.85f, 1f, 0.85f));
            var em = splash.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 80) });
            var sh = splash.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 24f; sh.radius = 0.6f; sh.rotation = new Vector3(-90f, 0f, 0f);
        }
        var ow = trig.AddComponent<OverworldWater>();
        var so = new SerializedObject(ow);
        so.FindProperty("respawnPoint").objectReferenceValue = spawn;
        so.FindProperty("surfaceY").floatValue = WaterY;
        so.FindProperty("regionBottomY").floatValue = 15f;
        so.FindProperty("regionRadius").floatValue = OceanSize * 0.52f;
        so.FindProperty("splash").objectReferenceValue = splash;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static ParticleSystem MakePS(string name, Transform parent, Vector3 lpos, Quaternion lrot, Material mat)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.localPosition = lpos; g.transform.localRotation = lrot;
        var ps = g.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        g.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
        var main = ps.main; main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        return ps;
    }

    // ------------------------------------------------------------------ pillar
    static void BuildPillar(Transform root)
    {
        var pillar = Group("Sky Pillar", root);
        var core = Group("Core", pillar);
        var rocks = Group("Rock Formations", pillar);
        var mossG = Group("Moss", pillar);
        var runes = Group("Ancient Runes", pillar);

        for (float y = 18f; y < TopY - 1.5f; y += 4f)
        {
            float r = PR(y + 2f) - 1.7f;
            Prim(PrimitiveType.Cylinder, "Pillar Core", core, C + Vector3.up * (y + 2f), Quaternion.Euler(0, R(0, 360), 0), new Vector3(r * 2f, 2.05f, r * 2f), stoneDark, true);
        }

        int chunks = 0;
        for (float y = 19f; y < 92.5f; y += 2.6f)
        {
            float r = PR(y);
            int n = Mathf.CeilToInt(2f * Mathf.PI * r / 3.3f);
            float phase = R(0f, 360f);
            for (int i = 0; i < n; i++)
            {
                float phi = phase + i * 360f / n + R(-3f, 3f);
                var size = new Vector3(R(3.2f, 4.6f), R(2.4f, 3.6f), R(3.0f, 4.5f));
                float cy = y + R(-0.5f, 0.5f);
                float rad = r - size.z * 0.5f + R(0.1f, 0.7f);
                if (InStairBand(phi, cy - size.y * 0.5f, cy + size.y * 0.5f)) rad -= 1.2f;
                var rot = Quaternion.LookRotation(Out(phi)) * Quaternion.Euler(R(-14f, 14f), R(-12f, 12f), R(-14f, 14f));
                var g = Prim(PrimitiveType.Cube, "Rock", rocks, C + Out(phi) * rad + Vector3.up * cy, rot, size, rng.NextDouble() < 0.68 ? stone : stoneAlt, true);
                chunks++;
                float mossChance = y > 45f ? 0.42f : 0.2f;
                if (rng.NextDouble() < mossChance)
                {
                    Prim(PrimitiveType.Cube, "Moss", mossG, g.transform.TransformPoint(0, 0.5f, 0.05f) + g.transform.up * 0.05f, rot, new Vector3(size.x * R(0.6f, 0.9f), 0.12f, size.z * R(0.5f, 0.8f)), rng.NextDouble() < 0.5 ? moss : mossLight, false);
                    if (rng.NextDouble() < 0.5) // moss creeping down the outer face
                        Prim(PrimitiveType.Cube, "Moss Drip", mossG, g.transform.TransformPoint(0, 0.25f, 0.5f) + g.transform.forward * 0.05f, rot, new Vector3(size.x * R(0.4f, 0.7f), size.y * R(0.3f, 0.5f), 0.1f), moss, false);
                }
            }
        }

        // strata: protruding flat shelves that read as layered rock (natural walkable ledges)
        foreach (var sy in new[] { 40f, 55f, 70f, 84f })
        {
            float r = PR(sy);
            int n = Mathf.CeilToInt(2f * Mathf.PI * r / 3.6f);
            for (int i = 0; i < n; i++)
            {
                float phi = i * 360f / n + R(-4f, 4f);
                if (InStairBand(phi, sy - 0.5f, sy + 0.5f) || rng.NextDouble() < 0.18) continue;
                var size = new Vector3(R(3.6f, 4.8f), R(0.6f, 0.95f), R(2.4f, 3.4f));
                var rot = Quaternion.LookRotation(Out(phi)) * Quaternion.Euler(R(-4f, 4f), R(-6f, 6f), R(-4f, 4f));
                var g = Prim(PrimitiveType.Cube, "Strata Shelf", rocks, C + Out(phi) * (r + 0.4f) + Vector3.up * sy, rot, size, stoneAlt, true);
                if (rng.NextDouble() < 0.6) Prim(PrimitiveType.Cube, "Moss", mossG, g.transform.TransformPoint(0, 0.5f, 0) + g.transform.up * 0.05f, rot, new Vector3(size.x * 0.85f, 0.1f, size.z * 0.8f), mossLight, false);
                chunks++;
            }
        }

        // massive leaning buttresses at the waterline
        for (int i = 0; i < 9; i++)
        {
            float phi = i * 40f + R(-8f, 8f);
            var size = new Vector3(R(4.5f, 7f), R(10f, 16f), R(3.5f, 5f));
            var rot = Quaternion.LookRotation(Out(phi)) * Quaternion.Euler(R(-22f, -12f), R(-10f, 10f), R(-8f, 8f));
            var g = Prim(PrimitiveType.Cube, "Buttress", rocks, At(phi, PR(WaterY) + 0.8f, WaterY + size.y * 0.25f), rot, size, stoneAlt, true);
            Prim(PrimitiveType.Cube, "Moss", mossG, g.transform.TransformPoint(0, 0.5f, 0) + g.transform.up * 0.05f, rot, new Vector3(size.x * 0.8f, 0.14f, size.z * 0.7f), moss, false);
            chunks++;
        }

        // big outcrops jutting from the mid-section
        for (int i = 0; i < 12; i++)
        {
            float phi = R(0f, 360f), y = R(36f, 82f);
            var size = new Vector3(R(3.5f, 5.5f), R(2.5f, 4f), R(4f, 6f));
            if (InStairBand(phi, y - size.y, y + size.y)) continue;
            var rot = Quaternion.LookRotation(Out(phi)) * Quaternion.Euler(R(-25f, 10f), R(-20f, 20f), R(-15f, 15f));
            var g = Prim(PrimitiveType.Cube, "Outcrop", rocks, At(phi, PR(y) + 0.6f, y), rot, size, stone, true);
            Prim(PrimitiveType.Cube, "Moss", mossG, g.transform.TransformPoint(0, 0.5f, 0) + g.transform.up * 0.05f, rot, new Vector3(size.x * 0.85f, 0.14f, size.z * 0.8f), mossLight, false);
            chunks++;
        }

        // rune steles: dark tablets set into the rock with glowing glyphs
        int glyphs = 0;
        float[] bands = { 36f, 48f, 60f, 74f };
        for (int b = 0; b < bands.Length; b++)
        {
            float y = bands[b];
            for (int i = 0; i < 8; i++)
            {
                float phi = i * 45f + b * 22.5f;
                if (InStairBand(phi, y - 1.2f, y + 1.2f)) continue;
                var rot = Quaternion.LookRotation(Out(phi));
                var tab = Prim(PrimitiveType.Cube, "Rune Stele", runes, At(phi, PR(y) + 0.85f, y), rot * Quaternion.Euler(R(-3, 3), 0, R(-3, 3)), new Vector3(1.4f, 2.3f, 0.4f), sealedMat, true);
                glyphs += Glyph(runes, tab.transform, 0.21f, 0.9f, runeGlow);
            }
        }
        // glowing rune band around the summit capital
        float rc = PR(91.5f) + 0.78f;
        for (int i = 0; i < 40; i++)
        {
            float phi = i * 9f;
            if (InStairBand(phi, 91f, 92f)) continue;
            var rot = Quaternion.LookRotation(Out(phi));
            Prim(PrimitiveType.Cube, "Rune Band", runes, At(phi, rc, 91.5f), rot, new Vector3(1.1f, 0.12f, 0.06f), runeGlow, false);
            Prim(PrimitiveType.Cube, "Rune Mark", runes, At(phi + 4.5f, rc, 91.5f + (i % 2 == 0 ? 0.32f : -0.32f)), rot * Quaternion.Euler(0, 0, i % 3 == 0 ? 45f : 0f), new Vector3(0.1f, 0.42f, 0.06f), runeGlow, false);
        }
        Debug.Log($"[BuildOverworld] pillar: {chunks} rock formations, {glyphs} rune strokes");
    }

    /// Glowing glyph of 3-5 strokes on the +z face of a tablet (local space). Returns stroke count.
    static int Glyph(Transform parent, Transform tablet, float faceZ, float span, Material m)
    {
        int n = rng.Next(3, 6);
        // strokes are siblings placed in world space so the tablet's scale doesn't distort them
        var face = tablet.TransformPoint(0, 0, 0.5f) + tablet.forward * 0.02f;
        var rot = tablet.rotation;
        Prim(PrimitiveType.Cube, "Glyph Stroke", parent, face, rot, new Vector3(0.09f, span * 1.3f, 0.04f), m, false);
        for (int i = 1; i < n; i++)
        {
            float a = new[] { 0f, 45f, -45f, 90f, 30f, -30f }[rng.Next(6)];
            var off = tablet.right * R(-0.35f, 0.35f) + tablet.up * R(-span * 0.55f, span * 0.55f);
            Prim(PrimitiveType.Cube, "Glyph Stroke", parent, face + off, rot * Quaternion.Euler(0, 0, a), new Vector3(0.08f, R(0.3f, 0.6f), 0.04f), m, false);
        }
        return n;
    }

    // ------------------------------------------------------------------ plaza
    static void BuildPlaza(Transform root)
    {
        var plaza = Group("Summit Plaza", root);
        Prim(PrimitiveType.Cylinder, "Plaza Floor", plaza, C + Vector3.up * (TopY - 0.6f), Quaternion.identity, new Vector3(PlazaR * 2f, 0.6f, PlazaR * 2f), carved, true);
        Prim(PrimitiveType.Cylinder, "Plaza Rim Band", plaza, C + Vector3.up * (TopY - 1.0f), Quaternion.identity, new Vector3(PlazaR * 2f + 0.5f, 0.25f, PlazaR * 2f + 0.5f), gold, false);

        // flagstone rings (inlaid, flush)
        var flags = Group("Flagstones", plaza);
        foreach (var rr in new[] { 3.2f, 5.0f, 6.9f, 8.8f, 10.6f, 12.2f })
        {
            int n = Mathf.CeilToInt(2f * Mathf.PI * rr / 1.9f);
            for (int i = 0; i < n; i++)
            {
                float phi = i * 360f / n;
                float arc = 2f * Mathf.PI * rr / n;
                Prim(PrimitiveType.Cube, "Flagstone", flags, At(phi, rr, TopY + 0.015f), Quaternion.LookRotation(Out(phi)) * Quaternion.Euler(0, R(-2f, 2f), 0), new Vector3(arc * 0.93f, 0.05f, 1.65f), rng.NextDouble() < 0.5 ? carvedAlt : carved, false);
            }
        }

        // central spawn sigil + rune circle
        var sig = Group("Spawn Sigil", plaza);
        for (int i = 0; i < 28; i++)
        {
            float phi = i * 360f / 28f;
            Prim(PrimitiveType.Cube, "Sigil Ring", sig, At(phi, 2.1f, TopY + 0.05f), Quaternion.LookRotation(Out(phi)), new Vector3(0.44f, 0.03f, 0.09f), runeGlow, false);
        }
        for (int i = 0; i < 6; i++)
            Prim(PrimitiveType.Cube, "Sigil Star", sig, C + Vector3.up * (TopY + 0.05f), Quaternion.Euler(0, i * 30f, 0), new Vector3(0.07f, 0.03f, 3.2f), runeGlow, false);
        for (int i = 0; i < 36; i++)
        {
            float phi = i * 10f;
            var rot = Quaternion.LookRotation(Out(phi)) * Quaternion.Euler(0, (i % 3) * 35f - 35f, 0);
            Prim(PrimitiveType.Cube, "Floor Rune", sig, At(phi, 5.95f, TopY + 0.05f), rot, new Vector3(0.07f, 0.03f, 0.55f), runeGlow, false);
            if (i % 2 == 0) Prim(PrimitiveType.Cube, "Floor Rune", sig, At(phi + 3f, 5.95f, TopY + 0.05f), Quaternion.LookRotation(Out(phi)) * Quaternion.Euler(0, 90f, 0), new Vector3(0.07f, 0.03f, 0.35f), runeGlow, false);
        }

        // low parapet with gaps for the stairs
        var par = Group("Parapet", plaza);
        for (float phi = 0f; phi < 360f; phi += 7.5f)
        {
            float d = Mathf.Abs(Mathf.DeltaAngle(phi, StairStartPhi));
            if (d < 11f) continue;
            bool portalBack = Mathf.Abs(Mathf.DeltaAngle(phi, Mathf.Round(phi / 90f) * 90f)) < 12f;
            float h = portalBack ? 0.9f : R(0.45f, 0.6f);
            var g = Prim(PrimitiveType.Cube, "Parapet Stone", par, At(phi, PlazaR - 0.45f, TopY + h * 0.5f), Quaternion.LookRotation(Out(phi)) * Quaternion.Euler(R(-2, 2), R(-3, 3), R(-2, 2)), new Vector3(1.62f, h, 0.75f), rng.NextDouble() < 0.6 ? carved : stoneAlt, true);
            if (rng.NextDouble() < 0.35) Prim(PrimitiveType.Cube, "Moss", par, g.transform.TransformPoint(0, 0.5f, 0) + Vector3.up * 0.05f, g.transform.rotation, new Vector3(R(0.8f, 1.4f), 0.1f, 0.6f), moss, false);
        }

        // moss patches creeping in from the rim
        for (int i = 0; i < 22; i++)
        {
            float phi = R(0f, 360f), rr = R(9.6f, 12.1f);
            Prim(PrimitiveType.Cube, "Plaza Moss", plaza, At(phi, rr, TopY + 0.045f), Quaternion.Euler(0, R(0, 360), 0), new Vector3(R(0.6f, 1.8f), 0.04f, R(0.5f, 1.3f)), rng.NextDouble() < 0.5 ? moss : mossLight, false);
        }

        // capital: heavy corbels under the plaza lip
        for (int i = 0; i < 30; i++)
        {
            float phi = i * 12f + R(-3f, 3f);
            var size = new Vector3(R(2.6f, 3.4f), R(1.6f, 2.2f), R(2.2f, 3f));
            if (InStairBand(phi, TopY - 1.2f - size.y, TopY - 1.2f)) continue;
            var rot = Quaternion.LookRotation(Out(phi)) * Quaternion.Euler(R(-12f, -4f), R(-6, 6), R(-6, 6));
            Prim(PrimitiveType.Cube, "Capital Corbel", plaza, At(phi, PlazaR - size.z * 0.5f + 0.15f, TopY - 1.2f - size.y * 0.5f), rot, size, stoneAlt, true);
        }

        // crystal lamp posts between portals
        var lamps = Group("Crystal Lamps", plaza);
        foreach (var phi in new[] { 45f, 225f, 315f })
        {
            var p = At(phi, 11.0f, TopY);
            Prim(PrimitiveType.Cube, "Lamp Base", lamps, p + Vector3.up * 0.2f, Quaternion.Euler(0, phi, 0), new Vector3(0.9f, 0.4f, 0.9f), carved, true);
            Prim(PrimitiveType.Cube, "Lamp Post", lamps, p + Vector3.up * 1.2f, Quaternion.Euler(0, phi + 45f, 0), new Vector3(0.42f, 1.7f, 0.42f), stoneAlt, true);
            Prim(PrimitiveType.Cube, "Lamp Gold Band", lamps, p + Vector3.up * 2.0f, Quaternion.Euler(0, phi + 45f, 0), new Vector3(0.52f, 0.1f, 0.52f), gold, false);
            Prim(PrimitiveType.Cube, "Lamp Crystal", lamps, p + Vector3.up * 2.65f, Quaternion.Euler(45f, phi, 45f), new Vector3(0.42f, 0.42f, 0.42f), crystalCyan, false);
            var lg = new GameObject("Lamp Light"); lg.transform.SetParent(lamps, false); lg.transform.position = p + Vector3.up * 2.7f;
            var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = new Color(0.5f, 0.95f, 1f); l.range = 9f; l.intensity = 1.6f; l.shadows = LightShadows.None;
        }
        // rune obelisks flanking the stair head
        foreach (var off in new[] { -13f, 13f })
            Obelisk(plaza, At(StairStartPhi + off, PlazaR - 0.6f, TopY), StairStartPhi, 2.4f, false);
    }

    static void Obelisk(Transform parent, Vector3 basePos, float facePhi, float h, bool light)
    {
        var rot = Quaternion.LookRotation(Out(facePhi));
        Prim(PrimitiveType.Cube, "Obelisk Base", parent, basePos + Vector3.up * 0.2f, rot, new Vector3(0.9f, 0.4f, 0.9f), carved, true);
        var shaft = Prim(PrimitiveType.Cube, "Obelisk", parent, basePos + Vector3.up * (0.4f + h * 0.5f), rot, new Vector3(0.6f, h, 0.6f), sealedMat, true);
        Glyph(parent, shaft.transform, 0.31f, h * 0.45f, runeGlow);
        Prim(PrimitiveType.Cube, "Obelisk Crystal", parent, basePos + Vector3.up * (0.4f + h + 0.35f), Quaternion.Euler(45f, facePhi, 45f), Vector3.one * 0.36f, crystalCyan, false);
        if (light)
        {
            var lg = new GameObject("Obelisk Light"); lg.transform.SetParent(parent, false); lg.transform.position = basePos + Vector3.up * (h + 0.8f);
            var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = new Color(0.45f, 0.9f, 1f); l.range = 8f; l.intensity = 1.5f; l.shadows = LightShadows.None;
        }
    }

    // ------------------------------------------------------------------ carved steps & ledges
    static void BuildStairs(Transform root)
    {
        var st = Group("Carved Steps & Ledges", root);
        float lastPhi = 0f, lastY = 0f;
        for (int i = 0; i < StairSteps; i++)
        {
            float phi = StairStartPhi + i * StairDPhi;
            float top = TopY - StairRise * (i + 1);
            float y = top - 0.2f;
            float inner = Mathf.Max(PR(y) - 0.3f, y > 88f ? 12.7f : 0f);
            float depth = 2.8f;
            var rot = Quaternion.LookRotation(Out(phi)) * Quaternion.Euler(R(-1.5f, 1.5f), R(-3f, 3f), R(-1.5f, 1.5f));
            float arc = 2f * Mathf.PI * (inner + depth * 0.5f) * StairDPhi / 360f;
            var g = Prim(PrimitiveType.Cube, "Carved Step", st, At(phi, inner + depth * 0.5f, y), rot, new Vector3(arc + 0.35f, 0.4f, depth), i % 2 == 0 ? carved : carvedAlt, true);
            if (i % 4 == 0) Prim(PrimitiveType.Cube, "Step Rune", st, g.transform.TransformPoint(0, 0, 0.5f) + g.transform.forward * 0.02f, rot, new Vector3(0.5f, 0.08f, 0.03f), runeGlow, false);
            if (i % 6 == 3) // corbel under the step
                Prim(PrimitiveType.Cube, "Step Corbel", st, g.transform.position + Vector3.down * 0.7f - Out(phi) * 0.5f, rot * Quaternion.Euler(-25f, 0, 0), new Vector3(arc * 0.7f, 1.0f, 1.6f), stoneAlt, true);
            if (rng.NextDouble() < 0.25) Prim(PrimitiveType.Cube, "Step Moss", st, g.transform.TransformPoint(R(-0.3f, 0.3f), 0.5f, R(-0.3f, 0.3f)) + Vector3.up * 0.03f, rot, new Vector3(arc * 0.5f, 0.05f, R(0.6f, 1.2f)), moss, false);
            lastPhi = phi; lastY = top;
        }

        // lookout ledge at the foot of the stairs
        float lp = lastPhi + StairDPhi * 1.5f;
        float lr = PR(lastY);
        for (int k = -2; k <= 2; k++)
        {
            float phi = lp + k * 8f;
            Prim(PrimitiveType.Cube, "Lookout Slab", st, At(phi, lr + 2.0f, lastY - 0.25f), Quaternion.LookRotation(Out(phi)) * Quaternion.Euler(R(-1, 1), R(-2, 2), R(-1, 1)), new Vector3(2.4f, 0.5f, 4.6f), k % 2 == 0 ? carved : carvedAlt, true);
            Prim(PrimitiveType.Cube, "Lookout Lip", st, At(phi, lr + 4.1f, lastY + 0.2f), Quaternion.LookRotation(Out(phi)), new Vector3(2.2f, 0.45f, 0.5f), stoneAlt, true);
        }
        Obelisk(st, At(lp, lr + 1.2f, lastY), lp, 3.0f, true);

        // two more natural rune ledges elsewhere on the pillar
        foreach (var (phi, y) in new[] { (StairStartPhi + 180f, 50f), (StairStartPhi + 60f, 42f) })
        {
            if (InStairBand(phi, y - 1f, y + 3f)) continue;
            float r = PR(y);
            for (int k = -1; k <= 1; k++)
                Prim(PrimitiveType.Cube, "Rune Ledge", st, At(phi + k * 9f, r + 1.4f, y - 0.25f), Quaternion.LookRotation(Out(phi + k * 9f)), new Vector3(2.4f, 0.5f, 3.4f), carvedAlt, true);
            Obelisk(st, At(phi, r + 1.0f, y), phi, 2.2f, false);
        }
    }

    // ------------------------------------------------------------------ hanging vines
    static void BuildVines(Transform root)
    {
        var vines = Group("Hanging Vines", root);
        var anchors = new List<(Vector3 p, Vector3 outward, int segs)>();
        for (int i = 0; i < 26; i++)
        {
            float phi = i * (360f / 26f) + R(-5f, 5f);
            float dStair = Mathf.DeltaAngle(StairStartPhi, phi);
            if (dStair > -16f && dStair < 140f) continue; // the first stair turn runs under this part of the rim
            anchors.Add((At(phi, PlazaR + 0.3f, TopY - 1.15f), Out(phi), rng.Next(6, 13)));
        }
        foreach (var sy in new[] { 40f, 55f, 70f, 84f })
            for (int i = 0; i < 6; i++)
            {
                float phi = R(0f, 360f);
                if (InStairBand(phi, sy - 6f, sy + 1f)) continue;
                anchors.Add((At(phi, PR(sy) + 2.0f, sy - 0.4f), Out(phi), rng.Next(4, 8)));
            }

        foreach (var a in anchors)
        {
            var p = a.p;
            var drift = a.outward * 0.04f;
            for (int s = 0; s < a.segs; s++)
            {
                const float len = 0.55f;
                var dir = (Vector3.down + drift * (s + 1) + new Vector3(R(-0.12f, 0.12f), 0, R(-0.12f, 0.12f))).normalized;
                var mid = p + dir * len * 0.5f;
                Prim(PrimitiveType.Cube, "Vine", vines, mid, Quaternion.FromToRotation(Vector3.up, dir), new Vector3(0.07f, len, 0.07f), vine, false);
                if (s % 2 == 1)
                    Prim(PrimitiveType.Cube, "Leaf", vines, mid + new Vector3(R(-0.08f, 0.08f), 0, R(-0.08f, 0.08f)), Quaternion.Euler(R(-40, 40), R(0, 360), R(-40, 40)), new Vector3(0.24f, 0.03f, 0.14f), leaf, false);
                p += dir * len;
            }
        }
    }

    // ------------------------------------------------------------------ portals
    enum Kind { Active, Locked }

    static List<OverworldPortal> BuildSummitPortals(Transform root, Transform hubRespawn)
    {
        var g = Group("Portals", root);
        var list = new List<OverworldPortal>();
        var cyan = new Color(0.35f, 0.95f, 1f);
        float[] phis = { 0f, 90f, 180f, 270f };
        for (int i = 0; i < 4; i++)
        {
            var pos = At(phis[i], 9.6f, TopY);
            var rot = Quaternion.LookRotation(-Out(phis[i]));
            if (i == 0) list.Add(BuildPortal(g, "Portal - THE MINES", pos, rot, 1f, Kind.Active, "THE MINES", hubRespawn, cyan, 6.9f, 0.08f));
            else list.Add(BuildPortal(g, "Portal - ??? (Sealed " + i + ")", pos, rot, 1f, Kind.Locked, "???", null, new Color(0.75f, 0.45f, 1f), 6.9f, 0.08f));
        }
        return list;
    }

    static void BuildReturnPortal(Transform hub, Transform spawn, StringBuilder sb)
    {
        // against the Hub's south wall, between the ceiling beams; faces into the room (+z)
        const float s = 0.52f;
        var pos = new Vector3(2.6f, -0.88f, -1.85f);
        var p = BuildPortal(hub, "Overworld Return Portal", pos, Quaternion.identity, s, Kind.Active, "OVERWORLD PILLAR", spawn, new Color(0.45f, 1f, 0.75f), 6.4f, 0.03f, 0.62f);
        sb.AppendLine("return portal at " + p.transform.position);
    }

    static OverworldPortal BuildPortal(Transform parent, string name, Vector3 pos, Quaternion rot, float scale, Kind kind, string label, Transform dest, Color tint, float signY, float bob, float signScale = 1f)
    {
        var root = new GameObject(name).transform; root.SetParent(parent, true);
        root.SetPositionAndRotation(pos, rot); root.localScale = Vector3.one * scale;
        bool active = kind == Kind.Active;
        var crystal = active ? (label == "THE MINES" ? crystalCyan : crystalCyan) : crystalPurple;
        var arch = Group("Archway", root);

        // dais
        Prim(PrimitiveType.Cube, "Dais", arch, new Vector3(0, 0.1f, 0), Quaternion.identity, new Vector3(4.4f, 0.2f, 2.2f), carvedAlt, true);
        Prim(PrimitiveType.Cube, "Dais Step", arch, new Vector3(0, 0.3f, 0), Quaternion.identity, new Vector3(3.8f, 0.2f, 1.8f), carved, true);
        Prim(PrimitiveType.Cube, "Dais Gold Inlay", arch, new Vector3(0, 0.405f, 0.6f), Quaternion.identity, new Vector3(3.0f, 0.02f, 0.08f), gold, false);
        for (int k = -1; k <= 1; k++)
            Prim(PrimitiveType.Cube, "Dais Rune", arch, new Vector3(k * 0.9f, 0.2f, 1.105f), Quaternion.Euler(0, 0, k * 35f), new Vector3(0.05f, 0.24f, 0.02f), active ? runeGlow : darkEnergy, false);

        // columns
        foreach (var sx in new[] { -1f, 1f })
        {
            float x = 1.55f * sx;
            Prim(PrimitiveType.Cube, "Column Base", arch, new Vector3(x, 0.6f, 0), Quaternion.identity, new Vector3(0.85f, 0.4f, 0.85f), carved, true);
            Prim(PrimitiveType.Cube, "Column Shaft", arch, new Vector3(x, 2.1f, 0), Quaternion.Euler(0, 45f * 0f, 0), new Vector3(0.56f, 2.6f, 0.56f), stoneAlt, true);
            Prim(PrimitiveType.Cube, "Column Capital", arch, new Vector3(x, 3.55f, 0), Quaternion.identity, new Vector3(0.85f, 0.3f, 0.85f), carved, true);
            foreach (var by in new[] { 1.1f, 3.05f })
                Prim(PrimitiveType.Cube, "Column Gold Band", arch, new Vector3(x, by, 0), Quaternion.identity, new Vector3(0.62f, 0.07f, 0.62f), gold, false);
            Prim(PrimitiveType.Cube, "Column Crystal Inlay", arch, new Vector3(x - sx * 0.285f, 2.1f, 0), Quaternion.identity, new Vector3(0.03f, 1.6f, 0.16f), crystal, false);
            for (int c = 0; c < 3; c++) // crystal cluster at the foot
                Prim(PrimitiveType.Cube, "Base Crystal", arch, new Vector3(x + sx * (0.65f + c * 0.12f), 0.4f + 0.3f, 0.35f - c * 0.25f), Quaternion.Euler(R(-20, 20), R(0, 90), sx * R(10, 30)), new Vector3(0.17f, R(0.55f, 1.05f), 0.17f), crystal, false);
            // vines on the columns
            for (int v = 0; v < 4; v++)
                Prim(PrimitiveType.Cube, "Column Vine", arch, new Vector3(x + sx * 0.3f, 3.3f - v * 0.45f, 0.29f), Quaternion.Euler(0, 0, R(-20, 20)), new Vector3(0.05f, 0.48f, 0.05f), vine, false);
        }

        // arch voussoirs + keystone + gold trim
        const float cy = 3.75f, rc = 1.55f;
        for (int k = 0; k <= 8; k++)
        {
            if (k == 4) continue;
            float a = k * 180f / 8f;
            var p = new Vector3(rc * Mathf.Cos(a * Mathf.Deg2Rad), cy + rc * Mathf.Sin(a * Mathf.Deg2Rad), 0);
            Prim(PrimitiveType.Cube, "Voussoir", arch, p, Quaternion.Euler(0, 0, a), new Vector3(0.55f, 0.62f, 0.66f), k % 2 == 0 ? carved : carvedAlt, true);
        }
        Prim(PrimitiveType.Cube, "Keystone", arch, new Vector3(0, cy + rc + 0.05f, 0), Quaternion.identity, new Vector3(0.7f, 0.78f, 0.72f), carved, true);
        foreach (var z in new[] { 0.4f, -0.4f })
            Prim(PrimitiveType.Cube, "Keystone Crystal", arch, new Vector3(0, cy + rc + 0.08f, z), Quaternion.Euler(0, 0, 45f), new Vector3(0.36f, 0.36f, 0.14f), crystal, false);
        for (int k = 0; k < 12; k++)
        {
            float a = (k + 0.5f) * 180f / 12f;
            var p = new Vector3(1.9f * Mathf.Cos(a * Mathf.Deg2Rad), cy + 1.9f * Mathf.Sin(a * Mathf.Deg2Rad), 0);
            Prim(PrimitiveType.Cube, "Arch Gold Trim", arch, p, Quaternion.Euler(0, 0, a), new Vector3(0.1f, 0.52f, 0.72f), gold, false);
        }

        // floating sign
        var sign = new GameObject("Floating Sign").transform; sign.SetParent(root, false); sign.localPosition = new Vector3(0, signY, 0); sign.localScale = Vector3.one * signScale;
        Prim(PrimitiveType.Cube, "Sign Plaque", sign, Vector3.zero, Quaternion.identity, new Vector3(2.9f, 0.75f, 0.14f), sealedMat, false, false);
        foreach (var yy in new[] { 0.4f, -0.4f }) Prim(PrimitiveType.Cube, "Sign Gold Bar", sign, new Vector3(0, yy, 0), Quaternion.identity, new Vector3(3.0f, 0.07f, 0.17f), gold, false, false);
        foreach (var xx in new[] { 1.5f, -1.5f })
        {
            Prim(PrimitiveType.Cube, "Sign Gold Bar", sign, new Vector3(xx, 0, 0), Quaternion.identity, new Vector3(0.07f, 0.87f, 0.17f), gold, false, false);
            Prim(PrimitiveType.Cube, "Sign Crystal", sign, new Vector3(xx * 1.12f, 0, 0), Quaternion.Euler(0, 0, 45f), Vector3.one * 0.22f, crystal, false, false);
        }
        foreach (var (z, yaw) in new[] { (0.08f, 180f), (-0.08f, 0f) })
        {
            var tg = new GameObject("Sign Text"); tg.transform.SetParent(sign, false); tg.transform.localPosition = new Vector3(0, 0, z); tg.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var t = tg.AddComponent<TextMeshPro>(); t.text = label; t.alignment = TextAlignmentOptions.Center; t.fontStyle = FontStyles.Bold;
            t.color = active ? (label == "THE MINES" ? new Color(1f, 0.85f, 0.4f) : tint) : tint;
            t.enableAutoSizing = true; t.fontSizeMin = 0.5f; t.fontSizeMax = 5f; t.rectTransform.sizeDelta = new Vector2(2.7f, 0.62f);
            objects++;
        }

        // trigger (Ignore Raycast so it is never a locomotion surface)
        var trig = new GameObject("Portal Trigger"); trig.transform.SetParent(root, false); trig.layer = 2;
        var bc = trig.AddComponent<BoxCollider>(); bc.isTrigger = true;
        var portal = trig.AddComponent<OverworldPortal>();
        var so = new SerializedObject(portal);
        so.FindProperty("locked").boolValue = !active;
        so.FindProperty("destination").objectReferenceValue = dest;
        so.FindProperty("destinationName").stringValue = label;
        so.FindProperty("flashColor").colorValue = tint;
        so.FindProperty("floatingSign").objectReferenceValue = sign;
        so.FindProperty("signBobHeight").floatValue = bob;

        if (active)
        {
            trig.transform.localPosition = new Vector3(0, 2.6f, 0); bc.size = new Vector3(2.5f, 4.2f, 0.8f);
            var fx = Group("Portal Swirl", root);
            Prim(PrimitiveType.Cylinder, "Portal Veil", fx, new Vector3(0, 2.7f, 0), Quaternion.Euler(90, 0, 0), new Vector3(2.5f, 0.01f, 4.4f), veilCyan, false, false);
            Prim(PrimitiveType.Cylinder, "Portal Core Glow", fx, new Vector3(0, 2.75f, 0.03f), Quaternion.Euler(90, 0, 0), new Vector3(1.5f, 0.01f, 1.5f), veilGold, false, false);
            var swirls = new List<Transform>();
            for (int layer = 0; layer < 2; layer++)
            {
                var pivot = new GameObject("Swirl " + (layer == 0 ? "A" : "B")).transform; pivot.SetParent(fx, false);
                pivot.localPosition = new Vector3(0, 2.75f, 0.06f + layer * 0.03f); pivot.localRotation = Quaternion.Euler(90, 0, 0);
                for (int arm = 0; arm < 4; arm++)
                    for (int k = 0; k < 7; k++)
                    {
                        float rho = 0.18f + k * 0.16f, psi = arm * 90f + k * 24f + layer * 45f;
                        var lp = new Vector3(rho * Mathf.Cos(psi * Mathf.Deg2Rad), 0, rho * Mathf.Sin(psi * Mathf.Deg2Rad));
                        Prim(PrimitiveType.Cube, "Swirl Arm", pivot, lp, Quaternion.Euler(0, -(psi + 90f), 0), new Vector3(0.22f + k * 0.03f, 0.012f, 0.05f), layer == 0 ? crystalCyan : crystalGold, false, false);
                    }
                swirls.Add(pivot);
            }
            var ps = MakePS("Portal Particles", fx, new Vector3(0, 2.75f, 0.1f), Quaternion.identity, partAdd);
            {
                var main = ps.main; main.loop = true; main.playOnAwake = true; main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.0f); main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.11f); main.maxParticles = 150;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.35f, 0.95f, 1f), new Color(1f, 0.8f, 0.3f));
                var em = ps.emission; em.rateOverTime = 45f;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 1.15f; sh.radiusThickness = 0.6f;
                var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
                vel.x = new ParticleSystem.MinMaxCurve(0f); vel.y = new ParticleSystem.MinMaxCurve(0f); vel.z = new ParticleSystem.MinMaxCurve(0f);
                vel.orbitalZ = new ParticleSystem.MinMaxCurve(1.6f); vel.radial = new ParticleSystem.MinMaxCurve(-0.35f);
                var col = ps.colorOverLifetime; col.enabled = true;
                var grad = new Gradient(); grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
                col.color = grad;
            }
            var lg = new GameObject("Portal Light"); lg.transform.SetParent(fx, false); lg.transform.localPosition = new Vector3(0, 2.7f, 1.0f);
            var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = tint; l.range = 8f * scale; l.intensity = 2.2f; l.shadows = LightShadows.None;
            var hg = new GameObject("Portal Hum"); hg.transform.SetParent(fx, false); hg.transform.localPosition = new Vector3(0, 2.7f, 0);
            var au = hg.AddComponent<AudioSource>(); au.playOnAwake = false; au.loop = true; au.spatialBlend = 1f; au.volume = 0.35f;
            au.rolloffMode = AudioRolloffMode.Linear; au.minDistance = 1.5f; au.maxDistance = 14f;
            var sw = so.FindProperty("swirlLayers"); sw.arraySize = swirls.Count; for (int i = 0; i < swirls.Count; i++) sw.GetArrayElementAtIndex(i).objectReferenceValue = swirls[i];
            so.FindProperty("humSource").objectReferenceValue = au;
        }
        else
        {
            trig.transform.localPosition = new Vector3(0, 2.6f, 0); bc.size = new Vector3(2.6f, 4.4f, 1.0f);
            var bar = Group("Sealed Barrier", root);
            Prim(PrimitiveType.Cube, "Sealed Slab", bar, new Vector3(0, 2.075f, 0), Quaternion.identity, new Vector3(2.56f, 3.35f, 0.3f), sealedMat, false);
            Prim(PrimitiveType.Cylinder, "Sealed Crown", bar, new Vector3(0, 3.75f, 0), Quaternion.Euler(90, 0, 0), new Vector3(2.56f, 0.15f, 2.56f), sealedMat, false);
            var wall = new GameObject("Barrier Collider"); wall.transform.SetParent(bar, false); wall.layer = walkLayer;
            wall.transform.localPosition = new Vector3(0, 2.7f, 0); wall.AddComponent<BoxCollider>().size = new Vector3(2.5f, 4.6f, 0.3f);
            Prim(PrimitiveType.Cylinder, "Dark Energy Veil", bar, new Vector3(0, 2.7f, 0.2f), Quaternion.Euler(90, 0, 0), new Vector3(2.3f, 0.01f, 4.0f), veilPurple, false, false);
            // dark-energy veins on both faces
            foreach (var z in new[] { 0.165f, -0.165f })
            {
                var pt = new Vector2(0, 2.6f);
                for (int k = 0; k < 12; k++)
                {
                    if (k % 4 == 0) pt = new Vector2(0, 2.6f);
                    float ang = R(0f, 360f), len = R(0.3f, 0.65f);
                    var d = new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad));
                    var end = pt + d * len;
                    end.x = Mathf.Clamp(end.x, -1.1f, 1.1f); end.y = Mathf.Clamp(end.y, 0.6f, 4.6f);
                    var mid = (pt + end) * 0.5f; float l2 = (end - pt).magnitude;
                    Prim(PrimitiveType.Cube, "Energy Vein", bar, new Vector3(mid.x, mid.y, z), Quaternion.Euler(0, 0, Mathf.Atan2(end.y - pt.y, end.x - pt.x) * Mathf.Rad2Deg), new Vector3(l2, 0.04f, 0.02f), darkEnergy, false);
                    pt = end;
                }
                for (int k = 0; k < 14; k++)
                {
                    float a = k * 360f / 14f;
                    Prim(PrimitiveType.Cube, "Seal Ring", bar, new Vector3(0.55f * Mathf.Cos(a * Mathf.Deg2Rad), 2.6f + 0.55f * Mathf.Sin(a * Mathf.Deg2Rad), z), Quaternion.Euler(0, 0, a + 90f), new Vector3(0.24f, 0.05f, 0.02f), darkEnergy, false);
                }
                Prim(PrimitiveType.Cube, "Seal Eye", bar, new Vector3(0, 2.6f, z), Quaternion.Euler(0, 0, 45f), new Vector3(0.22f, 0.22f, 0.025f), crystalPurple, false);
            }
            // crossed chains
            foreach (var sgn in new[] { -1f, 1f })
            {
                var a0 = new Vector3(-1.15f * sgn, 0.8f, 0.24f); var a1 = new Vector3(1.15f * sgn, 4.3f, 0.24f);
                int links = 17;
                for (int k = 0; k <= links; k++)
                {
                    var p = Vector3.Lerp(a0, a1, k / (float)links);
                    float ang = Mathf.Atan2(a1.y - a0.y, a1.x - a0.x) * Mathf.Rad2Deg;
                    Prim(PrimitiveType.Cube, "Chain Link", bar, p, Quaternion.Euler(0, 0, ang) * Quaternion.Euler(k % 2 == 0 ? 0f : 90f, 0, 0), new Vector3(0.2f, 0.07f, 0.03f), iron, false);
                }
            }
            var sparks = MakePS("Locked Sparks", bar, new Vector3(0, 2.6f, 0.3f), Quaternion.identity, partAdd);
            {
                var main = sparks.main; main.loop = false; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.7f); main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f); main.gravityModifier = 0.6f; main.maxParticles = 120;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.8f, 0.4f, 1f), Color.white);
                var em = sparks.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 45) });
                var sh = sparks.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.15f;
            }
            var crackle = MakePS("Dark Energy Crackle", bar, new Vector3(0, 2.6f, 0.2f), Quaternion.identity, partAdd);
            {
                var main = crackle.main; main.loop = true; main.playOnAwake = true; main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.45f); main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 1f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f); main.maxParticles = 40;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.7f, 0.3f, 1f), new Color(0.4f, 0.1f, 0.8f));
                var em = crackle.emission; em.rateOverTime = 7f;
                var sh = crackle.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(2.2f, 3.4f, 0.05f);
            }
            var lg = new GameObject("Sealed Glow"); lg.transform.SetParent(bar, false); lg.transform.localPosition = new Vector3(0, 2.6f, 0.9f);
            var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = new Color(0.6f, 0.25f, 1f); l.range = 5f * scale; l.intensity = 0.9f; l.shadows = LightShadows.None;
            so.FindProperty("lockedSparks").objectReferenceValue = sparks;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        return portal;
    }

    // ------------------------------------------------------------------ sun + atmosphere switcher
    static void BuildLighting(Transform root)
    {
        var lg = new GameObject("Overworld Sun"); lg.transform.SetParent(root, false); lg.transform.rotation = Quaternion.Euler(38f, 200f, 0f);
        var sun = lg.AddComponent<Light>(); sun.type = LightType.Directional; sun.color = new Color(1f, 0.93f, 0.8f); sun.intensity = 1.25f; sun.shadows = LightShadows.None;
        sun.enabled = false; // OverworldAtmosphere turns it on only while the player is up here
        var atm = root.gameObject.AddComponent<OverworldAtmosphere>();
        var so = new SerializedObject(atm);
        so.FindProperty("region").boundsValue = new Bounds(new Vector3(C.x, 75f, C.z), new Vector3(OceanSize, 130f, OceanSize));
        so.FindProperty("sun").objectReferenceValue = sun;
        so.FindProperty("fogDensity").floatValue = 0.0038f;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ------------------------------------------------------------------ saved cave fixes
    static string CaveFixes()
    {
        var sb = new StringBuilder();
        int madeTrigger = 0, movedLayer = 0, zoneCount = 0;
        foreach (var bc in Object.FindObjectsByType<BoxCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var root = bc.transform.root.name;
            if (root != "Cave Map" && root != "Zipline Network") continue;
            var n = bc.name;
            bool zone = bc.GetComponent<ZoneDiscoveryTrigger>() != null || bc.GetComponent<ChasmSafetyNet>() != null || bc.GetComponent<DamageZone>() != null
                        || (n.Contains("Zone") && (n.Contains("Trigger") || n.Contains("trigger")));
            if (zone)
            {
                zoneCount++;
                if (!bc.isTrigger) { bc.isTrigger = true; madeTrigger++; sb.AppendLine("  isTrigger -> true: " + n); }
            }
            var mr = bc.GetComponent<MeshRenderer>();
            if (bc.isTrigger && bc.gameObject.layer == walkLayer && (mr == null || !mr.enabled))
            {
                bc.gameObject.layer = 2; movedLayer++;
                sb.AppendLine("  Default -> Ignore Raycast: " + n);
            }
        }
        sb.Insert(0, $"zone triggers: {zoneCount} checked, {madeTrigger} switched to isTrigger, {movedLayer} moved off the locomotion layer\n");

        // lift call buttons: button centre 0.75 m above the landing floor (gorilla shoulder height)
        var landings = GameObject.Find("Zipline Network/Lift System/Landings").transform;
        foreach (Transform door in landings)
        {
            var btn = door.Find("Call Button"); if (btn == null) continue;
            float cur = door.InverseTransformPoint(btn.position).y;
            float target = 0.70f; // door origin sits ~0.05 m below the floor surface
            float d = target - cur;
            foreach (var part in new[] { "Call Button", "Call Panel", "Call Label" })
            {
                var t = door.Find(part); if (t != null) t.position += door.up * d;
            }
            var disp = door.Find("Lift Display");
            if (disp != null) { var lp = door.InverseTransformPoint(disp.position); lp.y = 1.25f; disp.position = door.TransformPoint(lp); }
            sb.AppendLine($"  {door.name}: call button local y {cur:0.00} -> {door.InverseTransformPoint(btn.position).y:0.00}");
        }
        return sb.ToString();
    }
}
