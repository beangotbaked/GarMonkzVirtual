using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Cave echo for player voices: Hub = StoneRoom, Zones 1-3 = Cave, Zones 4-6 = Quarry (deep caverns), spheres sized
/// to each cavern; Overworld stays dry. Player voice AudioSource (NetworkPlayerPrefab/Head) must not bypass zones.
public static class VoiceReverb
{
    const string PrefabPath = "Assets/Prefabs/Network/NetworkPlayerPrefab.prefab";

    static Bounds RB(Transform t) { var r = t.GetComponent<Renderer>(); return r.bounds; }

    public static string Apply()
    {
        var sb = new StringBuilder();
        // 1) player voice source
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        var head = root.transform.Find("Head"); var src = head != null ? head.GetComponent<AudioSource>() : null;
        if (src == null) sb.AppendLine("NetworkPlayerPrefab/Head has no AudioSource!");
        else
        {
            bool changed = src.bypassReverbZones || src.bypassEffects;
            src.bypassReverbZones = false; src.bypassEffects = false;
            if (changed) PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            sb.AppendLine($"NetworkPlayerPrefab/Head AudioSource: Bypass Reverb Zones = {src.bypassReverbZones} ({(changed ? "fixed + prefab saved" : "already correct")}), spatial blend {src.spatialBlend}");
        }
        PrefabUtility.UnloadPrefabContents(root);

        var map = GameObject.Find("Cave Map").transform;
        // 2) Hub Room: subtle stone room echo
        var hub = map.Find("Hub Room");
        var hubZone = hub.Find("Hub Stone Room Reverb");
        if (hubZone == null) { hubZone = new GameObject("Hub Stone Room Reverb").transform; hubZone.SetParent(hub, false); }
        var hf = RB(hub.Find("Floor")); var hc = RB(hub.Find("Ceiling"));
        var hubCenter = new Vector3(hf.center.x, (hf.max.y + hc.min.y) * 0.5f, hf.center.z);
        hubZone.position = hubCenter;
        var hz = hubZone.GetComponent<AudioReverbZone>(); if (hz == null) hz = hubZone.gameObject.AddComponent<AudioReverbZone>();
        var hubHalf = new Vector3(hf.extents.x - 0.4f, (hc.min.y - hf.max.y) * 0.5f, hf.extents.z - 0.4f);
        hz.reverbPreset = AudioReverbPreset.Stoneroom; hz.minDistance = Mathf.Min(hubHalf.x, hubHalf.z); hz.maxDistance = hubHalf.magnitude + 0.3f;
        sb.AppendLine($"Hub Room: Stoneroom at {hubCenter:0.0}, min {hz.minDistance:0.0} / max {hz.maxDistance:0.0} m");

        // 3) zones: Cave (1-3), Quarry (deep 4-6), spheres covering each cavern
        foreach (Transform z in map)
        {
            if (!z.name.StartsWith("Zone ") || z.name == "Zone Atmosphere") continue;
            var rv = z.Find("Cave Reverb");
            if (rv == null) { rv = new GameObject("Cave Reverb").transform; rv.SetParent(z, true); }
            var f = RB(z.Find("Floor")); var c = RB(z.Find("Ceiling"));
            float wall = 1.2f;
            var half = new Vector3(f.extents.x - wall, (c.min.y - f.max.y) * 0.5f, f.extents.z - wall);
            var center = new Vector3(f.center.x, (f.max.y + c.min.y) * 0.5f, f.center.z);
            rv.position = center;
            var rz = rv.GetComponent<AudioReverbZone>(); if (rz == null) rz = rv.gameObject.AddComponent<AudioReverbZone>();
            int num = int.Parse(z.name.Substring(5, 1));
            rz.reverbPreset = num >= 4 ? AudioReverbPreset.Quarry : AudioReverbPreset.Cave;
            rz.minDistance = Mathf.Max(Mathf.Min(half.x, half.z) * 0.85f, half.y + 0.5f); // full echo across the floor, even in tall caverns
            rz.maxDistance = half.magnitude + 1f;                   // fades out at the far corners / ceiling
            sb.AppendLine($"{z.name}: {rz.reverbPreset} at {center:0.0}, min {rz.minDistance:0.0} / max {rz.maxDistance:0.0} m");
        }
        // 4) Tunnel 1 corridor echo must not spill into the Hub
        var t1 = map.Find("Tunnel 1/Cave Reverb");
        if (t1 != null)
        {
            var z1 = t1.GetComponent<AudioReverbZone>();
            float toDoor = t1.position.z - 6.0f;            // Hub north door plane
            z1.maxDistance = Mathf.Min(z1.maxDistance, toDoor + 0.5f); z1.minDistance = Mathf.Min(z1.minDistance, z1.maxDistance * 0.7f);
            sb.AppendLine($"Tunnel 1 StoneCorridor trimmed to max {z1.maxDistance:0.0} m (stops at the Hub door)");
        }
        EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        return sb.ToString();
    }

