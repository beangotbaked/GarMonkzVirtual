namespace GarMonkz.KingOfTheHill
{
    using UnityEngine;

    /// <summary>Fun physics modifiers the KOTH host can pick before starting a match.</summary>
    public enum KothModifier
    {
        Normal        = 0,
        SuperSpeed    = 1,
        LowGravity    = 2,
        MegaKnockback = 3,
        GiantMonkey   = 4,
        TinyMonkey    = 5,
        SlipperyIce   = 6,
    }

    public static class KothModifierInfo
    {
        public static readonly KothModifier[] All = {
            KothModifier.Normal, KothModifier.SuperSpeed, KothModifier.LowGravity,
            KothModifier.MegaKnockback, KothModifier.GiantMonkey, KothModifier.TinyMonkey,
            KothModifier.SlipperyIce,
        };

        public static string Display(KothModifier m)
        {
            switch (m)
            {
                case KothModifier.Normal:        return "Normal";
                case KothModifier.SuperSpeed:    return "Super Speed";
                case KothModifier.LowGravity:    return "Low Gravity Moon Jump";
                case KothModifier.MegaKnockback: return "Mega Knockback / Tag Fling";
                case KothModifier.GiantMonkey:   return "Giant Monkey Scale";
                case KothModifier.TinyMonkey:    return "Tiny Monkey Scale";
                case KothModifier.SlipperyIce:   return "Slippery Ice Floors";
            }
            return m.ToString();
        }
    }

    /// <summary>
    /// Applies the current match's <see cref="KothModifier"/> to the local Gorilla rig while a match is live,
    /// and restores the baseline when the match ends (or the player leaves the arena). The modifier fields on
    /// <see cref="GorillaLocomotion.Player"/> are captured once on enable and reasserted every FixedUpdate
    /// (so a <see cref="GorillaLocomotion.Player.InitializeValues"/> never strands us in a half-applied state).
    /// </summary>
    public class KothModifierApplier : MonoBehaviour
    {
        public static KothModifierApplier Instance { get; private set; }

        private KothModifier active = KothModifier.Normal;
        private bool isApplied;

        // Baseline snapshot captured on first apply so revert is exact.
        private float baseJumpMultiplier;
        private float baseMaxJumpSpeed;
        private float baseVelocityLimit;
        private float baseMaxArmLength;
        private Vector3 baseLocalScale = Vector3.one;
        private bool baseUseGravity = true;
        private bool baselineCaptured;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (isApplied) Revert();
        }

        private void FixedUpdate()
        {
            if (!isApplied) return;
            // Reassert every tick so a refresh / InitializeValues cannot leave the player stuck half-buffed.
            ApplyNow(active, isLive: true);

            if (active == KothModifier.LowGravity)
            {
                var p = GorillaLocomotion.Player.Instance;
                if (p != null)
                {
                    var rb = p.GetComponent<Rigidbody>();
                    if (rb != null)
                    {
                        // Simulate moon gravity on top of Unity's zero: ~1/6 g, upward damping disabled.
                        rb.AddForce(Physics.gravity * -1f * (1f - 1f / 6f), ForceMode.Acceleration);
                    }
                }
            }
        }

        /// <summary>Call every frame from the match loop; swaps modifiers smoothly when the host changes them mid-wait.</summary>
        public void SetActive(KothModifier mod, bool matchLive)
        {
            if (!matchLive)
            {
                if (isApplied) Revert();
                active = mod;
                return;
            }
            if (!baselineCaptured) CaptureBaseline();
            active = mod;
            isApplied = true;
            ApplyNow(mod, isLive: true);
        }

        public void Revert()
        {
            var p = GorillaLocomotion.Player.Instance;
            if (p != null && baselineCaptured)
            {
                p.jumpMultiplier = baseJumpMultiplier;
                p.maxJumpSpeed   = baseMaxJumpSpeed;
                p.velocityLimit  = baseVelocityLimit;
                p.maxArmLength   = baseMaxArmLength;
                p.transform.localScale = baseLocalScale;
                var rb = p.GetComponent<Rigidbody>();
                if (rb != null) rb.useGravity = baseUseGravity;
                p.defaultSlideFactor = Mathf.Max(0f, p.defaultSlideFactor); // leave alone — baseline restored below
            }
            isApplied = false;
            active = KothModifier.Normal;
        }

        private void CaptureBaseline()
        {
            var p = GorillaLocomotion.Player.Instance;
            if (p == null) return;
            baseJumpMultiplier = p.jumpMultiplier;
            baseMaxJumpSpeed   = p.maxJumpSpeed;
            baseVelocityLimit  = p.velocityLimit;
            baseMaxArmLength   = p.maxArmLength;
            baseLocalScale     = p.transform.localScale;
            var rb = p.GetComponent<Rigidbody>();
            baseUseGravity = rb != null ? rb.useGravity : true;
            baselineCaptured = true;
        }

        private void ApplyNow(KothModifier mod, bool isLive)
        {
            var p = GorillaLocomotion.Player.Instance;
            if (p == null || !baselineCaptured) return;
            var rb = p.GetComponent<Rigidbody>();

            // Start from baseline, then layer the modifier on top.
            p.jumpMultiplier = baseJumpMultiplier;
            p.maxJumpSpeed   = baseMaxJumpSpeed;
            p.velocityLimit  = baseVelocityLimit;
            p.maxArmLength   = baseMaxArmLength;
            p.transform.localScale = baseLocalScale;
            if (rb != null) rb.useGravity = baseUseGravity;

            switch (mod)
            {
                case KothModifier.Normal:
                    break;
                case KothModifier.SuperSpeed:
                    p.jumpMultiplier = baseJumpMultiplier * 1.9f;
                    p.maxJumpSpeed   = baseMaxJumpSpeed   * 1.6f;
                    p.velocityLimit  = baseVelocityLimit  * 1.8f;
                    break;
                case KothModifier.LowGravity:
                    p.jumpMultiplier = baseJumpMultiplier * 1.3f;
                    p.maxJumpSpeed   = baseMaxJumpSpeed   * 1.4f;
                    // Effective gravity reduction applied additively in FixedUpdate.
                    break;
                case KothModifier.MegaKnockback:
                    p.jumpMultiplier = baseJumpMultiplier * 3.0f;
                    p.maxJumpSpeed   = baseMaxJumpSpeed   * 2.2f;
                    p.velocityLimit  = baseVelocityLimit  * 1.2f;
                    break;
                case KothModifier.GiantMonkey:
                    p.transform.localScale = baseLocalScale * 1.7f;
                    p.maxArmLength = baseMaxArmLength * 1.6f;
                    p.jumpMultiplier = baseJumpMultiplier * 1.1f;
                    break;
                case KothModifier.TinyMonkey:
                    p.transform.localScale = baseLocalScale * 0.55f;
                    p.maxArmLength = baseMaxArmLength * 0.65f;
                    p.jumpMultiplier = baseJumpMultiplier * 0.95f;
                    break;
                case KothModifier.SlipperyIce:
                    // Lower push bite so each hand touch feels like you're skating — the locomotion
                    // layer reads velocityLimit for the "glide" branch, so dropping it gives the
                    // feel of sliding.
                    p.velocityLimit  = baseVelocityLimit  * 0.6f;
                    p.jumpMultiplier = baseJumpMultiplier * 0.85f;
                    break;
            }
        }
    }
}
