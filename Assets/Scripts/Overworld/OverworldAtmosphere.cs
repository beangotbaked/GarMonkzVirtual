namespace GarMonkz.Overworld
{
    using UnityEngine;
    using UnityEngine.Rendering;

    /// <summary>
    /// Switches the view between the dark caves and the open-sky Overworld: while the local player's head is inside
    /// <see cref="region"/> the camera draws the skybox, ambient light/fog brighten and the overworld sun turns on.
    /// Leaving restores the cave settings captured at startup, so the caves look exactly as before.
    /// With a <see cref="DayNightCycle"/> in the scene, the outdoor sky, ambient (sky / equator / ground) light, fog color
    /// and sun come from the current time of day instead of the fixed colors below.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public class OverworldAtmosphere : MonoBehaviour
    {
        [SerializeField] private Bounds region = new Bounds(new Vector3(-400f, 60f, -400f), new Vector3(700f, 120f, 700f));
        [Tooltip("Other outdoor areas that get the same sky lighting (e.g. the Cosmetics Outpost).")]
        [SerializeField] private Bounds[] extraRegions = new Bounds[0];
        [SerializeField] private Light sun;
        [SerializeField] private Color ambient = new Color(0.55f, 0.6f, 0.68f);
        [SerializeField] private Color fogColor = new Color(0.62f, 0.76f, 0.88f);
        [SerializeField] private float fogDensity = 0.0028f;
        [SerializeField] private Color skyTint = new Color(0.45f, 0.62f, 0.85f);

        private bool inOverworld;
        private bool captured;
        private Camera cam;
        private CameraClearFlags caveClear;
        private Color caveBg, caveAmbient, caveFogColor;
        private AmbientMode caveAmbientMode;
        private bool caveFog;
        private FogMode caveFogMode;
        private float caveFogDensity;
        private Light caveSun;

        public bool InOverworld => inOverworld;
        public static OverworldAtmosphere Instance { get; private set; }

        private void Awake() => Instance = this;

        private void Start()
        {
            if (sun != null) sun.enabled = false;
            Capture();
            Apply(Inside());
        }

        private void Capture()
        {
            var p = GorillaLocomotion.Player.Instance;
            if (p != null) cam = p.headCollider.GetComponentInParent<Camera>();
            if (cam == null) cam = p != null ? p.GetComponentInChildren<Camera>() : Camera.main;
            if (cam != null) { caveClear = cam.clearFlags; caveBg = cam.backgroundColor; }
            caveAmbientMode = RenderSettings.ambientMode; caveAmbient = RenderSettings.ambientLight;
            caveFog = RenderSettings.fog; caveFogMode = RenderSettings.fogMode; caveFogColor = RenderSettings.fogColor; caveFogDensity = RenderSettings.fogDensity;
            caveSun = RenderSettings.sun;
            captured = true;
            inOverworld = !Inside(); // force the first Apply
        }

        private bool Inside()
        {
            var p = GorillaLocomotion.Player.Instance;
            if (p == null) return false;
            var h = p.headCollider.transform.position;
            if (region.Contains(h)) return true;
            if (extraRegions != null) foreach (var r in extraRegions) if (r.Contains(h)) return true;
            return false;
        }

        private void LateUpdate()
        {
            if (!captured) return;
            bool inside = Inside();
            // Cave lighting scripts (CaveEventManager, HeadlampController) rewrite fog/ambient every Update,
            // so while up here the overworld values are re-asserted each frame after them.
            if (inside != inOverworld || inside) Apply(inside);
        }

        private void Apply(bool overworld)
        {
            inOverworld = overworld;
            if (overworld)
            {
                if (cam != null) { cam.clearFlags = CameraClearFlags.Skybox; cam.backgroundColor = skyTint; }
                RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = ambient;
                RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogColor = fogColor; RenderSettings.fogDensity = fogDensity;
                if (sun != null) { sun.enabled = true; RenderSettings.sun = sun; }
                var cycle = DayNightCycle.Instance;
                if (cycle != null && cycle.isActiveAndEnabled) cycle.ApplyOutdoorEnvironment(sun); // time-of-day sky, ambient, fog
            }
            else
            {
                if (cam != null) { cam.clearFlags = caveClear; cam.backgroundColor = caveBg; }
                RenderSettings.ambientMode = caveAmbientMode; RenderSettings.ambientLight = caveAmbient;
                RenderSettings.fog = caveFog; RenderSettings.fogMode = caveFogMode; RenderSettings.fogColor = caveFogColor; RenderSettings.fogDensity = caveFogDensity;
                if (sun != null) sun.enabled = false;
                RenderSettings.sun = caveSun;
            }
        }

        private void OnDisable()
        {
            if (captured && inOverworld) Apply(false);
        }
    }
}
