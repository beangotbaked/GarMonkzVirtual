namespace GarMonkz.Shop
{
    using System;
    using GarMonkz.Mining;
    using UnityEngine;
    using UnityEngine.Rendering;

    /// <summary>
    /// Lives on the Gorilla Rig's head (Main Camera). Two jobs:
    /// 1. Upgradeable Headlamp (Levels 1-3, saved in PlayerPrefs, bought from the TechShopPanel): a Spot Light on the
    ///    head whose beam distance, width and brightness grow with each level. Level 0 = not owned (lamp off).
    /// 2. Progressive cave darkness: each zone has a lighting profile (ambient, fog, how much its own glow lights are
    ///    dimmed). Zones 3-6 get darker and moodier the deeper you go; the profile blends smoothly as the head moves
    ///    between zones. Emissive crystals are unaffected by ambient/light dimming, so they pop against the dark.
    /// </summary>
    public class HeadlampController : MonoBehaviour
    {
        public const int MaxLevel = 3;
        private const string KeyLevel = "GarMonkz.HeadlampLevel";   // level worn on the head
        private const string KeyOwned = "GarMonkz.HeadlampOwned";   // highest level bought

        [Serializable]
        public class LevelStats
        {
            public int cost = 60;
            [Tooltip("Beam distance (m).")] public float range = 10f;
            [Tooltip("Beam width (spot angle, degrees).")] public float spotAngle = 45f;
            public float intensity = 6f;
        }

        [Serializable]
        public class ZoneLighting
        {
            public string name = "Zone";
            [Tooltip("Head inside these bounds = this zone. Tunnels between zones keep the last zone's profile.")]
            public Bounds bounds;
            [Tooltip("Optional: realtime lights under this object are scaled by the light/range multipliers below.")]
            public Transform lightsRoot;
            public Color ambient = new Color(0.2f, 0.16f, 0.12f);
            public Color fogColor = Color.black;
            [Tooltip("Exponential-squared fog density (0 = no fog).")]
            public float fogDensity;
            [Range(0f, 1f)] public float lightIntensityScale = 1f;
            [Range(0f, 1f)] public float lightRangeScale = 1f;
        }

        public static HeadlampController Instance { get; private set; }

        /// <summary>Raised when the headlamp level changes (purchase / reset).</summary>
        public event Action Changed;

        [Header("Headlamp")]
        [SerializeField] private Light spotLight;
        [SerializeField] private Color beamColor = new Color(1f, 0.94f, 0.82f);
        [SerializeField] private LevelStats[] levels =
        {
            new LevelStats { cost = 60, range = 10f, spotAngle = 42f, intensity = 6f },
            new LevelStats { cost = 220, range = 15f, spotAngle = 58f, intensity = 12f },
            new LevelStats { cost = 650, range = 22f, spotAngle = 74f, intensity = 22f },
        };
        [Tooltip("Seconds for the flicker-on when the lamp is equipped or upgraded.")]
        [SerializeField] private float powerOnSeconds = 0.7f;

        [Header("Cave darkness")]
        [Tooltip("Profile used before the head has entered any zone (also the Hub / Zones 1-2 look).")]
        [SerializeField] private ZoneLighting surface = new ZoneLighting { name = "Surface" };
        [SerializeField] private ZoneLighting[] zones = Array.Empty<ZoneLighting>();
        [Tooltip("How fast lighting blends toward the current zone (per second).")]
        [SerializeField] private float blendSpeed = 0.8f;

        private float powerOn = 1f;
        private int current = -1;           // -1 = surface profile
        private float blend = 1f;
        private Color fromAmbient, fromFog;
        private float fromDensity;
        private Light[][] zoneLights;
        private float[][] baseIntensity, baseRange;
        private float[] zoneLightScale;      // current blended scale per zone

        /// <summary>Level of the lamp worn on the head (0 = none, lamp off).</summary>
        public int Level { get; private set; }
        /// <summary>Highest level bought. A bought lamp drops out of the dispenser and must be held to the head to wear.</summary>
        public int OwnedLevel { get; private set; }
        public bool IsOwned => Level > 0;
        public bool CanUpgrade => OwnedLevel < MaxLevel;
        public Light SpotLight => spotLight;
        public int CurrentZoneIndex => current;
        /// <summary>Current (blended) zone lighting. CaveEventManager uses these as the base for its rift storm tint.</summary>
        public Color ZoneAmbient { get; private set; }
        public Color ZoneFogColor { get; private set; }
        public float ZoneFogDensity { get; private set; }
        public string CurrentZoneName => current < 0 ? surface.name : zones[current].name;

        public LevelStats StatsFor(int level) => levels[Mathf.Clamp(level - 1, 0, levels.Length - 1)];
        public int CostForLevel(int level) => level >= 1 && level <= levels.Length ? levels[level - 1].cost : 0;

        private void Awake()
        {
            Instance = this;
            Level = Mathf.Clamp(PlayerPrefs.GetInt(KeyLevel, 0), 0, MaxLevel);
            OwnedLevel = Mathf.Clamp(Mathf.Max(PlayerPrefs.GetInt(KeyOwned, 0), Level), 0, MaxLevel);
            ApplyBeam(true);
            if (GetComponent<MaterialResonanceScanner>() == null) gameObject.AddComponent<MaterialResonanceScanner>();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            CacheZoneLights();
            ApplyProfileInstant(surface);
        }

        // ---------------- headlamp ----------------

        /// <summary>Buys the given level (must be the next one). Ownership only - the physical lamp is dispensed.</summary>
        public bool TryPurchase(int level, PlayerEconomyManager economy)
        {
            if (economy == null || level != OwnedLevel + 1 || level > MaxLevel) return false;
            if (!economy.TrySpend(CostForLevel(level))) return false;
            OwnedLevel = level;
            PlayerPrefs.SetInt(KeyOwned, OwnedLevel);
            PlayerPrefs.Save();
            Changed?.Invoke();
            return true;
        }

        /// <summary>Wears an owned lamp (its physical item was held to the head). Returns the previously worn level.</summary>
        public bool TryWear(int level, out int previousLevel)
        {
            previousLevel = Level;
            if (level < 1 || level > OwnedLevel || level == Level) return false;
            SetLevel(level);
            return true;
        }

        public void SetLevel(int level)
        {
            Level = Mathf.Clamp(level, 0, MaxLevel);
            OwnedLevel = Mathf.Max(OwnedLevel, Level);
            PlayerPrefs.SetInt(KeyLevel, Level);
            PlayerPrefs.SetInt(KeyOwned, OwnedLevel);
            PlayerPrefs.Save();
            powerOn = 0f;
            ApplyBeam(false);
            Changed?.Invoke();
        }

        [ContextMenu("Reset Headlamp")]
        public void ResetHeadlamp() { OwnedLevel = 0; SetLevel(0); }

        private void ApplyBeam(bool instant)
        {
            if (spotLight == null) return;
            spotLight.type = LightType.Spot;
            spotLight.enabled = IsOwned;
            if (!IsOwned) return;
            var s = StatsFor(Level);
            spotLight.color = beamColor;
            spotLight.range = s.range;
            spotLight.spotAngle = s.spotAngle;
            spotLight.innerSpotAngle = s.spotAngle * 0.55f;
            spotLight.intensity = instant ? s.intensity : 0f;
            if (instant) powerOn = 1f;
        }

        private void Update()
        {
            if (spotLight != null && IsOwned && powerOn < 1f)
            {
                powerOn = Mathf.Min(1f, powerOn + Time.deltaTime / Mathf.Max(0.01f, powerOnSeconds));
                // quick flicker in the first 40%, then a smooth ramp to full
                float flicker = powerOn < 0.4f ? (Mathf.PerlinNoise(Time.time * 40f, 0f) > 0.45f ? 0.8f : 0.1f) : Mathf.SmoothStep(0.6f, 1f, (powerOn - 0.4f) / 0.6f);
                spotLight.intensity = StatsFor(Level).intensity * flicker;
            }
            UpdateZones();
        }

        // ---------------- cave darkness ----------------

        private void CacheZoneLights()
        {
            zoneLights = new Light[zones.Length][];
            baseIntensity = new float[zones.Length][];
            baseRange = new float[zones.Length][];
            zoneLightScale = new float[zones.Length];
            for (int z = 0; z < zones.Length; z++)
            {
                var root = zones[z].lightsRoot;
                var lights = root != null ? root.GetComponentsInChildren<Light>(true) : Array.Empty<Light>();
                lights = Array.FindAll(lights, l => l != spotLight);
                zoneLights[z] = lights;
                baseIntensity[z] = Array.ConvertAll(lights, l => l.intensity);
                baseRange[z] = Array.ConvertAll(lights, l => l.range);
                zoneLightScale[z] = 1f;
                // Each zone's own glow lights always use that zone's darkness, whether or not you're inside it,
                // so looking down a tunnel into a deeper zone already shows it dark.
                SetZoneLightScale(z, 1f);
            }
        }

        private void SetZoneLightScale(int z, float k)
        {
            zoneLightScale[z] = k;
            var zl = zones[z];
            for (int i = 0; i < zoneLights[z].Length; i++)
            {
                var l = zoneLights[z][i];
                if (l == null) continue;
                l.intensity = baseIntensity[z][i] * Mathf.Lerp(1f, zl.lightIntensityScale, k);
                l.range = baseRange[z][i] * Mathf.Lerp(1f, zl.lightRangeScale, k);
            }
        }

        private void UpdateZones()
        {
            var head = transform.position;
            int found = current;
            for (int z = zones.Length - 1; z >= 0; z--)
            {
                if (zones[z].bounds.Contains(head)) { found = z; break; }
            }

            if (found != current)
            {
                fromAmbient = ZoneAmbient;
                fromFog = ZoneFogColor;
                fromDensity = ZoneFogDensity;
                current = found;
                blend = 0f;
            }

            if (blend < 1f)
            {
                blend = Mathf.Min(1f, blend + Time.deltaTime * blendSpeed);
                var target = current < 0 ? surface : zones[current];
                float k = Mathf.SmoothStep(0f, 1f, blend);
                ZoneAmbient = Color.Lerp(fromAmbient, target.ambient, k);
                ZoneFogColor = Color.Lerp(fromFog, target.fogColor, k);
                ZoneFogDensity = Mathf.Lerp(fromDensity, target.fogDensity, k);
                if (GarMonkz.Events.CaveEventManager.Instance == null) WriteRenderSettings(); // otherwise it applies them (+ rift tint)
            }
        }

        private void ApplyProfileInstant(ZoneLighting p)
        {
            ZoneAmbient = p.ambient;
            ZoneFogColor = p.fogColor;
            ZoneFogDensity = p.fogDensity;
            current = -1;
            blend = 1f;
            WriteRenderSettings();
        }

        private void WriteRenderSettings()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            SetAmbient(ZoneAmbient);
            RenderSettings.fogColor = ZoneFogColor;
            RenderSettings.fogDensity = ZoneFogDensity;
        }

        private static void SetAmbient(Color c)
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = c;
            var sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight(c);
            RenderSettings.ambientProbe = sh;
        }
    }
}
