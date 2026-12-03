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
    /// Usage: PickaxeImpactVFX.EmitAt(hitPoint, surfaceNormal, surface, oreColor, hitSpeed, count)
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

        [SerializeField] private float flashIntensity = 2.8f;
        [SerializeField] private float flashRadius    = 0.65f;
        [SerializeField] private float flashDuration  = 0.065f;

        private ParticleSystem baseSparks;
        private ParticleSystem oreFlakes;
        private ParticleSystem crystalMotes;

        private Light  impactLight;
        private float  flashTimer = -1f;

        private void Awake()
        {
            Instance = this;
            baseSparks   = BuildBaseSparks();
            oreFlakes    = BuildOreFlakes();
            crystalMotes = BuildCrystalMotes();

            var lightGo = new GameObject("_ImpactFlash");
            lightGo.transform.SetParent(transform, false);
            impactLight           = lightGo.AddComponent<Light>();
            impactLight.type      = LightType.Point;
            impactLight.color     = new Color(1f, 0.72f, 0.4f);
            impactLight.intensity = 0f;
            impactLight.range     = flashRadius;
            impactLight.shadows   = LightShadows.None;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void LateUpdate()
        {
            if (flashTimer >= 0f)
            {
                flashTimer -= Time.deltaTime;
                impactLight.intensity = flashIntensity * Mathf.Clamp01(flashTimer / flashDuration);
                if (flashTimer < 0f) impactLight.intensity = 0f;
            }
        }

        // -----------------------------------------------------------------------------------------
        // Public API
        // -----------------------------------------------------------------------------------------

        public enum Surface { Stone, Ore, Crystal }

        /// <summary>Emit directional sparks at the exact contact point, ricocheting off the surface normal.</summary>
        /// <param name="surfaceNormal">Hit surface normal (points away from the surface). Biases sparks into the reflection hemisphere.</param>
        /// <param name="hitSpeed">Pickaxe head speed at impact (m/s). Scales count, velocity, and pitch.</param>
        public static void EmitAt(Vector3 position, Vector3 surfaceNormal, Surface surface,
                                   Color oreColor, float hitSpeed = 1.5f, int count = 12)
            => Instance?.Emit(position, surfaceNormal, Vector3.zero, surface, oreColor, hitSpeed, count);

        /// <summary>Emit with the pickaxe's incoming swing velocity so sparks ricochet along the true reflection vector.</summary>
        public static void EmitAt(Vector3 position, Vector3 surfaceNormal, Vector3 incomingVelocity,
                                   Surface surface, Color oreColor, float hitSpeed = 1.5f, int count = 12)
            => Instance?.Emit(position, surfaceNormal, incomingVelocity, surface, oreColor, hitSpeed, count);

        /// <summary>Backward-compat overload (no normal, no speed).</summary>
        public static void EmitAt(Vector3 position, Surface surface, Color oreColor, int count = 12)
            => Instance?.Emit(position, Vector3.up, Vector3.zero, surface, oreColor, 1.5f, count);

        // -----------------------------------------------------------------------------------------
        // Emit
        // -----------------------------------------------------------------------------------------

        private void Emit(Vector3 position, Vector3 surfaceNormal, Vector3 incomingVelocity,
                          Surface surface, Color oreColor, float hitSpeed, int count)
        {
            // Flash light
            impactLight.transform.position = position;
            impactLight.color     = surface == Surface.Crystal ? oreColor : new Color(1f, 0.82f, 0.45f);
            impactLight.intensity = flashIntensity;
            flashTimer            = flashDuration;

            // Scale by speed (clamp so a slow drag doesn't produce nothing)
            float sf = Mathf.Clamp(hitSpeed / 2.0f, 0.4f, 2.5f);
            int   sc = Mathf.RoundToInt(count * sf);

            // True ricochet direction: reflect the incoming swing off the surface normal. If no incoming
            // velocity is known (legacy callers), fall back to the surface normal — sparks fan outward.
            Vector3 n = surfaceNormal.sqrMagnitude > 1e-4f ? surfaceNormal.normalized : Vector3.up;
            Vector3 ricochet = n;
            if (incomingVelocity.sqrMagnitude > 1e-4f)
            {
                Vector3 inDir = incomingVelocity.normalized;
                ricochet = Vector3.Reflect(inDir, n).normalized;
                // Blend toward the surface normal so sparks fan a bit rather than firing one laser direction.
                ricochet = (ricochet * 0.75f + n * 0.5f).normalized;
            }

            // Layer 1 — hot orange-gold sparks, velocity-scaled and ricochet-biased for a crisp directional spray
            DirectionalEmit(baseSparks, position, ricochet,
                            new Color(1f, 0.72f, 0.38f), sc,
                            minSpeed: 1.6f * sf, maxSpeed: 5.0f * sf,
                            minSize: 0.008f, maxSize: 0.028f,
                            minLife: 0.22f, maxLife: 0.72f,
                            spreadDeg: 48f);

            if (surface == Surface.Ore)
            {
                DirectionalEmit(oreFlakes, position, ricochet,
                                oreColor, sc / 2 + 2,
                                minSpeed: 0.7f * sf, maxSpeed: 2.6f * sf,
                                minSize: 0.014f, maxSize: 0.040f,
                                minLife: 0.28f, maxLife: 0.72f,
                                spreadDeg: 65f);
            }
            else if (surface == Surface.Crystal)
            {
                int moteCount = sc / 2 + 4;
                var ep = new ParticleSystem.EmitParams();
                for (int i = 0; i < moteCount; i++)
                {
                    Color.RGBToHSV(oreColor, out float h, out float s, out float v);
                    float hShifted  = Mathf.Repeat(h + (float)i / moteCount * 0.55f, 1f);
                    ep.position     = position + Random.insideUnitSphere * 0.030f;
                    ep.velocity     = ReflectSpread(ricochet, 70f) * Random.Range(0.8f * sf, 2.8f * sf);
                    ep.startColor   = Color.HSVToRGB(hShifted, Mathf.Lerp(s, 0.9f, 0.5f), 1f);
                    ep.startSize    = Random.Range(0.012f, 0.038f);
                    ep.startLifetime= Random.Range(0.32f, 0.82f);
                    crystalMotes.Emit(ep, 1);
                }
            }

            // Layered metallic/stone clink: a pitched Hit "ping" plus a lower Clunk thud for weight.
            float pitch = Random.Range(0.86f, 1.18f) * Mathf.Lerp(0.88f, 1.14f, Mathf.InverseLerp(0f, 5f, hitSpeed));
            MiningFeedback.Play(MiningSound.Hit,   position, 0.65f, pitch);
            MiningFeedback.Play(MiningSound.Clunk, position, 0.35f, Mathf.Clamp(pitch * 0.72f, 0.55f, 1.0f));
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

        /// <summary>Emit particles whose velocity is biased into the reflection hemisphere off <paramref name="normal"/>.</summary>
        private static void DirectionalEmit(ParticleSystem ps, Vector3 position, Vector3 normal,
                                            Color color, int count,
                                            float minSpeed, float maxSpeed,
                                            float minSize, float maxSize,
                                            float minLife, float maxLife,
                                            float spreadDeg = 60f)
        {
            if (ps == null) return;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                ep.position     = position + Random.insideUnitSphere * 0.018f;
                ep.velocity     = ReflectSpread(normal, spreadDeg) * Random.Range(minSpeed, maxSpeed);
                ep.startColor   = Color.Lerp(color, Color.white, Random.Range(0f, 0.28f));
                ep.startSize    = Random.Range(minSize, maxSize);
                ep.startLifetime= Random.Range(minLife, maxLife);
                ps.Emit(ep, 1);
            }
        }

        /// <summary>Random direction within a cone of <paramref name="spreadDeg"/> degrees around <paramref name="normal"/>.</summary>
        private static Vector3 ReflectSpread(Vector3 normal, float spreadDeg)
        {
            if (normal.sqrMagnitude < 0.001f) normal = Vector3.up;
            Quaternion rot   = Quaternion.FromToRotation(Vector3.up, normal.normalized);
            float angle      = Random.Range(0f, spreadDeg) * Mathf.Deg2Rad;
            float azimuth    = Random.Range(0f, 2f * Mathf.PI);
            Vector3 local    = new Vector3(
                Mathf.Sin(angle) * Mathf.Cos(azimuth),
                Mathf.Cos(angle),
                Mathf.Sin(angle) * Mathf.Sin(azimuth));
            return rot * local;
        }

        // -----------------------------------------------------------------------------------------
        // Particle system builders
        // -----------------------------------------------------------------------------------------

        private ParticleSystem BuildBaseSparks()
        {
            var ps = MakePS("_ImpactSparks", 500);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.72f);
            main.startSize     = new ParticleSystem.MinMaxCurve(0.008f, 0.028f);
            main.gravityModifier = 1.25f;        // arc downward realistically
            main.startColor   = new ParticleSystem.MinMaxGradient(
                new Color(1.00f, 0.82f, 0.45f),  // bright warm gold
                new Color(1.00f, 0.55f, 0.18f)); // deep orange ember

            // Warm ember fade: starts bright/white, settles to orange, dies black.
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.95f, 0.70f), 0.00f),
                    new GradientColorKey(new Color(1.00f, 0.72f, 0.35f), 0.35f),
                    new GradientColorKey(new Color(0.85f, 0.35f, 0.08f), 0.80f),
                    new GradientColorKey(new Color(0.20f, 0.06f, 0.00f), 1.00f),
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.55f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            // Realistic bounce off floors / walls, with each bounce bleeding energy + lifetime.
            var coll = ps.collision;
            coll.enabled = true;
            coll.type    = ParticleSystemCollisionType.World;
            coll.mode    = ParticleSystemCollisionMode.Collision3D;
            coll.bounce  = new ParticleSystem.MinMaxCurve(0.45f, 0.65f);
            coll.dampen  = new ParticleSystem.MinMaxCurve(0.28f);
            coll.lifetimeLoss = new ParticleSystem.MinMaxCurve(0.20f);
            coll.collidesWith = LayerMask.GetMask("Default", "Environment", "Ground");
            coll.radiusScale  = 0.35f;

            // Glowing warm ember trails: each spark drags a short tapered trail.
            var tr = ps.trails; tr.enabled = true;
            tr.mode            = ParticleSystemTrailMode.PerParticle;
            tr.ratio           = 1f;
            tr.lifetime        = new ParticleSystem.MinMaxCurve(0.10f, 0.22f);
            tr.minVertexDistance = 0.005f;
            tr.widthOverTrail  = new ParticleSystem.MinMaxCurve(1.0f, new AnimationCurve(
                new Keyframe(0f, 1f), new Keyframe(1f, 0f)));
            var trailGrad = new Gradient();
            trailGrad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.80f, 0.35f), 0.00f),
                    new GradientColorKey(new Color(1.00f, 0.50f, 0.10f), 1.00f),
                },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            tr.colorOverTrail  = trailGrad;
            tr.colorOverLifetime = trailGrad;
            tr.inheritParticleColor = true;
            tr.dieWithParticles = true;

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = sparkMaterial != null ? sparkMaterial : FallbackMat(true);
            r.trailMaterial  = sparkMaterial != null ? sparkMaterial : FallbackMat(true);
            r.renderMode     = ParticleSystemRenderMode.Stretch;
            r.velocityScale  = 0.065f;
            r.lengthScale    = 2.1f;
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
