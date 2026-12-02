namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// Landing sparkle burst for mined ore and crystal chunks.
    /// Add to the OreChunk prefab. Triggers once on the first static-surface collision
    /// after the chunk spawns:
    ///   - Upward star/diamond sparkles (colour-tinted to rarity via CaveGlowFX.ColorFor)
    ///   - Expanding ground-plane ring of dust/mote particles
    /// Minimum impact speed prevents triggering on slow rolls.
    /// </summary>
    [RequireComponent(typeof(OreChunk))]
    public class OreChunkLandVFX : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float minImpactSpeed = 0.9f;
        [SerializeField] private int   starCount  = 16;
        [SerializeField] private int   ringCount  = 22;
        [SerializeField] private Material moteMaterial; // optional override; falls back to Sprites/Default

        private OreChunk  chunk;
        private bool      landed;
        private ParticleSystem starPS;
        private ParticleSystem ringPS;

        private void Awake()
        {
            chunk  = GetComponent<OreChunk>();
            starPS = BuildStarPS();
            ringPS = BuildRingPS();
        }

        private void OnCollisionEnter(Collision col)
        {
            if (landed || chunk == null || chunk.IsHeld) return;
            if (col.relativeVelocity.magnitude < minImpactSpeed) return;

            // Only react to static/kinematic surfaces (rock, terrain), not other physics objects.
            var rb = col.collider.attachedRigidbody;
            if (rb != null && !rb.isKinematic) return;
            if (LocalPlayerUtil.IsLocalPlayer(col.collider)) return;

            landed = true;
            var contact = col.GetContact(0);
            var pos     = contact.point;
            var normal  = contact.normal;
            var color   = CaveGlowFX.ColorFor(chunk.Type);

            EmitStars(pos + normal * 0.04f, color);
            EmitRing(pos + normal * 0.015f, normal, color);
        }

        // -----------------------------------------------------------------------------------------
        // Emit helpers
        // -----------------------------------------------------------------------------------------

        private void EmitStars(Vector3 position, Color color)
        {
            if (starPS == null) return;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < starCount; i++)
            {
                // Bias upward, spread sideways — classic sparkle fountain
                var vel = new Vector3(
                    Random.Range(-1f, 1f),
                    Random.Range(1.2f, 3.2f),
                    Random.Range(-1f, 1f));
                ep.position     = position + Random.insideUnitSphere * 0.025f;
                ep.velocity     = vel.normalized * Random.Range(0.8f, 2.6f);
                ep.startColor   = Color.Lerp(color, Color.white, Random.Range(0f, 0.4f));
                ep.startSize    = Random.Range(0.014f, 0.040f);
                ep.startLifetime= Random.Range(0.35f, 0.80f);
                starPS.Emit(ep, 1);
            }
        }

        private void EmitRing(Vector3 center, Vector3 normal, Color color)
        {
            if (ringPS == null) return;

            // Build a local tangent frame in the contact plane.
            var tangent = Vector3.Cross(normal, Vector3.up);
            if (tangent.sqrMagnitude < 0.001f) tangent = Vector3.Cross(normal, Vector3.forward);
            tangent.Normalize();
            var bitangent = Vector3.Cross(normal, tangent).normalized;

            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < ringCount; i++)
            {
                float angle = 2f * Mathf.PI * i / ringCount;
                var   dir   = Mathf.Cos(angle) * tangent + Mathf.Sin(angle) * bitangent;
                // Spawn at a small inner radius; velocity pushes outward along the surface
                float r0    = Random.Range(0.02f, 0.05f);
                float speed = Random.Range(0.4f, 1.4f);
                ep.position     = center + dir * r0;
                ep.velocity     = dir * speed + normal * Random.Range(0.05f, 0.20f);
                ep.startColor   = Color.Lerp(color * 0.65f, Color.white, Random.Range(0f, 0.25f));
                ep.startSize    = Random.Range(0.018f, 0.055f);
                ep.startLifetime= Random.Range(0.25f, 0.60f);
                ringPS.Emit(ep, 1);
            }
        }

        // -----------------------------------------------------------------------------------------
        // Particle system builders
        // -----------------------------------------------------------------------------------------

        private ParticleSystem BuildStarPS()
        {
            var go = new GameObject("_LandStars");
            go.transform.SetParent(transform, false);
            var ps   = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop            = false;
            main.playOnAwake     = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed      = 0f;
            main.maxParticles    = 120;
            main.gravityModifier = 0.9f;

            var em = ps.emission; em.enabled = false;
            var sh = ps.shape;   sh.enabled  = false;

            // fade-out
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            // star-shaped particles via rotation
            var rot = ps.rotationOverLifetime; rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-360f, 360f);

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = moteMaterial != null ? moteMaterial : FallbackMat();
            r.renderMode     = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        private ParticleSystem BuildRingPS()
        {
            var go = new GameObject("_LandRing");
            go.transform.SetParent(transform, false);
            var ps   = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop            = false;
            main.playOnAwake     = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed      = 0f;
            main.maxParticles    = 150;
            main.gravityModifier = 0.1f; // nearly flat — stays in contact plane

            var em = ps.emission; em.enabled = false;
            var sh = ps.shape;   sh.enabled  = false;

            // shrink as ring expands (dust settling)
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.4f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0f)));

            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.75f, 0.25f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = moteMaterial != null ? moteMaterial : FallbackMat();
            r.renderMode     = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        private static Material FallbackMat()
        {
            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                  ?? Shader.Find("Particles/Standard Unlit")
                  ?? Shader.Find("Sprites/Default");
            var m = new Material(sh);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            m.SetInt("_ZWrite",   0);
            return m;
        }
    }
}
