namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// Glow lighting for the dark caves (one in the scene):
    /// - a light budget: only the <see cref="maxActiveGlowLights"/> crystal/ore glow lights nearest the player's head are
    ///   on (they fade in/out), so dozens of crystal clusters can each own a small point light at the cost of a few;
    /// - pooled, light-casting particle effects: mining sparks on every landed pickaxe hit and a bigger shatter burst
    ///   when an ore node breaks. Their particles carry tiny point lights (Particle System Lights module), so the sparks
    ///   briefly light up the rock around them as they fly off.
    /// </summary>
    public class CaveGlowFX : MonoBehaviour
    {
        public static CaveGlowFX Instance { get; private set; }

        [Header("Crystal glow light budget")]
        [SerializeField] private int maxActiveGlowLights = 12;
        [SerializeField] private float glowLightRadius = 15f;
        [SerializeField] private float budgetInterval = 0.25f;

        [Header("Light-casting particles")]
        [Tooltip("Small point-light prefab used by the particle Lights module.")]
        [SerializeField] private Light particleLightPrefab;
        [SerializeField] private Material sparkMaterial;
        [SerializeField] private int maxSparkLights = 4;

        private static readonly List<CrystalGlowLight> glows = new List<CrystalGlowLight>();
        private readonly List<CrystalGlowLight> sorted = new List<CrystalGlowLight>();
        private ParticleSystem sparks;
        private Light flash;
        private float flashLevel, flashRange;
        private float nextBudget;
        private Transform head;

        private static readonly Color[] RawColors =
        {
            new Color(1f, 0.72f, 0.4f),   // Ore - warm sparks
            new Color(0.35f, 0.9f, 1f),   // Glowing Crystal
            new Color(0.25f, 1f, 0.5f),   // Emerald
            new Color(1f, 0.35f, 0.15f),  // Ruby Magma Core
            new Color(0.7f, 0.3f, 1f),    // Void Obsidian
            new Color(1f, 0.95f, 0.85f),  // Prismatic Star Core
            new Color(1f, 0.82f, 0.3f),   // Golden Shard
            new Color(0.95f, 0.45f, 1f),  // Rift Core
        };

        public static Color ColorFor(ChunkType type) => RawColors[Mathf.Clamp((int)ChunkInfo.Raw(type), 0, RawColors.Length - 1)];
        public static int ActiveGlowLights { get; private set; }
        public static int RegisteredGlowLights => glows.Count;

        internal static void Register(CrystalGlowLight g) { if (!glows.Contains(g)) glows.Add(g); }
        internal static void Unregister(CrystalGlowLight g) => glows.Remove(g);

        private void Awake()
        {
            Instance = this;
            BuildSparks();
            var fg = new GameObject("Burst Flash Light");
            fg.transform.SetParent(transform, false);
            flash = fg.AddComponent<Light>();
            flash.type = LightType.Point; flash.shadows = LightShadows.None; flash.enabled = false;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void BuildSparks()
        {
            var g = new GameObject("Mining Sparks");
            g.transform.SetParent(transform, false);
            sparks = g.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main;
            main.loop = false; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            main.startSpeed = 0f; main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.04f);
            main.gravityModifier = 0.9f; main.maxParticles = 300;
            var em = sparks.emission; em.enabled = false;
            var sh = sparks.shape; sh.enabled = false;
            var col = sparks.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var r = sparks.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = sparkMaterial;
            r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.04f; r.lengthScale = 1.5f;
            if (particleLightPrefab != null)
            {
                var lights = sparks.lights;
                lights.enabled = true; lights.light = particleLightPrefab;
                lights.ratio = 0.25f; lights.maxLights = maxSparkLights;
                lights.useParticleColor = true; lights.sizeAffectsRange = false; lights.alphaAffectsIntensity = true;
                lights.rangeMultiplier = 1.2f; lights.intensityMultiplier = 1.6f;
            }
        }

        /// <summary>Mining sparks at a pickaxe hit.</summary>
        public static void Sparks(Vector3 position, Color color, int count = 12) => Instance?.Emit(position, color, count, 1.2f, 2.6f, 0f);

        /// <summary>A bigger shatter burst (ore node broken, geode shattered) with a short light flash.</summary>
        public static void Burst(Vector3 position, Color color, int count = 40, float flashRange = 4f) => Instance?.Emit(position, color, count, 2f, 5f, flashRange);

        private void Emit(Vector3 position, Color color, int count, float minSpeed, float maxSpeed, float flashRange)
        {
            if (sparks == null) return;
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                p.position = position + Random.insideUnitSphere * 0.03f;
                p.velocity = (Random.onUnitSphere + Vector3.up * 0.6f).normalized * Random.Range(minSpeed, maxSpeed);
                p.startColor = Color.Lerp(color, Color.white, Random.Range(0f, 0.35f));
                sparks.Emit(p, 1);
            }
            if (flashRange > 0f)
            {
                flash.transform.position = position;
                flash.color = color;
                flashLevel = 1f; this.flashRange = flashRange;
            }
        }

        private void Update()
        {
            if (flashLevel > 0f)
            {
                flashLevel = Mathf.MoveTowards(flashLevel, 0f, Time.deltaTime * 2.2f);
                flash.enabled = flashLevel > 0.01f;
                flash.intensity = 3f * flashLevel; flash.range = flashRange;
            }

            if (Time.time < nextBudget) return;
            nextBudget = Time.time + budgetInterval;
            if (head == null)
            {
                var p = GorillaLocomotion.Player.Instance;
                if (p == null) return;
                head = p.headCollider.transform;
            }
            var hp = head.position;
            sorted.Clear();
            foreach (var g in glows) if (g != null) { g.SortKey = (g.transform.position - hp).sqrMagnitude / Mathf.Max(0.1f, g.Priority); sorted.Add(g); }
            sorted.Sort((a, b) => a.SortKey.CompareTo(b.SortKey));
            float r2 = glowLightRadius * glowLightRadius;
            int on = 0;
            foreach (var g in sorted)
            {
                bool want = on < maxActiveGlowLights && g.SortKey * Mathf.Max(0.1f, g.Priority) <= r2 && g.WantsLight;
                g.SetBudgetOn(want);
                if (want) on++;
            }
            ActiveGlowLights = on;
        }
    }
}
