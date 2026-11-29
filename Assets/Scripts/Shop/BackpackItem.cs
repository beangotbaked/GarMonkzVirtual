namespace GarMonkz.Shop
{
    using GarMonkz.Mining;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// A physical backpack from the dispenser. Grab it and bring it over your shoulder to your back: it snaps onto the
    /// back socket (<see cref="BackpackInventory"/>) and sets your item cap (Lv1 10 / Lv2 20 / Lv3 35 / Lv4 50). A bag
    /// you were already wearing comes off and drops as its own physical item. Refused if your stored items would not fit.
    /// </summary>
    public class BackpackItem : GearItem
    {
        [SerializeField, Min(1)] private int level = 1;
        [Tooltip("Body panels tinted per level (straps keep their colour).")]
        [SerializeField] private Transform tintRoot;
        [SerializeField] private TMP_Text levelLabel;
        [Tooltip("How close to the back socket the bag must be brought to put it on.")]
        [SerializeField] private float wearDistance = 0.3f;

        private float nextTry;

        public override int Level => level;

        protected override void Awake()
        {
            base.Awake();
            SetLevel(level);
        }

        public void SetLevel(int value)
        {
            level = Mathf.Max(1, value);
            if (tintRoot != null) BackpackTint.Apply(tintRoot, level);
            var economy = PlayerEconomyManager.Instance;
            if (levelLabel != null) levelLabel.text = "LV" + level + "\n<size=55%>" + (economy != null ? economy.BackpackCapacityAtLevel(level) : 0) + " ITEMS</size>";
            gameObject.name = "Backpack Lv" + level;
        }

        private void Update()
        {
            if (IsHeld && NearBack()) TryWear();
        }

        protected override void OnReleased()
        {
            if (NearBack()) TryWear(); // dropped over the shoulder
        }

        private bool NearBack()
        {
            var bag = BackpackInventory.Local;
            return bag != null && (transform.position - bag.transform.position).sqrMagnitude < wearDistance * wearDistance;
        }

        private void TryWear()
        {
            if (Time.time < nextTry) return;
            nextTry = Time.time + 0.6f;
            var economy = PlayerEconomyManager.Instance;
            var bag = BackpackInventory.Local;
            if (economy == null || bag == null) return;

            var hand = Holder;
            if (economy.BackpackLevel == level)
            {
                FloatingPopup.Show("Already wearing Lv" + level, transform.position + Vector3.up * 0.15f, new Color(1f, 0.85f, 0.5f), 0.05f, 1.2f);
                return;
            }
            if (!economy.TryWearBackpack(level, out int previous))
            {
                MiningFeedback.Play(MiningSound.Deny, transform.position, 0.6f);
                if (hand != null) hand.Pulse(0.2f, 0.12f);
                FloatingPopup.Show("Too many items for this bag!\n" + economy.BagCount + " / " + economy.BackpackCapacityAtLevel(level), transform.position + Vector3.up * 0.15f, new Color(1f, 0.4f, 0.35f), 0.05f, 1.6f);
                return;
            }

            var dropAt = bag.transform.position + Vector3.up * 0.1f;
            var velocity = hand != null ? hand.Velocity * 0.5f : Vector3.zero;
            if (hand != null) hand.Pulse(0.6f, 0.15f);
            Consume();
            bag.PlayWornFeedback(level);
            if (previous >= 1 && ShopDispenser.Instance != null) ShopDispenser.Instance.DropLooseBackpack(previous, dropAt, velocity);
        }
    }
}
