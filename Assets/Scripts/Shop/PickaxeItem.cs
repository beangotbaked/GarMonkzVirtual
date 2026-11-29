namespace GarMonkz.Shop
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// A physical pickaxe (Tier 1 Wooden ... Tier 7 Prismatic). Squeeze the grip near it to pick it up; it stays in that
    /// Gorilla hand (so you can still climb) and turns with your wrist. Squeeze the grip again to drop it - e.g. to swap
    /// for a better one from the dispenser tray. The head's <see cref="PickaxeMiner"/> only mines while it is held, with
    /// this pickaxe's own tier. The held tier is reported to the economy (synced to your avatar).
    /// </summary>
    public class PickaxeItem : GearItem, IStickyGrabbable
    {
        public static readonly string[] TierNames = { "Wooden", "Metal", "Gold", "Emerald", "Amethyst", "Void", "Prismatic" };
        public static string TierName(int tier) => TierNames[Mathf.Clamp(tier - 1, 0, TierNames.Length - 1)];

        [SerializeField, Min(1)] private int tier = 1;
        [SerializeField] private PickaxeVisual visual;
        [Tooltip("Rope bindings etc. shown only on the rustic Tier 1 Wooden Pickaxe.")]
        [SerializeField] private GameObject[] rusticParts;
        [Tooltip("Rotation on top of the controller's (same angle the old hand-mounted pickaxe used).")]
        [SerializeField] private Vector3 heldRotationOffset = new Vector3(90f, 0f, 0f);

        private static readonly List<PickaxeItem> held = new List<PickaxeItem>();

        public int Tier => tier;
        public override int Level => tier;

        protected override void Awake()
        {
            base.Awake();
            SetTier(tier);
        }

        public void SetTier(int value)
        {
            tier = Mathf.Max(1, value);
            if (visual != null) visual.Apply(tier);
            if (rusticParts != null) foreach (var p in rusticParts) if (p != null) p.SetActive(tier == 1);
            gameObject.name = TierName(tier) + " Pickaxe (T" + tier + ")";
        }

        public override bool CanGrab => base.CanGrab && !IsHeld;

        protected override void OnGrabbed(GorillaHand hand)
        {
            if (!held.Contains(this)) held.Add(this);
            SnapToHand();
            MiningFeedback.Play(MiningSound.Clunk, transform.position, 0.45f);
            hand.Pulse(0.35f, 0.06f);
            ReportEquipped();
        }

        protected override void OnReleased()
        {
            held.Remove(this);
            MiningFeedback.Play(MiningSound.Click, transform.position, 0.4f);
            ReportEquipped();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (held.Remove(this)) ReportEquipped();
        }

        private void LateUpdate()
        {
            if (IsHeld) SnapToHand();
        }

        private void SnapToHand()
        {
            transform.position = Holder.HoldPoint.position;
            var c = Holder.Controller;
            if (c != null) transform.rotation = c.rotation * Quaternion.Euler(heldRotationOffset);
        }

        /// <summary>Best pickaxe currently in a hand -> economy (avatar sync, shop and HUD).</summary>
        private static void ReportEquipped()
        {
            var economy = PlayerEconomyManager.Instance;
            if (economy == null) return;
            int best = 0, hand = 0;
            foreach (var p in held)
            {
                if (p == null || !p.IsHeld || p.tier <= best) continue;
                best = p.tier;
                hand = p.Holder.IsRightHand ? 2 : 1;
            }
            economy.SetEquippedPickaxe(best, hand);
        }
    }
}
