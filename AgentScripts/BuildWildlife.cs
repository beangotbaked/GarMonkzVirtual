using System.Collections.Generic;
using System.Linq;
using System.Text;
using GarMonkz.Wildlife;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Cave wildlife + procedural ambience: materials, bat roost clusters on the low ceilings / overhangs of Zones 2-6,
/// the Cave Critters + Procedural Ambience managers (with golden pollen), and golden sunbeams on the Overworld.
public static class BuildWildlife
{
    const string MatDir = "Assets/Materials/Wildlife";
    static StringBuilder sb;

    static Material Lit(string name, Color baseC, Color emis, float smooth, float metal = 0f)
    {
        var path = $"{MatDir}/{name}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", baseC); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
        m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emis); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        m.enableInstancing = true; EditorUtility.SetDirty(m); return m;
    }

    static Material Copy(string srcPath, string name, Color c)
    {
        var path = $"{MatDir}/{name}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var src = AssetDatabase.LoadAssetAtPath<Material>(srcPath);
        if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); } else m.CopyPropertiesFromMaterial(src);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        EditorUtility.SetDirty(m); return m;
    }

    public static string Build()
    {
        sb = new StringBuilder();
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Wildlife");
        var batMats = new Material[7];
        var glows = new[] { Color.white, new Color(1f, 0.8f, 0.5f), new Color(0.3f, 0.9f, 1f), new Color(0.75f, 0.4f, 1f), new Color(1f, 0.45f, 0.12f), new Color(0.95f, 0.3f, 1f), new Color(1f, 0.85f, 0.35f) };
        for (int z = 2; z <= 6; z++) batMats[z] = Lit($"Crystal Bat Zone {z}", new Color(0.12f, 0.1f, 0.14f), glows[z] * 1.6f, 0.4f);
        var beetle = Lit("Golden Geode Beetle", new Color(1f, 0.76f, 0.22f), new Color(1.1f, 0.7f, 0.15f), 0.85f, 0.85f);
        var trail = Copy("Assets/Materials/Mining/Ambient Particles (Additive).mat", "Critter Glow Trail", Color.white);
        var pollenMat = Copy("Assets/Materials/Mining/Ambient Particles (Additive).mat", "Golden Pollen", new Color(1f, 0.85f, 0.45f, 1f));
        var shaftSrc = GameObject.Find("Cave Map/Zone 3 - Amethyst Geode Rift/Light Shafts").GetComponentInChildren<Renderer>().sharedMaterial;
        var sunbeam = Copy(AssetDatabase.GetAssetPath(shaftSrc), "Overworld Sunbeam", new Color(1f, 0.88f, 0.55f, 0.07f));

        // ---- cave critters + roosts
        var old = GameObject.Find("Cave Critters"); if (old != null) Object.DestroyImmediate(old);
        var crit = new GameObject("Cave Critters"); var cc = crit.AddComponent<CaveCritters>();
        var roostRoot = new GameObject("Bat Roosts").transform; roostRoot.SetParent(crit.transform, false);
        Physics.SyncTransforms();
        var roosts = new List<(Transform t, int zone, int count)>();
        var rnd = new System.Random(77);
        foreach (Transform z in GameObject.Find("Cave Map").transform)
        {
            if (!z.name.StartsWith("Zone ") || z.name == "Zone Atmosphere") continue;
            int zone = z.name[5] - '0'; if (zone < 2) continue;
            var f = z.Find("Floor").GetComponent<Renderer>().bounds;
            var cands = new List<(Vector3 p, float h)>();
            for (float x = f.min.x + 2f; x < f.max.x - 2f; x += 2.2f)
                for (float zz = f.min.z + 2f; zz < f.max.z - 2f; zz += 2.2f)
                {
                    var o = new Vector3(x, f.max.y + 1.6f, zz);
                    if (Physics.CheckSphere(o, 0.3f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (!Physics.Raycast(o, Vector3.up, out var h, 45f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (h.normal.y > -0.3f || !CaveCritters.IsRock(h.collider)) continue;
                    // must have open floor below (not over a lava pool trigger etc. - those are triggers anyway)
                    cands.Add((h.point, h.point.y - f.max.y));
                }
            // prefer low overhangs (reachable), keep clusters apart
            var picked = new List<Vector3>();
            foreach (var c in cands.OrderBy(c => c.h + (float)rnd.NextDouble() * 4f))
            {
                if (picked.Count >= 6) break;
                if (picked.Any(p => (p - c.p).magnitude < 7f)) continue;
                picked.Add(c.p);
            }
            foreach (var p in picked)
            {
                var t = new GameObject($"Roost Zone {zone}").transform; t.SetParent(roostRoot, false); t.position = p;
                roosts.Add((t, zone, rnd.Next(3, 7)));
            }
            sb.AppendLine($"{z.name}: {picked.Count} bat clusters, roost heights {string.Join(", ", picked.Select(p => (p.y - f.max.y).ToString("0")))} m");
        }
        var so = new SerializedObject(cc);
        var ra = so.FindProperty("roosts"); ra.arraySize = roosts.Count;
        for (int i = 0; i < roosts.Count; i++)
        {
            var e = ra.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("point").objectReferenceValue = roosts[i].t; e.FindPropertyRelative("zone").intValue = roosts[i].zone; e.FindPropertyRelative("count").intValue = roosts[i].count;
        }
        var bm = so.FindProperty("batMaterials"); bm.arraySize = 7; for (int i = 0; i < 7; i++) bm.GetArrayElementAtIndex(i).objectReferenceValue = batMats[i];
        so.FindProperty("trailMaterial").objectReferenceValue = trail;
        so.FindProperty("beetleMaterial").objectReferenceValue = beetle;
        var gems = new[] { "Golden Shard Chunk", "Emerald Chunk", "Glowing Crystal Chunk" }.Select(n => AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Mining/{n}.prefab")).Where(g => g != null).ToArray();
        var ga = so.FindProperty("gemPrefabs"); ga.arraySize = gems.Length; for (int i = 0; i < gems.Length; i++) ga.GetArrayElementAtIndex(i).objectReferenceValue = gems[i];
        so.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine($"Cave Critters: {roosts.Count} bat clusters ({roosts.Sum(r => r.count)} bats), beetles spawn at runtime, {gems.Length} gem rewards");

        // ---- procedural ambience + golden pollen
        var oldA = GameObject.Find("Procedural Ambience"); if (oldA != null) Object.DestroyImmediate(oldA);
        var amb = new GameObject("Procedural Ambience"); var am = amb.AddComponent<ProceduralAmbienceManager>();
        var pol = new GameObject("Golden Pollen"); pol.transform.SetParent(amb.transform, false);
        var ps = pol.AddComponent<ParticleSystem>();
        var m = ps.main; m.loop = true; m.prewarm = true; m.startLifetime = new ParticleSystem.MinMaxCurve(10f, 16f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.12f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.08f); m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.86f, 0.45f), new Color(1f, 0.95f, 0.7f));
        m.maxParticles = 320; m.simulationSpace = ParticleSystemSimulationSpace.World; m.gravityModifier = -0.002f;
        var em = ps.emission; em.rateOverTime = 26f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(34f, 14f, 34f);
        var no = ps.noise; no.enabled = true; no.strength = 0.3f; no.frequency = 0.2f; no.scrollSpeed = 0.08f;
        var col = ps.colorOverLifetime; col.enabled = true; var gr = new Gradient();
        gr.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.9f, 0.25f), new GradientAlphaKey(0.9f, 0.75f), new GradientAlphaKey(0, 1) }); col.color = gr;
        pol.GetComponent<ParticleSystemRenderer>().sharedMaterial = pollenMat;
        var aso = new SerializedObject(am); aso.FindProperty("pollen").objectReferenceValue = ps; aso.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine("Procedural Ambience manager + golden pollen added");

        // ---- sunbeams slanting down onto the pillar summit (parallel to the Overworld sun)
        var ow = GameObject.Find("Overworld").transform;
        var oldB = ow.Find("Sunbeams"); if (oldB != null) Object.DestroyImmediate(oldB.gameObject);
        var beams = new GameObject("Sunbeams").transform; beams.SetParent(ow, false);
        var sunFwd = GameObject.Find("Overworld/Overworld Sun").transform.forward;
        var plaza = GameObject.Find("Overworld/Overworld Plaza Spawn").transform.position;
        var offs = new[] { new Vector3(14f, 0, 9f), new Vector3(-16f, 0, 12f), new Vector3(9f, 0, -17f), new Vector3(-12f, 0, -13f), new Vector3(24f, -6f, -4f), new Vector3(-26f, -8f, 2f), new Vector3(3f, 0, 22f) };
        foreach (var o in offs)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder); g.name = "Sunbeam"; Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(beams, false);
            float len = (float)(55 + rnd.NextDouble() * 25), w = (float)(3 + rnd.NextDouble() * 4);
            var ground = plaza + o - Vector3.up * 2f;
            g.transform.position = ground - sunFwd * len * 0.5f;
            g.transform.rotation = Quaternion.FromToRotation(Vector3.up, -sunFwd);
            g.transform.localScale = new Vector3(w, len * 0.5f, w);
            var r = g.GetComponent<Renderer>(); r.sharedMaterial = sunbeam; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        sb.AppendLine($"{offs.Length} golden sunbeams around the pillar summit");
        EditorSceneManager.MarkSceneDirty(crit.scene);
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }

    public static string Save() { var s = EditorSceneManager.GetActiveScene(); return $"saved {s.path}: {EditorSceneManager.SaveScene(s)}"; }
}
