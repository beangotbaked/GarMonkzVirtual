using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GarMonkz.Overworld;
using UnityEngine;
using UnityEngine.Rendering;

/// Play Mode: steps the DayNightCycle through the day, checks lighting follows the sky, saves sky screenshots, and
/// checks the caves keep their own lighting.
public static class PlayTestSky
{
    static async Task Frames(int n) { for (int i = 0; i < n; i++) { int f = Time.frameCount; while (Time.frameCount == f) await Task.Yield(); } }
    static StringBuilder sb; static bool ok;
    static void Check(bool c, string w) { ok &= c; sb.AppendLine((c ? "PASS " : "FAIL ") + w); }
    static bool Near(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.02f;

    static void Snap(string file, Vector3 from, Vector3 dir, float fov)
    {
        var main = Camera.main; var go = new GameObject("Snap Cam"); var cam = go.AddComponent<Camera>();
        cam.cullingMask = main.cullingMask; cam.fieldOfView = fov; cam.nearClipPlane = 0.05f; cam.farClipPlane = 1000f; cam.clearFlags = CameraClearFlags.Skybox;
        go.transform.position = from; go.transform.rotation = Quaternion.LookRotation(dir);
        var rt = new RenderTexture(960, 540, 24); cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
        var tex = new Texture2D(960, 540, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply(); RenderTexture.active = null;
        System.IO.File.WriteAllBytes("Screenshots/" + file, tex.EncodeToPNG()); cam.targetTexture = null; Object.Destroy(rt); Object.Destroy(tex); Object.Destroy(go);
    }

    // lighting exactly as the headset camera renders it (cave scripts rewrite it in Update, OverworldAtmosphere re-applies in LateUpdate)
    static async Task<(AmbientMode mode, Color sky, Color eq, Color fog)> RenderTimeLighting()
    {
        (AmbientMode, Color, Color, Color) got = default; bool have = false;
        void Grab(ScriptableRenderContext c, Camera cam) { if (!have && cam == Camera.main) { got = (RenderSettings.ambientMode, RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.fogColor); have = true; } }
        RenderPipelineManager.beginCameraRendering += Grab;
        for (int i = 0; i < 10 && !have; i++) await Frames(1);
        RenderPipelineManager.beginCameraRendering -= Grab;
        return got;
    }
    static void ApplyOutdoors(OverworldAtmosphere atm) => typeof(OverworldAtmosphere).GetMethod("Apply", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(atm, new object[] { atm.InOverworld });

    public static async Task<string> Run()
    {
        sb = new StringBuilder(); ok = true;
        var cycle = DayNightCycle.Instance; var atm = OverworldAtmosphere.Instance; var pl = GorillaLocomotion.Player.Instance;
        var hp = GarMonkz.Survival.PlayerHealth.Local;
        Check(cycle != null && atm != null, "DayNightCycle + OverworldAtmosphere running");
        var sun = RenderSettings.sun;
        await Frames(5);
        Check(atm.InOverworld, $"spawned outdoors (head {pl.headCollider.transform.position})");
        sb.AppendLine($"INFO live shared-clock time of day {cycle.TimeOfDay:0.000}");

        cycle.UseFixedTime = true;
        var times = new (string name, float t)[] { ("night", 0.02f), ("dawn", 0.235f), ("sunrise", 0.262f), ("noon", 0.5f), ("sunset", 0.738f), ("dusk", 0.768f) };
        float lastAmb = -1f;
        foreach (var (name, t) in times)
        {
            cycle.FixedTimeOfDay = t; await Frames(12);
            var cur = cycle.Current; var L = await RenderTimeLighting();
            Check(L.mode == AmbientMode.Trilight && Near(L.sky, cur.ambientSky) && Near(L.eq, cur.ambientEquator) && Near(L.fog, cycle.FogColor),
                $"[{name} t={t}] at render time: trilight ambient sky {L.sky} / equator {L.eq} + fog {L.fog} follow the sky");
            var toLight = -sun.transform.forward;
            bool lightOk = cycle.IsNight ? Vector3.Angle(toLight, cycle.MoonDirection) < 15f : Vector3.Angle(toLight, cycle.SunDirection) < 15f || cycle.SunDirection.y < 0.02f;
            Check(sun.enabled && lightOk, $"[{name}] light = {(cycle.IsNight ? "moon" : "sun")} (elev {cycle.SunElevation:0}°, intensity {sun.intensity:0.00}, color {sun.color})");
            lastAmb = RenderSettings.ambientSkyColor.grayscale;
            // look toward the sun (or the moon at night), a little above the horizon
            var target = cycle.IsNight ? cycle.MoonDirection : cycle.SunDirection;
            var flat = new Vector3(target.x, 0f, target.z).normalized;
            var look = name == "noon" ? (flat * 0.6f + Vector3.up * 0.8f).normalized : (flat + Vector3.up * Mathf.Max(0.12f, target.y * 0.9f)).normalized;
            ApplyOutdoors(atm);
            Snap($"sky_{name}.png", pl.headCollider.transform.position + Vector3.up * 2f, look, 90f);
        }
        await Frames(30);
        var probes = Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None);
        Check(probes.Length >= 2 && probes.All(p => p.realtimeTexture != null || p.texture != null), $"{probes.Length} sky reflection probes rendered ({string.Join(", ", probes.Select(p => p.name + (p.texture != null ? " ok" : " empty")))})");

        // the caves: lighting must go back to the cave settings
        cycle.FixedTimeOfDay = 0.5f;
        var shop = Object.FindObjectsByType<GarMonkz.Shop.TechShopPanel>(FindObjectsSortMode.None).First(s => s.transform.parent != null && s.transform.parent.name == "Upgrade Machine");
        var canvas = shop.GetComponentInChildren<Canvas>().transform;
        var front = canvas.position - canvas.forward * 1.3f; front.y = (GameObject.Find("Mining Shop").transform.position.y + 0.02f) + 0.9f;
        hp.TeleportTo(front); await Frames(20);
        var cam = Camera.main; var CL = await RenderTimeLighting();
        Check(!atm.InOverworld && CL.mode == AmbientMode.Flat && cam.clearFlags != CameraClearFlags.Skybox && !sun.enabled,
            $"in the caves: cave lighting restored (ambient {CL.mode} {RenderSettings.ambientLight}, clear {cam.clearFlags}, sun off)");
        Snap("sky_cave_check.png", pl.headCollider.transform.position, canvas.position - pl.headCollider.transform.position, 70f);

        cycle.UseFixedTime = false;
        return (ok ? "ALL PASS\n" : "SOME FAILED\n") + sb;
    }
}
