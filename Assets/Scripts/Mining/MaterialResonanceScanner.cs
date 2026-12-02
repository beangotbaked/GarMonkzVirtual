namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using GarMonkz.Shop;
    using UnityEngine;

    /// <summary>
    /// Passive scanner on the same GameObject as HeadlampController.
    /// When the player wears a material-forged headlamp and is near a matching unbroken ore node,
    /// it pulses the node's renderers with HighlightGlow and tints the headlamp spotlight.
    /// </summary>
    [RequireComponent(typeof(HeadlampController))]
    public class MaterialResonanceScanner : MonoBehaviour
    {
        [SerializeField] private Material glowMaterial;
        [SerializeField] private float scanIntervalSeconds = 2f;
        [SerializeField] private float pulseSeconds = 1.8f;

        [Tooltip("Quest polish: the beam-tint lerp runs this often instead of every frame (0 = every frame).")]
        [SerializeField, Min(0f)] private float beamTintIntervalSeconds = 0.15f;
        [Tooltip("Quest polish: refresh the cached OreNode list this often instead of walking the scene every scan.")]
        [SerializeField, Min(0f)] private float nodeCacheIntervalSeconds = 10f;

        private HeadlampController headlamp;
        private Color baseBeamColor;
        private float nextScanTime;
        private float nextBeamTintTime;
        private float nextCacheRefreshTime;
        private OreNode[] cachedNodes;

        // scan range scales by headlamp level
        private static readonly float[] RangeByLevel = { 12f, 16f, 22f };

        private void Start()
        {
            headlamp = GetComponent<HeadlampController>();
            baseBeamColor = headlamp.SpotLight != null ? headlamp.SpotLight.color : Color.white;
            // Dim the cache on node breaks / rebuilds so scans never highlight a destroyed node.
            OreNode.NodeBroken += OnAnyNodeBroken;
        }

        private void OnDestroy()
        {
            OreNode.NodeBroken -= OnAnyNodeBroken;
        }

        private void OnAnyNodeBroken(OreNode node, Vector3 position)
        {
            // Force a refresh on the next scan so freshly-respawned nodes get rediscovered.
            nextCacheRefreshTime = 0f;
        }

        private void Update()
        {
            // Beam tint lerp is cheap but can run at a throttled cadence on Quest. The eye does not
            // notice the lower cadence; the Lerp uses the elapsed delta so the rate matches.
            if (beamTintIntervalSeconds <= 0f || Time.time >= nextBeamTintTime)
            {
                float stepDt = Mathf.Max(Time.deltaTime, beamTintIntervalSeconds);
                nextBeamTintTime = Time.time + beamTintIntervalSeconds;
                UpdateBeamTint(stepDt);
            }

            if (Time.time < nextScanTime) return;
            nextScanTime = Time.time + scanIntervalSeconds;
            Scan();
        }

        // ---- beam tint ----

        private void UpdateBeamTint(float dt)
        {
            if (headlamp == null || headlamp.SpotLight == null) return;
            var skin = ForgedGearSave.ActiveHeadlampSkin;
            Color targetColor = skin == ForgedGearSave.ForgeMaterial.None
                ? baseBeamColor
                : Color.Lerp(baseBeamColor, ForgedGearSave.MaterialColor(skin), 0.6f);
            headlamp.SpotLight.color = Color.Lerp(headlamp.SpotLight.color, targetColor, dt * 3f);
        }

        // ---- scan ----

        private void Scan()
        {
            var skin = ForgedGearSave.ActiveHeadlampSkin;
            if (skin == ForgedGearSave.ForgeMaterial.None) return;

            ChunkType targetType = ForgedGearSave.OreType(skin);
            Color glowColor      = ForgedGearSave.MaterialColor(skin);
            float range          = RangeByLevel[Mathf.Clamp((headlamp != null ? headlamp.Level : 1) - 1, 0, RangeByLevel.Length - 1)];

            var origin = headlamp != null ? headlamp.transform.position : transform.position;

            // ensure a glow material is available
            if (glowMaterial == null)
            {
                var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                glowMaterial = new Material(sh) { name = "ResonanceGlow" };
            }

            // Cached node list: FindObjectsByType is a flat-scene scan that costs a lot in deep
            // caves (hundreds of nodes). Refresh only every nodeCacheIntervalSeconds, or sooner
            // when a node breaks (invalidated by OnAnyNodeBroken above).
            if (cachedNodes == null || Time.time >= nextCacheRefreshTime)
            {
                cachedNodes = FindObjectsByType<OreNode>(FindObjectsSortMode.None);
                nextCacheRefreshTime = Time.time + nodeCacheIntervalSeconds;
            }

            foreach (var node in cachedNodes)
            {
                if (node == null) continue;
                if (node.IsBroken) continue;
                if (node.DropType != targetType) continue;
                float dist = Vector3.Distance(origin, node.transform.position);
                if (dist > range) continue;

                float delay = dist / range * 0.3f; // stagger pings by distance
                HighlightGlow.Highlight(node.GetComponentsInChildren<Renderer>(), glowMaterial, glowColor, pulseSeconds, delay);
            }
        }
    }
}
