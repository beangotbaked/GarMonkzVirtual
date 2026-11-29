namespace GarMonkz.Networking
{
    using Fusion;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Shares the owner's physical gear with everyone and shows it on the avatar: the pickaxe actually held in a hand
    /// (tier material, in the correct hand; hidden while the hands are empty) and the backpack actually worn on the back
    /// (hidden until one is put on, tinted per level) behind the head's yaw.
    /// </summary>
    public class NetworkPlayerGear : NetworkBehaviour
    {
        /// <summary>Tier of the pickaxe held in a hand (0 = empty hands).</summary>
        [Networked] public int PickaxeTier { get; set; }
        /// <summary>Hand holding it: 0 none, 1 left, 2 right.</summary>
        [Networked] public int PickaxeHand { get; set; }
        /// <summary>Level of the backpack worn on the back (0 = none).</summary>
        [Networked] public int BackpackLevel { get; set; }
        /// <summary>Wearing the OMNI-TECH WRIST STATION on the left wrist.</summary>
        [Networked] public NetworkBool HasWatch { get; set; }

        [SerializeField] private Transform head;
        [SerializeField] private Transform backpack;
        [SerializeField] private PickaxeVisual pickaxeVisual;
        [SerializeField] private Transform leftHand;
        [SerializeField] private Transform rightHand;
        [Tooltip("Holographic watch shown on the avatar's left wrist while the owner wears the OMNI station.")]
        [SerializeField] private GameObject watchVisual;

        [Tooltip("Backpack position relative to the head, in the head's yaw-only frame.")]
        [SerializeField] private Vector3 backpackOffset = new Vector3(0f, -0.3f, -0.24f);

        private int shownTier = -1;
        private int shownHand = -1;
        private int shownBackpackLevel = -1;

        public override void Spawned()
        {
            CopyFromLocalEconomy();
            ApplyIfChanged();
        }

        public override void FixedUpdateNetwork()
        {
            CopyFromLocalEconomy();
        }

        public override void Render()
        {
            ApplyIfChanged();
            FollowHead();
        }

        private void CopyFromLocalEconomy()
        {
            if (!HasStateAuthority) return;
            var economy = PlayerEconomyManager.Instance;
            if (economy == null) return;

            if (PickaxeTier != economy.EquippedPickaxeTier) PickaxeTier = economy.EquippedPickaxeTier;
            if (PickaxeHand != economy.EquippedPickaxeHand) PickaxeHand = economy.EquippedPickaxeHand;
            if (BackpackLevel != economy.BackpackLevel) BackpackLevel = economy.BackpackLevel;
            bool worn = GarMonkz.Shop.OmniWatchSave.Worn;
            if (HasWatch != worn) HasWatch = worn;
        }

        private void ApplyIfChanged()
        {
            if (watchVisual != null && watchVisual.activeSelf != HasWatch) watchVisual.SetActive(HasWatch);

            if (pickaxeVisual != null && (PickaxeTier != shownTier || PickaxeHand != shownHand))
            {
                bool holding = PickaxeTier >= 1;
                pickaxeVisual.gameObject.SetActive(holding);
                if (holding)
                {
                    pickaxeVisual.Apply(PickaxeTier);
                    var hand = PickaxeHand == 1 ? leftHand : rightHand;
                    if (hand != null && pickaxeVisual.transform.parent != hand) pickaxeVisual.transform.SetParent(hand, false);
                }
                shownTier = PickaxeTier;
                shownHand = PickaxeHand;
            }

            if (backpack != null && BackpackLevel != shownBackpackLevel)
            {
                backpack.gameObject.SetActive(BackpackLevel >= 1);
                if (BackpackLevel >= 1) BackpackTint.Apply(backpack, BackpackLevel);
                shownBackpackLevel = BackpackLevel;
            }
        }

        private void FollowHead()
        {
            if (head == null || backpack == null || !backpack.gameObject.activeSelf) return;
            var yaw = Quaternion.Euler(0f, head.eulerAngles.y, 0f);
            backpack.SetPositionAndRotation(head.position + yaw * backpackOffset, yaw);
        }
    }
}
