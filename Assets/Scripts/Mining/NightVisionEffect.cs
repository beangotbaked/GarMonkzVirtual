namespace GarMonkz.Mining
{
    using GarMonkz.Shop;
    using UnityEngine;

    /// <summary>
    /// Runs after CaveAtmosphereController (order 500) to amplify the ambient light and clear fog
    /// for Zones 1-5 when Night Vision Goggles are worn.
    /// Zone 6 and Kraken Caves are intentionally excluded so endgame areas stay pitch-black.
    /// </summary>
    [DefaultExecutionOrder(600)]
    public class NightVisionEffect : MonoBehaviour
    {
        public static NightVisionEffect Instance { get; private set; }

        [Header("Night-Vision overrides (Zones 1-5 only)")]
        [SerializeField] private Color nvAmbientColor = new Color(0.08f, 0.26f, 0.06f);
        [SerializeField] private float nvAmbientIntensity = 1.1f;
        [SerializeField] private float nvFogDensity = 0.0015f;

        private const string KeyActive = "GarMonkz.NightVision.Active";

        public bool IsActive { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            // Restore from last session only if the goggles are still owned.
            IsActive = NightVisionGoggles.IsOwned
                       && PlayerPrefs.GetInt(KeyActive, 0) == 1;
        }

        public void SetActive(bool on)
        {
            IsActive = on;
            PlayerPrefs.SetInt(KeyActive, on ? 1 : 0);
            PlayerPrefs.Save();
        }

        private void LateUpdate()
        {
            if (!IsActive) return;

            int zone = GetCurrentZone();
            // Only boost for underground Zones 1-5; zone 0 (surface/Kraken), zone 6 stay dark.
            if (zone < 1 || zone > 5) return;
            // Extra guard: Kraken Caves is geometrically beyond Zone 6, returning zone 0 from
            // PlayerProgress.ZoneAt — already excluded above. Static flag for belt-and-suspenders.
            if (KrakenCavesGenerator.IsInsideKrakenCaves) return;

            RenderSettings.ambientLight = nvAmbientColor * nvAmbientIntensity;
            RenderSettings.fogDensity   = nvFogDensity;
        }

        private static int GetCurrentZone()
        {
            if (PlayerProgress.Instance == null) return 0;
            var cam = Camera.main;
            if (cam == null) return 0;
            return PlayerProgress.Instance.ZoneAt(cam.transform.position);
        }
    }
}
