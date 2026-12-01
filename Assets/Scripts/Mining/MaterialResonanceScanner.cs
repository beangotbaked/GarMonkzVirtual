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

        private HeadlampController headlamp;
        private Color baseBeamColor;
        private float nextScanTime;

        // scan range scales by headlamp level
        private static readonly float[] RangeByLevel = { 12f, 16f, 22f };

        private void Start()
        {
            headlamp = GetComponent<HeadlampController>();
            baseBeamColor = headlamp.SpotLight != null ? headlamp.SpotLight.color : Color.white;
        }

        private void Update()
        {
            UpdateBeamTint();

            if (Time.time < nextScanTime) return;
            nextScanTime = Time.time + scanIntervalSeconds;
            Scan();
        }

        // ---- beam tint ----

        private void UpdateBeamTint()
        {
            if (headlamp == null || headlamp.SpotLight == null) return;
            var skin = ForgedGearSave.ActiveHeadlampSkin;
            Color targetColor = skin == ForgedGearSave.ForgeMaterial.None
                ? baseBeamColor
                : Color.Lerp(baseBeamColor, ForgedGearSave.MaterialColor(skin), 0.6f);
            headlamp.SpotLight.color = Color.Lerp(headlamp.SpotLight.color, targetColor, Time.deltaTime * 3f);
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

            var nodes = FindObjectsByType<OreNode>(FindObjectsSortMode.None);
            foreach (var node in nodes)
            {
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
