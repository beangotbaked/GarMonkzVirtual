namespace GarMonkz.Overworld
{
    using System;
    using UnityEngine;
    using UnityEngine.Rendering;

    /// <summary>
    /// Day / night cycle for the open-sky areas. Every frame it works out the sun + moon positions and a sky palette
    /// for the current time of day, pushes them to the GarMonkz/AtmosphericSky skybox (as _GMSky_* globals), turns the
    /// Overworld Sun into sunlight by day / moonlight by night, and re-renders the sky reflection probes as the sun moves.
    /// <see cref="OverworldAtmosphere"/> calls <see cref="ApplyOutdoorEnvironment"/> while you're outdoors, so ambient
    /// (sky / equator / ground) light and fog follow the sky; the caves keep their own lighting untouched.
    /// Multiplayer: time comes from the UTC clock, so every player in every lobby sees the same sky with no networking.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-50)]
    public class DayNightCycle : MonoBehaviour
    {
        [Serializable]
        public class SkyPhase
        {
            [Header("Sky")]
            public Color zenith = Color.blue;
            public Color horizon = Color.cyan;
            public Color ground = Color.gray;
            [Tooltip("Sun / moon disc tint, silver linings")] public Color sunColor = Color.white;
            [Tooltip("Scattering glow around the sun + sunrise/sunset horizon band")] public Color halo = Color.white;
            public Color cloudLit = Color.white;
            public Color cloudShadow = Color.gray;
            [Header("Scene lighting")]
            public Color lightColor = Color.white;
            public float lightIntensity = 1f;
            public Color ambientSky = Color.gray;
            public Color ambientEquator = Color.gray;
            public Color ambientGround = Color.gray;

            public SkyPhase() { }
            public SkyPhase(string zen, string hor, string gnd, string sun, string hal, string cLit, string cSh, string light, float intensity, string aSky, string aEq, string aGnd)
            {
                zenith = C(zen); horizon = C(hor); ground = C(gnd); sunColor = C(sun); halo = C(hal); cloudLit = C(cLit); cloudShadow = C(cSh);
                lightColor = C(light); lightIntensity = intensity; ambientSky = C(aSky); ambientEquator = C(aEq); ambientGround = C(aGnd);
            }
            static Color C(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;

            public static SkyPhase Lerp(SkyPhase a, SkyPhase b, float t, SkyPhase into)
            {
                into.zenith = Color.Lerp(a.zenith, b.zenith, t); into.horizon = Color.Lerp(a.horizon, b.horizon, t); into.ground = Color.Lerp(a.ground, b.ground, t);
                into.sunColor = Color.Lerp(a.sunColor, b.sunColor, t); into.halo = Color.Lerp(a.halo, b.halo, t);
                into.cloudLit = Color.Lerp(a.cloudLit, b.cloudLit, t); into.cloudShadow = Color.Lerp(a.cloudShadow, b.cloudShadow, t);
                into.lightColor = Color.Lerp(a.lightColor, b.lightColor, t); into.lightIntensity = Mathf.Lerp(a.lightIntensity, b.lightIntensity, t);
                into.ambientSky = Color.Lerp(a.ambientSky, b.ambientSky, t); into.ambientEquator = Color.Lerp(a.ambientEquator, b.ambientEquator, t); into.ambientGround = Color.Lerp(a.ambientGround, b.ambientGround, t);
                return into;
            }
        }

        [Header("Time")]
        [Tooltip("Real minutes for one full day + night.")]
        [SerializeField, Min(0.5f)] private float dayLengthMinutes = 24f;
        [Tooltip("Shifts the shared clock (0..1 of a day), e.g. 0.25 to start a fresh server at a different time.")]
        [SerializeField, Range(0f, 1f)] private float clockOffset = 0f;
        [Tooltip("Freeze the sky at a fixed time (testing / screenshots). Also what the editor previews.")]
        [SerializeField] private bool useFixedTime = false;
        [Tooltip("0 = midnight, 0.25 = sunrise, 0.5 = noon, 0.75 = sunset.")]
        [SerializeField, Range(0f, 1f)] private float fixedTimeOfDay = 0.3f;
        [Tooltip("Days per full moon cycle.")]
        [SerializeField, Min(1f)] private float moonCycleDays = 8f;

        [Header("Sun path")]
        [Tooltip("Compass heading (degrees) of sunrise.")]
        [SerializeField] private float sunriseHeading = 90f;
        [Tooltip("How far the sun's arc leans away from straight overhead (degrees).")]
        [SerializeField, Range(0f, 60f)] private float pathTilt = 25f;

        [Header("References")]
        [SerializeField] private Material skyMaterial;
        [Tooltip("Directional light: the sun by day, the moon by night (the Overworld Sun).")]
        [SerializeField] private Light sunLight;
        [Tooltip("Realtime probes that capture only the sky (culling mask Nothing) for outdoor reflections.")]
        [SerializeField] private ReflectionProbe[] skyProbes = new ReflectionProbe[0];
        [SerializeField, Min(0.25f)] private float probeRefreshSeconds = 3f;
        [Tooltip("Fake light-shaft meshes: tinted by the sun and faded out as it sets (a runtime copy of their material is used).")]
        [SerializeField] private Renderer[] sunbeams = new Renderer[0];

        [Header("Clouds")]
        [SerializeField, Range(0f, 1f)] private float cloudCoverage = 0.45f;
        [Tooltip("Coverage drifts slowly by this much over time so the sky isn't always the same.")]
        [SerializeField, Range(0f, 0.4f)] private float cloudVariation = 0.15f;
        [SerializeField] private Vector2 windA = new Vector2(0.004f, 0.0015f);
        [SerializeField] private Vector2 windB = new Vector2(0.007f, -0.002f);

        [Header("Palette (blended through the day)")]
        public SkyPhase night = new SkyPhase("#03061A", "#16203F", "#090B14", "#C8D4F0", "#5B6FA8", "#3A4568", "#0F1324", "#8FA6E0", 0.22f, "#1E2850", "#18203A", "#0E1018");
        public SkyPhase dawn = new SkyPhase("#1C2656", "#E27D90", "#2A2030", "#FFB0A0", "#FF8FA4", "#F08CA2", "#3D2E58", "#FF9A80", 0.35f, "#4A4E80", "#A06878", "#2A2430");
        public SkyPhase sunrise = new SkyPhase("#3E6BB5", "#FFB66B", "#6A5040", "#FFE2A8", "#FFC070", "#FFD39C", "#8A6A88", "#FFC27A", 0.9f, "#7A90C0", "#E0A878", "#5A4A40");
        public SkyPhase day = new SkyPhase("#2F6FD8", "#A9D3F3", "#6B7A6A", "#FFF6E6", "#FFF0D0", "#FFFFFF", "#A8B8CC", "#FFF4E0", 1.3f, "#8DB4E8", "#B8CCDC", "#6E7560");
        public SkyPhase sunset = new SkyPhase("#3A4E9A", "#FF7A2E", "#5A3A2A", "#FFC080", "#FF7030", "#FF9A52", "#7A3A52", "#FF8A40", 0.85f, "#6E6EA8", "#E08050", "#50382C");
        public SkyPhase dusk = new SkyPhase("#141A48", "#B0507A", "#20182A", "#FFA0B0", "#D06082", "#C06080", "#2A2040", "#C07090", 0.3f, "#343A70", "#704060", "#1C1826");

        // phase timeline across the day (0 = midnight)
        private static readonly float[] keyTimes = { 0f, 0.205f, 0.235f, 0.265f, 0.34f, 0.66f, 0.735f, 0.765f, 0.795f, 1f };
        private SkyPhase[] keyPhases;
        private readonly SkyPhase current = new SkyPhase();

        private Material beamMaterial;
        private Color beamBase;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private float lastProbeTime = -999f;
        private Vector3 lastProbeSun;

        public static DayNightCycle Instance { get; private set; }
        /// <summary>0 = midnight, 0.25 = sunrise, 0.5 = noon, 0.75 = sunset.</summary>
        public float TimeOfDay { get; private set; }
        public Vector3 SunDirection { get; private set; } = Vector3.up;
        public Vector3 MoonDirection { get; private set; } = Vector3.down;
        /// <summary>Sun elevation in degrees (negative = below the horizon).</summary>
        public float SunElevation => Mathf.Asin(Mathf.Clamp(SunDirection.y, -1f, 1f)) * Mathf.Rad2Deg;
        public bool IsNight => SunElevation < -6f;
        public SkyPhase Current => current;
        /// <summary>Fog color that matches the horizon, so distant terrain melts into the sky.</summary>
        public Color FogColor => Color.Lerp(current.horizon, current.zenith, 0.12f);

        public bool UseFixedTime { get => useFixedTime; set => useFixedTime = value; }
        public float FixedTimeOfDay { get => fixedTimeOfDay; set => fixedTimeOfDay = Mathf.Repeat(value, 1f); }

        private static readonly int SunDirId = Shader.PropertyToID("_GMSky_SunDir"), MoonDirId = Shader.PropertyToID("_GMSky_MoonDir");
        private static readonly int ZenithId = Shader.PropertyToID("_GMSky_Zenith"), HorizonId = Shader.PropertyToID("_GMSky_Horizon"), GroundId = Shader.PropertyToID("_GMSky_Ground");
        private static readonly int SunColorId = Shader.PropertyToID("_GMSky_SunColor"), HaloId = Shader.PropertyToID("_GMSky_HaloColor");
        private static readonly int CloudLitId = Shader.PropertyToID("_GMSky_CloudLit"), CloudShadowId = Shader.PropertyToID("_GMSky_CloudShadow");
        private static readonly int ParamsId = Shader.PropertyToID("_GMSky_Params"), OffsetsId = Shader.PropertyToID("_GMSky_CloudOffsets"), TimeId = Shader.PropertyToID("_GMSky_Time");

        private void OnEnable()
        {
            Instance = this;
            keyPhases = null;
            Tick();
        }

        private void OnDisable() { if (Instance == this) Instance = null; }

        private void Start()
        {
            if (!Application.isPlaying || sunbeams == null || sunbeams.Length == 0 || sunbeams[0] == null) return;
            var src = sunbeams[0].sharedMaterial;
            if (src == null || !src.HasProperty(BaseColorId)) return;
            beamMaterial = new Material(src) { name = src.name + " (day/night)" };
            beamBase = src.GetColor(BaseColorId);
            foreach (var r in sunbeams) if (r != null) r.sharedMaterial = beamMaterial;
        }

        private void OnDestroy() { if (beamMaterial != null) Destroy(beamMaterial); }

        private void OnValidate()
        {
            keyPhases = null;
            if (isActiveAndEnabled) Tick();
        }

        private void Update()
        {
            // in the editor (not playing) only refresh when something changes (OnValidate), so the scene isn't dirtied every frame
            if (!Application.isPlaying) return;
            Tick();
            RefreshProbes();
        }

        private double ClockSeconds()
        {
            if (!Application.isPlaying) return 0d;
            return (DateTime.UtcNow - new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        private void Tick()
        {
            double secs = ClockSeconds();
            double dayLen = dayLengthMinutes * 60d;
            double days = secs / dayLen + clockOffset;
            bool fixedT = useFixedTime || !Application.isPlaying;
            TimeOfDay = fixedT ? fixedTimeOfDay : (float)(days - Math.Floor(days));
            double dayIndex = fixedT ? 0d : Math.Floor(days);

            // ---- sun + moon directions: a tilted arc rising at sunriseHeading
            float ang = (TimeOfDay - 0.25f) * Mathf.PI * 2f;            // 0 at sunrise, pi/2 at noon
            var arc = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f);   // +x = east (sunrise), +y = up
            var orient = Quaternion.Euler(0f, sunriseHeading - 90f, 0f) * Quaternion.Euler(pathTilt, 0f, 0f);
            SunDirection = (orient * arc).normalized;
            var moonArc = new Vector3(-Mathf.Cos(ang), -Mathf.Sin(ang), 0.18f);
            MoonDirection = (orient * moonArc).normalized;

            // ---- palette
            if (keyPhases == null) keyPhases = new[] { night, night, dawn, sunrise, day, day, sunset, dusk, night, night };
            int k = 0;
            while (k < keyTimes.Length - 2 && TimeOfDay > keyTimes[k + 1]) k++;
            float t = Mathf.InverseLerp(keyTimes[k], keyTimes[k + 1], TimeOfDay);
            SkyPhase.Lerp(keyPhases[k], keyPhases[k + 1], Mathf.SmoothStep(0f, 1f, t), current);

            // ---- amounts
            float sunH = SunDirection.y;
            float starVis = Mathf.Clamp01(Mathf.InverseLerp(0.02f, -0.22f, sunH));
            float moonVis = Mathf.Clamp01(Mathf.InverseLerp(0.25f, -0.05f, sunH)) * Mathf.Clamp01(MoonDirection.y * 8f + 0.5f);
            double phaseDays = fixedT ? 0.5d * moonCycleDays : days;
            float moonPhase = (float)((phaseDays / moonCycleDays) - Math.Floor(phaseDays / moonCycleDays));
            float cover = Mathf.Clamp01(cloudCoverage + cloudVariation * Mathf.Sin((float)((secs / 1800d) % (Math.PI * 2d))));
            Vector2 offA = Wrap(windA, secs), offB = Wrap(windB, secs);

            Shader.SetGlobalVector(SunDirId, SunDirection);
            Shader.SetGlobalVector(MoonDirId, MoonDirection);
            Shader.SetGlobalColor(ZenithId, current.zenith);
            Shader.SetGlobalColor(HorizonId, current.horizon);
            Shader.SetGlobalColor(GroundId, current.ground);
            Shader.SetGlobalColor(SunColorId, current.sunColor);
            Shader.SetGlobalColor(HaloId, current.halo);
            Shader.SetGlobalColor(CloudLitId, current.cloudLit);
            Shader.SetGlobalColor(CloudShadowId, current.cloudShadow);
            Shader.SetGlobalVector(ParamsId, new Vector4(starVis, cover, moonPhase, moonVis));
            Shader.SetGlobalVector(OffsetsId, new Vector4(offA.x, offA.y, offB.x, offB.y));
            Shader.SetGlobalFloat(TimeId, (float)(secs % 3600d));

            // ---- the light: sun by day, moon by night (fades out around the hand-over just below the horizon)
            if (sunLight != null && Application.isPlaying)
            {
                bool moonLit = SunElevation < -6f;
                var toLight = moonLit ? MoonDirection : SunDirection;
                if (toLight.y < 0.02f) toLight = new Vector3(toLight.x, 0.02f, toLight.z).normalized; // never light from below
                sunLight.transform.rotation = Quaternion.LookRotation(-toLight, Vector3.up);
                float handOver = Mathf.Clamp01(Mathf.Abs(SunElevation + 6f) / 5f);
                sunLight.color = current.lightColor;
                sunLight.intensity = current.lightIntensity * handOver;
            }

            // ---- light shafts: only while the sun is up, warmer when it's low
            if (beamMaterial != null)
            {
                float daylight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.02f, 0.2f, SunDirection.y));
                var c = Color.Lerp(beamBase, current.sunColor, 0.5f);
                c.a = beamBase.a * daylight;
                beamMaterial.SetColor(BaseColorId, c);
                bool show = daylight > 0.01f;
                foreach (var r in sunbeams) if (r != null && r.enabled != show) r.enabled = show;
            }
        }

        private static Vector2 Wrap(Vector2 wind, double secs) =>
            new Vector2((float)((wind.x * secs) % 1d), (float)((wind.y * secs) % 1d));

        /// <summary>Applied by <see cref="OverworldAtmosphere"/> every frame you're outdoors: sky, ambient, fog, sun.</summary>
        public void ApplyOutdoorEnvironment(Light overworldSun)
        {
            if (skyMaterial != null && RenderSettings.skybox != skyMaterial) RenderSettings.skybox = skyMaterial;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = current.ambientSky;
            RenderSettings.ambientEquatorColor = current.ambientEquator;
            RenderSettings.ambientGroundColor = current.ambientGround;
            RenderSettings.fogColor = FogColor;
            var l = sunLight != null ? sunLight : overworldSun;
            if (l != null) RenderSettings.sun = l;
        }

        /// <summary>Re-renders the sky-only reflection probes (time-sliced by the probes themselves) as the sun moves.</summary>
        private void RefreshProbes()
        {
            if (skyProbes == null || skyProbes.Length == 0) return;
            bool due = Time.unscaledTime - lastProbeTime > probeRefreshSeconds || Vector3.Angle(lastProbeSun, SunDirection) > 2f;
            if (!due) return;
            var atm = OverworldAtmosphere.Instance;
            if (atm != null && !atm.InOverworld && lastProbeTime > 0f) return; // underground: nobody sees them
            foreach (var p in skyProbes) if (p != null && p.isActiveAndEnabled) p.RenderProbe();
            lastProbeTime = Time.unscaledTime;
            lastProbeSun = SunDirection;
        }
    }
}
