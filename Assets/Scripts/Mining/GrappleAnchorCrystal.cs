namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// Glowing ceiling / cliff crystal the Crystal Zip-Tether can latch onto. Any solid collider is
    /// a valid tether target, but hitting an anchor crystal boosts the pull strength, zeroes the
    /// cooldown's energy drain for that shot and plays a stronger haptic / audio cue. A crystal
    /// pulses brighter while a player is aiming at it so you can tell what the gauntlet locked onto.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class GrappleAnchorCrystal : MonoBehaviour
    {
        private static readonly List<GrappleAnchorCrystal> all = new List<GrappleAnchorCrystal>();
        public static IReadOnlyList<GrappleAnchorCrystal> All => all;

        [Header("Attract bonus")]
        [Tooltip("Pull-acceleration multiplier when the gauntlet latches onto this anchor (vs. a plain rock face).")]
        [SerializeField, Min(1f)] private float pullBoost = 1.4f;
        [Tooltip("Cooldown savings when a shot lands on an anchor crystal (seconds subtracted from the recharge).")]
        [SerializeField, Min(0f)] private float cooldownRefund = 0.8f;

        [Header("Visual (built procedurally if none assigned)")]
        [SerializeField] private Renderer rend;
        [SerializeField] private Light pulseLight;
        [SerializeField] private Color baseColor = new Color(0.35f, 0.95f, 1f);
        [SerializeField] private Color aimedColor = new Color(0.8f, 1f, 1f);
        [SerializeField] private float basePulseIntensity = 2.2f;
        [SerializeField] private float aimedPulseIntensity = 5.5f;

        private bool aimedAt;
        private float aimedUntil;

        public float PullBoost => pullBoost;
        public float CooldownRefund => cooldownRefund;

        /// <summary>Called by <see cref="CrystalZipTether"/> while any hand's reticle is on this crystal.</summary>
        public void NotifyAimedAt()
        {
            aimedAt = true;
            aimedUntil = Time.time + 0.15f;
        }

        private void OnEnable()
        {
            if (!all.Contains(this)) all.Add(this);
        }

        private void OnDisable()
        {
            all.Remove(this);
        }

        private void Awake()
        {
            BuildProceduralVisualIfMissing();
        }

        private void Update()
        {
            if (aimedAt && Time.time > aimedUntil) aimedAt = false;
            float t = (Mathf.Sin(Time.time * 2.6f) + 1f) * 0.5f;
            float inten = Mathf.Lerp(basePulseIntensity, aimedPulseIntensity, aimedAt ? 1f : t * 0.35f);
            if (pulseLight != null) pulseLight.intensity = inten;
            // Tint shift when aimed.
            if (rend != null && rend.material != null)
            {
                var mat = rend.material;
                var c = Color.Lerp(baseColor, aimedColor, aimedAt ? 1f : t * 0.35f);
                mat.color = c;
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", c * inten * 0.5f);
            }
        }

        private void BuildProceduralVisualIfMissing()
        {
            if (rend != null && pulseLight != null) return;

            // Capsule cluster visual — six crystal shards fanning around the anchor origin.
            if (rend == null)
            {
                var vis = new GameObject("AnchorCluster");
                vis.transform.SetParent(transform, worldPositionStays: false);
                for (int i = 0; i < 6; i++)
                {
                    var shard = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    shard.name = $"AnchorShard{i}";
                    shard.transform.SetParent(vis.transform, worldPositionStays: false);
                    shard.transform.localRotation = Quaternion.Euler(Random.Range(-60f, 60f), i * 60f, Random.Range(-30f, 30f));
                    shard.transform.localPosition = shard.transform.localRotation * Vector3.up * 0.15f;
                    shard.transform.localScale = new Vector3(0.18f, 0.5f, 0.18f);
                    var col = shard.GetComponent<Collider>();
                    if (col != null) col.enabled = false;
                }
                rend = vis.GetComponentInChildren<Renderer>();
            }

            if (pulseLight == null)
            {
                var lightGo = new GameObject("AnchorLight");
                lightGo.transform.SetParent(transform, false);
                pulseLight = lightGo.AddComponent<Light>();
                pulseLight.type = LightType.Point;
                pulseLight.color = baseColor;
                pulseLight.range = 8f;
                pulseLight.shadows = LightShadows.None;
            }
        }
    }
}
