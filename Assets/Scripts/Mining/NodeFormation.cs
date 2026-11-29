namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// The look of a mineable node: an infused rock base (cradle / matrix) that always stays, plus the parts that break
    /// off (crystal spires, glowing core, ore chunks, veins), a zone-colored point light with a gentle shimmer and a few
    /// drifting sparkles. Driven by <see cref="OreNode"/>:
    /// - broken: break-off parts, light and sparkles go out instantly; the base darkens and shows cracked stubs.
    /// - respawned: stubs disappear, the parts grow back and the light fades in smoothly.
    /// </summary>
    public class NodeFormation : MonoBehaviour
    {
        [Tooltip("Spires / core / ore chunks / veins: gone while broken, grow back on respawn.")]
        [SerializeField] private Transform[] breakParts = new Transform[0];
        [Tooltip("The rock cradle / matrix: stays when broken, but darkens.")]
        [SerializeField] private Renderer[] baseRenderers = new Renderer[0];
        [Tooltip("Cracked stubs shown only while broken.")]
        [SerializeField] private GameObject brokenStubs;

        [Header("Glow")]
        [SerializeField] private Light glowLight;
        [SerializeField] private float lightIntensity = 1.4f;
        [Tooltip("Light range at node scale 1 (scaled with the node).")]
        [SerializeField] private float lightRange = 3.2f;
        [SerializeField, Range(0f, 0.6f)] private float shimmer = 0.2f;
        [SerializeField] private float shimmerSpeed = 1.6f;
        [SerializeField] private ParticleSystem sparkles;

        [Header("Break / respawn")]
        [SerializeField] private float regrowSeconds = 0.9f;
        [SerializeField, Range(0f, 1f)] private float brokenBrightness = 0.38f;

        private Vector3[] partScales;
        private Color[] baseColors;
        private MaterialPropertyBlock block;
        private float grow01 = 1f;
        private float phase;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public bool IsBroken { get; private set; }
        public Light GlowLight => glowLight;
        public float Grow01 => grow01;

        private void Awake()
        {
            partScales = new Vector3[breakParts.Length];
            for (int i = 0; i < breakParts.Length; i++) if (breakParts[i] != null) partScales[i] = breakParts[i].localScale;
            baseColors = new Color[baseRenderers.Length];
            for (int i = 0; i < baseRenderers.Length; i++)
                if (baseRenderers[i] != null && baseRenderers[i].sharedMaterial != null && baseRenderers[i].sharedMaterial.HasProperty(BaseColorId))
                    baseColors[i] = baseRenderers[i].sharedMaterial.GetColor(BaseColorId);
            block = new MaterialPropertyBlock();
            phase = Random.value * 10f;
            if (glowLight != null)
            {
                glowLight.range = lightRange * Mathf.Clamp(transform.lossyScale.x, 0.5f, 2.5f);
                glowLight.shadows = LightShadows.None;
            }
            if (brokenStubs != null) brokenStubs.SetActive(false);
        }

        /// <summary>Node broke: crystals / ore gone, light + sparkles off at once, dark cracked base left behind.</summary>
        public void Break()
        {
            IsBroken = true;
            grow01 = 0f;
            foreach (var p in breakParts) if (p != null) p.gameObject.SetActive(false);
            if (glowLight != null) { glowLight.enabled = false; glowLight.intensity = 0f; }
            if (sparkles != null) sparkles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (brokenStubs != null) brokenStubs.SetActive(true);
            for (int i = 0; i < baseRenderers.Length; i++)
            {
                var r = baseRenderers[i]; if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor(BaseColorId, baseColors[i] * brokenBrightness);
                r.SetPropertyBlock(block);
            }
        }

        /// <summary>Node respawned: the parts grow back and the light fades in.</summary>
        public void Restore()
        {
            IsBroken = false;
            grow01 = 0f;
            if (brokenStubs != null) brokenStubs.SetActive(false);
            foreach (var r in baseRenderers) if (r != null) r.SetPropertyBlock(null);
            for (int i = 0; i < breakParts.Length; i++)
                if (breakParts[i] != null) { breakParts[i].gameObject.SetActive(true); breakParts[i].localScale = partScales[i] * 0.05f; }
            if (glowLight != null) glowLight.enabled = true;
            if (sparkles != null) sparkles.Play();
        }

        private void Update()
        {
            if (IsBroken) return;
            if (grow01 < 1f)
            {
                grow01 = Mathf.Min(1f, grow01 + Time.deltaTime / Mathf.Max(0.05f, regrowSeconds));
                float k = Mathf.SmoothStep(0f, 1f, grow01);
                for (int i = 0; i < breakParts.Length; i++) if (breakParts[i] != null) breakParts[i].localScale = partScales[i] * Mathf.Max(0.05f, k);
            }
            if (glowLight != null)
            {
                float t = Time.time * shimmerSpeed + phase;
                float wave = 1f - shimmer * 0.5f + shimmer * 0.5f * (Mathf.Sin(t) * 0.7f + Mathf.Sin(t * 2.3f + 1.7f) * 0.3f);
                glowLight.intensity = lightIntensity * wave * Mathf.SmoothStep(0f, 1f, grow01);
            }
        }
    }
}
