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

        [Header("Haptics (optional)")]
        [SerializeField] private bool hapticsOnHit = true;
        [SerializeField] private Hand hapticHand = Hand.Right;
        [SerializeField, Range(0f, 1f)] private float hapticAmplitude = 0.5f;
        [SerializeField] private float hapticDuration = 0.08f;

        private float lastHitTime = float.NegativeInfinity;
        private Vector3 lastPosition;
        private float speed;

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
                speed = (transform.position - lastPosition).magnitude / Time.deltaTime;
            }
            lastPosition = transform.position;
        }

        private void OnTriggerEnter(Collider other)
        {
            var target = other.GetComponentInParent<IMineable>();
            if (target == null || Time.time - lastHitTime < hitCooldown || speed < minSwingSpeed)
            {
                return;
            }

            // The cooldown also applies to rejected hits, so e.g. a "too weak" popup can't be spammed.
            lastHitTime = Time.time;
            int tier = PlayerEconomyManager.Instance != null ? PlayerEconomyManager.Instance.PickaxeTier : 1;
            var hitPoint = other.ClosestPoint(transform.position);

            // Weak spot: check before the hit lands, because a landed hit makes the star jump somewhere new.
            var weakSpot = other.GetComponentInParent<WeakSpotTarget>();
            bool crit = weakSpot != null && weakSpot.IsCritHit(hitPoint, transform.position);
            var critPosition = crit ? weakSpot.WorldPosition : hitPoint;
            int hitDamage = crit ? weakSpot.CritDamage(CurrentDamage) : CurrentDamage;

            if (target.ReceiveHit(hitDamage, tier, hitPoint))
            {
                LastHitWasCrit = crit;
                if (crit)
                {
                    weakSpot.PlayCritEffects(critPosition, hapticHand == Hand.Right);
                    MiningFeedback.Play(MiningSound.Hit, transform.position, 0.5f);
                }
                else
                {
                    MiningFeedback.Play(MiningSound.Hit, transform.position, 0.7f);
                    if (hapticsOnHit)
                    {
                        MiningFeedback.Haptic(hapticHand == Hand.Right, hapticAmplitude, hapticDuration);
                    }
                }
            }
        }

        /// <summary>Damage per hit: the PickaxeTier's damage when an economy exists, otherwise the base damage.</summary>
        /// <summary>Whether the most recent landed hit struck a weak spot.</summary>
        public bool LastHitWasCrit { get; private set; }

        public int CurrentDamage => PlayerEconomyManager.Instance != null ? PlayerEconomyManager.Instance.PickaxeDamage : damage;
    }
}
