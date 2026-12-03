namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// Goes on the pickaxe head's trigger collider. Deals mining damage (from the PickaxeTier) to an OreNode it is
    /// swung into, with a hit cooldown, a hit sound and an optional controller haptic pulse.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class PickaxeMiner : MonoBehaviour
    {
        private enum Hand { Left, Right }

        [Tooltip("Damage used only when there is no PlayerEconomyManager (otherwise the PickaxeTier decides).")]
        [SerializeField] private int damage = 1;
        [SerializeField] private float hitCooldown = 0.4f;

        [Tooltip("Minimum head speed (m/s) for a hit to count as a swing. 0 = any touch counts.")]
        [SerializeField] private float minSwingSpeed = 0.5f;

        [Tooltip("Head speed (m/s) needed for a slam into bare rock to trigger a Crystal Resonance pulse.")]
        [SerializeField] private float slamSpeed = 2.2f;

        [Header("Haptics (optional)")]
        [SerializeField] private bool hapticsOnHit = true;
        [SerializeField] private Hand hapticHand = Hand.Right;
        [SerializeField, Range(0f, 1f)] private float hapticAmplitude = 0.7f;
        [SerializeField] private float hapticDuration = 0.10f;

        private float lastHitTime = float.NegativeInfinity;
        private Vector3 lastPosition;
        private Vector3 swingVelocity;   // smoothed head velocity vector, used to compute ricochet direction
        private float speed;
        private GarMonkz.Shop.PickaxeItem item;   // the physical pickaxe this head belongs to (null on legacy mounted pickaxes)

        private void Awake()
        {
            item = GetComponentInParent<GarMonkz.Shop.PickaxeItem>();
        }

        /// <summary>Tier that hits with: the physical pickaxe's own tier, else the economy's.</summary>
        public int Tier => item != null ? item.Tier : PlayerEconomyManager.Instance != null ? Mathf.Max(1, PlayerEconomyManager.Instance.PickaxeTier) : 1;

        private bool RightHanded => item != null && item.Holder != null ? item.Holder.IsRightHand : hapticHand == Hand.Right;

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void OnEnable()
        {
            lastPosition = transform.position;
            speed = 0f;
        }

        private void Update()
        {
            if (Time.deltaTime > 0f)
            {
                var delta = transform.position - lastPosition;
                speed = delta.magnitude / Time.deltaTime;
                // Low-pass the velocity vector so VR tracking jitter doesn't flip the ricochet direction frame-to-frame.
                var v = delta / Time.deltaTime;
                swingVelocity = Vector3.Lerp(swingVelocity, v, Mathf.Clamp01(Time.deltaTime * 18f));
            }
            lastPosition = transform.position;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (item != null && !item.IsHeld) return; // a pickaxe lying in the tray / on the floor never mines

            var target = other.GetComponentInParent<IMineable>();
            if (target == null)
            {
                // Slamming the pickaxe head into bare cave rock / ground sends a Crystal Resonance pulse.
                if (!other.isTrigger && speed >= slamSpeed && other.GetComponentInParent<OreChunk>() == null && other.GetComponentInParent<GarMonkz.Shop.HandGrabbable>() == null && !LocalPlayerUtil.IsLocalPlayer(other))
                    CrystalResonancePulse.TrySlam(other.ClosestPoint(transform.position), RightHanded);
                return;
            }
            if (Time.time - lastHitTime < hitCooldown || speed < minSwingSpeed)
            {
                return;
            }

            // The cooldown also applies to rejected hits, so e.g. a "too weak" popup can't be spammed.
            lastHitTime = Time.time;
            int tier = Tier;
            var hitPoint = other.ClosestPoint(transform.position);

            // Raycast toward the hit point to get the actual surface normal for directional sparks.
            Vector3 impactNormal = Vector3.up;
            var toHit = hitPoint - transform.position;
            if (toHit.sqrMagnitude > 0.0001f &&
                Physics.Raycast(transform.position, toHit.normalized, out RaycastHit normalHit,
                                toHit.magnitude + 0.08f, ~0, QueryTriggerInteraction.Ignore))
                impactNormal = normalHit.normal;

            // Weak spot: check before the hit lands, because a landed hit makes the star jump somewhere new.
            var weakSpot = other.GetComponentInParent<WeakSpotTarget>();
            bool crit = weakSpot != null && weakSpot.IsCritHit(hitPoint, transform.position);
            var critPosition = crit ? weakSpot.WorldPosition : hitPoint;
            int hitDamage = crit ? weakSpot.CritDamage(CurrentDamage) : CurrentDamage;

            if (target.ReceiveHit(hitDamage, tier, hitPoint))
            {
                LastHitWasCrit = crit;
                int sparkCount = crit ? 20 : 12;
                var node = other.GetComponentInParent<OreNode>();
                if (node != null)
                {
                    // Determine surface type: crystal chunk types → Crystal layer; metals/generic → Ore layer.
                    bool isCrystal = node.DropType == ChunkType.GlowingCrystal
                                  || node.DropType == ChunkType.PrismaticStarCore
                                  || node.DropType == ChunkType.RiftCore
                                  || node.DropType == ChunkType.Emerald;
                    var surface = isCrystal ? PickaxeImpactVFX.Surface.Crystal : PickaxeImpactVFX.Surface.Ore;
                    var oreColor = CaveGlowFX.ColorFor(node.DropType);
                    if (PickaxeImpactVFX.Instance != null)
                        PickaxeImpactVFX.EmitAt(hitPoint, impactNormal, swingVelocity, surface, oreColor, speed, sparkCount);
                    else
                        CaveGlowFX.Sparks(hitPoint, oreColor, sparkCount);
                }
                else
                {
                    if (PickaxeImpactVFX.Instance != null)
                        PickaxeImpactVFX.EmitAt(hitPoint, impactNormal, swingVelocity, PickaxeImpactVFX.Surface.Stone, new Color(1f, 0.72f, 0.4f), speed, sparkCount);
                    else
                        CaveGlowFX.Sparks(hitPoint, new Color(1f, 0.72f, 0.4f), sparkCount);
                }
                if (crit)
                {
                    weakSpot.PlayCritEffects(critPosition, RightHanded);
                    MiningFeedback.Play(MiningSound.Hit, transform.position, 0.5f);
                }
                else
                {
                    MiningFeedback.Play(MiningSound.Hit, transform.position, 0.7f);
                }
                if (hapticsOnHit)
                {
                    // Scale haptic amplitude with hit speed so a soft tap isn't a jackhammer, and a hard
                    // strike really thumps. Crit hits get a slightly longer / stronger pulse for weight.
                    float speedT = Mathf.Clamp01(Mathf.InverseLerp(minSwingSpeed, 4.0f, speed));
                    float amp    = Mathf.Lerp(hapticAmplitude * 0.5f, 1.0f, speedT) * (crit ? 1.0f : 0.9f);
                    float dur    = hapticDuration * (crit ? 1.35f : 1.0f);
                    MiningFeedback.Haptic(RightHanded, amp, dur);
                }
            }
        }

        /// <summary>Damage per hit: the PickaxeTier's damage when an economy exists, otherwise the base damage.</summary>
        /// <summary>Whether the most recent landed hit struck a weak spot.</summary>
        public bool LastHitWasCrit { get; private set; }

        public int CurrentDamage => PlayerEconomyManager.Instance != null ? PlayerEconomyManager.Instance.PickaxeDamageAtTier(Tier) : damage;
    }
}
