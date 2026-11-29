using System.IO;
using System.Text;
using GarMonkz.Overworld;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// Atmospheric sky + day/night cycle. Run Build(), then Save().
public static class BuildSky
{
    const string NoisePath = "Assets/Textures/Sky/Sky Cloud Noise.png";
    const string MatPath = "Assets/Materials/Sky/Atmospheric Sky.mat";

    // ---- seamless (periodic) value-noise fbm
    static float Hash(int x, int y, int seed) { unchecked { int h = x * 374761393 + y * 668265263 + seed * 2147483647; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffffff) / 16777215f; } }
    static float Value(float x, float y, int period, int seed)
    {
        int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y); float fx = x - xi, fy = y - yi;
        int x0 = ((xi % period) + period) % period, y0 = ((yi % period) + period) % period, x1 = (x0 + 1) % period, y1 = (y0 + 1) % period;
        float u = fx * fx * (3 - 2 * fx), v = fy * fy * (3 - 2 * fy);
        return Mathf.Lerp(Mathf.Lerp(Hash(x0, y0, seed), Hash(x1, y0, seed), u), Mathf.Lerp(Hash(x0, y1, seed), Hash(x1, y1, seed), u), v);
    }
    static float Fbm(float u, float v, int basePeriod, int octaves, int seed, bool billow)
    {
        float sum = 0, amp = 0.5f, norm = 0; int period = basePeriod;
        for (int o = 0; o < octaves; o++)
        {
            float n = Value(u * period, v * period, period, seed + o * 31);
            if (billow) n = 1f - Mathf.Abs(n * 2f - 1f);
            sum += n * amp; norm += amp; amp *= 0.5f; period *= 2;
        }
        return sum / norm;
    }

    static Texture2D MakeNoise()
    {
        const int N = 256;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false, true);
        var px = new Color[N * N];
        float minR = 1, maxR = 0, minG = 1, maxG = 0;
        var r = new float[N * N]; var g = new float[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float u = x / (float)N, v = y / (float)N;
            r[y * N + x] = Fbm(u, v, 4, 5, 11, false);
            g[y * N + x] = Fbm(u, v, 8, 4, 97, true);
        }
        foreach (var f in r) { minR = Mathf.Min(minR, f); maxR = Mathf.Max(maxR, f); }
        foreach (var f in g) { minG = Mathf.Min(minG, f); maxG = Mathf.Max(maxG, f); }
        for (int i = 0; i < px.Length; i++) px[i] = new Color(Mathf.InverseLerp(minR, maxR, r[i]), Mathf.InverseLerp(minG, maxG, g[i]), 0f, 1f);
        tex.SetPixels(px); tex.Apply();
        return tex;
    }

    static void EnsureFolder(string path)
    {
        var parts = path.Split('/'); var cur = parts[0];
        for (int i = 1; i < parts.Length; i++) { var next = cur + "/" + parts[i]; if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]); cur = next; }
    }

    static ReflectionProbe Probe(Transform parent, string name, Bounds b)
    {
        var t = parent.Find(name); var go = t != null ? t.gameObject : new GameObject(name);
        go.transform.SetParent(parent, true); go.transform.position = b.center;
        if (!go.TryGetComponent<ReflectionProbe>(out var p)) p = go.AddComponent<ReflectionProbe>();
        p.mode = ReflectionProbeMode.Realtime;
        p.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
        p.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces; // spread over frames: no hitch on Quest
        p.resolution = 64;
        p.hdr = true;
        p.cullingMask = 0;                       // sky only: cheap, and it's what the open areas reflect
        p.clearFlags = ReflectionProbeClearFlags.Skybox;
        p.boxProjection = false;
        p.center = Vector3.zero; p.size = b.size;
        p.importance = 1; p.blendDistance = 4f;
        p.intensity = 1f;
        return p;
    }

    public static string Build()
    {
        var sb = new StringBuilder();
        sb.AppendLine("color space: " + PlayerSettings.colorSpace);

        // noise texture
        EnsureFolder("Assets/Textures/Sky");
        var tex = MakeNoise();
        File.WriteAllBytes(NoisePath, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(NoisePath, ImportAssetOptions.ForceUpdate);
        var ti = (TextureImporter)AssetImporter.GetAtPath(NoisePath);
        ti.sRGBTexture = false; ti.wrapMode = TextureWrapMode.Repeat; ti.mipmapEnabled = true; ti.filterMode = FilterMode.Bilinear;
        ti.textureCompression = TextureImporterCompression.Uncompressed; ti.alphaSource = TextureImporterAlphaSource.None;
        ti.SaveAndReimport();
        var noise = AssetDatabase.LoadAssetAtPath<Texture2D>(NoisePath);

        // material
        EnsureFolder("Assets/Materials/Sky");
        var shader = Shader.Find("GarMonkz/AtmosphericSky");
        if (shader == null) return "shader GarMonkz/AtmosphericSky not found (compile error?)";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat == null) { mat = new Material(shader) { name = "Atmospheric Sky" }; AssetDatabase.CreateAsset(mat, MatPath); }
        mat.shader = shader; mat.SetTexture("_CloudNoise", noise);
        EditorUtility.SetDirty(mat);

        // cycle on the Overworld object, next to OverworldAtmosphere
        var atm = Object.FindFirstObjectByType<OverworldAtmosphere>(FindObjectsInactive.Include);
        var so = new SerializedObject(atm);
        var sun = (Light)so.FindProperty("sun").objectReferenceValue;
        var region = so.FindProperty("region").boundsValue;
        var extras = so.FindProperty("extraRegions");
        if (!atm.TryGetComponent<DayNightCycle>(out var cycle)) cycle = atm.gameObject.AddComponent<DayNightCycle>();
        var probes = new ReflectionProbe[1 + extras.arraySize];
        probes[0] = Probe(atm.transform, "Sky Reflection Probe (Overworld)", region);
        for (int i = 0; i < extras.arraySize; i++) probes[1 + i] = Probe(atm.transform, "Sky Reflection Probe (Outdoor " + (i + 1) + ")", extras.GetArrayElementAtIndex(i).boundsValue);
        var cso = new SerializedObject(cycle);
        cso.FindProperty("skyMaterial").objectReferenceValue = mat;
        cso.FindProperty("sunLight").objectReferenceValue = sun;
        var pp = cso.FindProperty("skyProbes"); pp.arraySize = probes.Length;
        for (int i = 0; i < probes.Length; i++) pp.GetArrayElementAtIndex(i).objectReferenceValue = probes[i];
        cso.ApplyModifiedPropertiesWithoutUndo();

        // sun: soft realtime light, no shadows (Quest budget, as before)
        sun.lightmapBakeType = LightmapBakeType.Realtime; sun.shadows = LightShadows.None;
        EditorUtility.SetDirty(sun);

        RenderSettings.skybox = mat;
        EditorSceneManager.MarkSceneDirty(atm.gameObject.scene);
        sb.AppendLine($"cycle on '{atm.name}', sun='{sun.name}', probes: " + string.Join(", ", System.Array.ConvertAll(probes, p => p.name + " size " + p.size)));
        sb.AppendLine("skybox = " + RenderSettings.skybox.name);
        return sb.ToString();
    }

    public static string Save() { AssetDatabase.SaveAssets(); var s = UnityEngine.SceneManagement.SceneManager.GetActiveScene(); return "saved " + s.path + " " + EditorSceneManager.SaveScene(s); }
}

public static class BuildSkyBeams
{
    public static string Wire()
    {
        var cycle = Object.FindFirstObjectByType<GarMonkz.Overworld.DayNightCycle>(FindObjectsInactive.Include);
        var beams = GameObject.Find("Overworld/Sunbeams").GetComponentsInChildren<Renderer>(true);
        var so = new SerializedObject(cycle); var p = so.FindProperty("sunbeams"); p.arraySize = beams.Length;
        for (int i = 0; i < beams.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = beams[i];
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(cycle.gameObject.scene);
        return "wired " + beams.Length + " sunbeams";
    }
}
