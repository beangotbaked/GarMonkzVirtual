namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// Layered pickaxe impact VFX (singleton, one instance in the cave scene).
    ///
    ///   Layer 1 — always:  hot yellow-orange stretched sparks (stone/generic hit feel)
    ///   Layer 2 — Ore:     ore-colour metallic flakes (billboard, shrink over life)
    ///   Layer 3 — Crystal: prismatic shards + iridescent motes (rotating, additive glow)
    ///
    /// Usage: PickaxeImpactVFX.EmitAt(hitPoint, surface, oreColor, count)
    /// Call from PickaxeMiner after a confirmed landed hit.
    /// </summary>
    public class PickaxeImpactVFX : MonoBehaviour
    {
        public static PickaxeImpactVFX Instance { get; private set; }

        [Tooltip("Stretched spark material (URP Particles/Unlit or Additive).")]
        [SerializeField] private Material sparkMaterial;

        [Tooltip("Metallic flake material for ore hits (Billboard).")]
        [SerializeField] private Material flakeMaterial;

        [Tooltip("Prismatic mote material for crystal hits (Additive/Billboard).")]
        [SerializeField] private Material moteMaterial;

        private ParticleSystem baseSparks;
        private ParticleSystem oreFlakes;
        private ParticleSystem crystalMotes;

        private void Awake()
        {
            Instance = this;
            baseSparks   = BuildBaseSparks();
            oreFlakes    = BuildOreFlakes();
            crystalMotes = BuildCrystalMotes();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // -----------------------------------------------------------------------------------------
        // Public API
        // -----------------------------------------------------------------------------------------

        public enum Surface { Stone, Ore, Crystal }

        /// <summary>
        /// Emit impact VFX at <paramref name="position"/> for the given surface type.
        /// <paramref name="oreColor"/> is the ore/crystal's visual colour (from CaveGlowFX.ColorFor).
        /// <paramref name="count"/> is the base spark count; ore/crystal layers use count/2.
        /// </summary>
        public static void EmitAt(Vector3 position, Surface surface, Color oreColor, int count = 12)
            => Instance?.Emit(position, surface, oreColor, count);

        // -----------------------------------------------------------------------------------------
        // Emit
        // -----------------------------------------------------------------------------------------

        private void Emit(Vector3 position, Surface surface, Color oreColor, int count)
        {
            // Layer 1: hot sparks — always
            ManualEmit(baseSparks, position,
                       new Color(1f, 0.72f, 0.4f), count,
                       minSpeed: 1.0f, maxSpeed: 3.4f,
                       minSize: 0.008f, maxSize: 0.025f,
                       minLife: 0.18f, maxLife: 0.56f);

            if (surface == Surface.Ore)
            {
                // Layer 2: metallic flakes in ore colour
                ManualEmit(oreFlakes, position,
                           oreColor, count / 2 + 2,
                           minSpeed: 0.6f, maxSpeed: 2.2f,
                           minSize: 0.014f, maxSize: 0.040f,
                           minLife: 0.25f, maxLife: 0.65f);
            }
            else if (surface == Surface.Crystal)
            {
                // Layer 2: prismatic shards — cycle hue from base color
                int moteCount = count / 2 + 4;
                var ep = new ParticleSystem.EmitParams();
                for (int i = 0; i < moteCount; i++)
                {
                    // rotate hue for prismatic spread
                    Color.RGBToHSV(oreColor, out float h, out float s, out float v);
                    float hShifted = Mathf.Repeat(h + (float)i / moteCount * 0.55f, 1f);
                    ep.position     = position + Random.insideUnitSphere * 0.030f;
                    ep.velocity     = (Random.onUnitSphere + Vector3.up * 0.75f).normalized
                                      * Random.Range(0.7f, 2.4f);
                    ep.startColor   = Color.HSVToRGB(hShifted, Mathf.Lerp(s, 0.9f, 0.5f), 1f);
                    ep.startSize    = Random.Range(0.012f, 0.038f);
                    ep.startLifetime= Random.Range(0.30f, 0.75f);
                    crystalMotes.Emit(ep, 1);
                }
            }
        }

        private static void ManualEmit(ParticleSystem ps, Vector3 position, Color color,
                                       int count, float minSpeed, float maxSpeed,
                                       float minSize, float maxSize,
                                       float minLife, float maxLife)
        {
            if (ps == null) return;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                ep.position     = position + Random.insideUnitSphere * 0.025f;
                ep.velocity     = (Random.onUnitSphere + Vector3.up * 0.55f).normalized
                                  * Random.Range(minSpeed, maxSpeed);
                ep.startColor   = Color.Lerp(color, Color.white, Random.Range(0f, 0.28f));
                ep.startSize    = Random.Range(minSize, maxSize);
                ep.startLifetime= Random.Range(minLife, maxLife);
                ps.Emit(ep, 1);
            }
        }

        // -----------------------------------------------------------------------------------------
        // Particle system builders
        // -----------------------------------------------------------------------------------------

        private ParticleSystem BuildBaseSparks()
        {
            var ps = MakePS("_ImpactSparks", 500);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.56f);
            main.startSize     = new ParticleSystem.MinMaxCurve(0.008f, 0.025f);
            main.gravityModifier = 1.15f;

            // alpha fade-out
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = sparkMaterial != null ? sparkMaterial : FallbackMat(false);
            r.renderMode     = ParticleSystemRenderMode.Stretch;
            r.velocityScale  = 0.055f;
            r.lengthScale    = 1.9f;
            return ps;
        }

        private ParticleSystem BuildOreFlakes()
        {
            var ps = MakePS("_OreFlakes", 250);
            var main = ps.main;
            main.startLifetime   = new ParticleSystem.MinMaxCurve(0.25f, 0.65f);
            main.startSize       = new ParticleSystem.MinMaxCurve(0.014f, 0.040f);
            main.gravityModifier = 0.75f;

            // shrink to simulate tumbling flake
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 1f), new Keyframe(0.45f, 0.65f), new Keyframe(1f, 0.08f)));

            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = flakeMaterial != null ? flakeMaterial : FallbackMat(false);
            r.renderMode     = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        private ParticleSystem BuildCrystalMotes()
        {
            var ps = MakePS("_CrystalMotes", 300);
            var main = ps.main;
            main.startLifetime   = new ParticleSystem.MinMaxCurve(0.30f, 0.75f);
            main.startSize       = new ParticleSystem.MinMaxCurve(0.012f, 0.038f);
            main.gravityModifier = 0.45f;

            // spin for prismatic shimmer
            var rot = ps.rotationOverLifetime; rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-220f, 220f);

            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.cyan, 0.5f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = moteMaterial != null ? moteMaterial : FallbackMat(true);
            r.renderMode     = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        // -----------------------------------------------------------------------------------------
        // Helpers
        // -----------------------------------------------------------------------------------------

        private ParticleSystem MakePS(string goName, int maxParticles)
        {
            var go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            var ps   = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop         = false;
            main.playOnAwake  = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed   = 0f;
            main.maxParticles = maxParticles;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape;   sh.enabled  = false;
            return ps;
        }

        private static Material FallbackMat(bool additive)
        {
            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                  ?? Shader.Find("Particles/Standard Unlit")
                  ?? Shader.Find("Sprites/Default");
            var m = new Material(sh);
            if (additive)
            {
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                m.SetInt("_ZWrite", 0);
            }
            return m;
        }
    }
}