    public static string Verify()
    {
        var sb = new StringBuilder(); bool ok = true;
        void Check(bool c, string w) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + w); }
        var pf = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var src = pf.transform.Find("Head").GetComponent<AudioSource>();
        Check(!src.bypassReverbZones && !src.bypassEffects, "NetworkPlayerPrefab/Head voice AudioSource does not bypass reverb zones");
        var zones = Object.FindObjectsByType<AudioReverbZone>(FindObjectsSortMode.None);
        AudioReverbPreset? At(Vector3 p) // strongest zone at a point (inside min distance)
        {
            var z = zones.Where(r => r.enabled && Vector3.Distance(r.transform.position, p) <= r.minDistance).OrderBy(r => Vector3.Distance(r.transform.position, p)).FirstOrDefault();
            return z != null ? z.reverbPreset : (AudioReverbPreset?)null;
        }
        float Coverage(Vector3 p) => zones.Where(r => r.enabled).Select(r => Vector3.Distance(r.transform.position, p) <= r.maxDistance ? 1f : 0f).DefaultIfEmpty(0).Max();
        Check(At(new Vector3(1.6f, 0.6f, 1.6f)) == AudioReverbPreset.Stoneroom, "Hub centre: Stoneroom echo");
        var map = GameObject.Find("Cave Map").transform;
        foreach (Transform z in map)
        {
            if (!z.name.StartsWith("Zone ") || z.name == "Zone Atmosphere") continue;
            var f = z.Find("Floor").GetComponent<Renderer>().bounds;
            int num = int.Parse(z.name.Substring(5, 1));
            var want = num >= 4 ? AudioReverbPreset.Quarry : AudioReverbPreset.Cave;
            var mid = new Vector3(f.center.x, f.max.y + 1.5f, f.center.z);
            Check(At(mid) == want, $"{z.name}: {want} at head height in the middle");
            int covered = 0, total = 0;
            for (float u = 0.1f; u <= 0.91f; u += 0.2f)
                for (float v = 0.1f; v <= 0.91f; v += 0.2f)
                {
                    var p = new Vector3(Mathf.Lerp(f.min.x + 1.2f, f.max.x - 1.2f, u), f.max.y + 1.5f, Mathf.Lerp(f.min.z + 1.2f, f.max.z - 1.2f, v));
                    total++; if (Coverage(p) > 0) covered++;
                }
            Check(covered == total, $"{z.name}: echo reaches {covered}/{total} spots across the floor");
        }
        var ow = GameObject.Find("Overworld");
        Check(!zones.Any(r => r.transform.IsChildOf(ow.transform)), "no reverb zone inside the Overworld");
        var plaza = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => r.transform.IsChildOf(ow.transform) && !(r is ParticleSystemRenderer)).Select(r => r.bounds.center).ToList();
        Check(plaza.All(p => Coverage(p) == 0), $"Overworld Sky-Pillar stays dry ({plaza.Count} spots outside every reverb sphere)");
        Check(Coverage(new Vector3(-600f, 96f, -600f)) == 0, "player spawn on the Overworld plaza is dry");
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }

    public static string Save() { var s = EditorSceneManager.GetActiveScene(); return $"saved {s.path}: {EditorSceneManager.SaveScene(s)}"; }
}
