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
        /// <summary>Owner's backpack lid is currently in its open "chest beat" (set by <see cref="GarMonkz.Mining.BackpackInventory"/>'s coroutine).</summary>
        [Networked] public NetworkBool BagLidOpen { get; set; }
        /// <summary>The owner took the bag off the back and is holding it (so the avatar's back is empty).</summary>
        [Networked] public NetworkBool BagHeldInHand { get; set; }

        [SerializeField] private Transform head;
        [SerializeField] private Transform backpack;
        [Tooltip("Lid hinge on the networked backpack mesh. Rotates about its local X to show an open lid when BagLidOpen is true. Leave null to skip the lid animation.")]
        [SerializeField] private Transform backpackLidHinge;
        [SerializeField] private float lidOpenAngle = 115f;
        [SerializeField, Range(0.05f, 1f)] private float lidOpenSeconds = 0.14f;
        [SerializeField, Range(0.05f, 1f)] private float lidCloseSeconds = 0.18f;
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
        private Quaternion lidClosedRot;
        private bool lidRotCaptured;
        private float lid01;
        private float lidVel;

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

            // Mirror the local backpack's chest-lid state so every remote client sees it swing open and shut.
            var bag = BackpackInventory.Local;
            bool lidOpen = bag != null && bag.IsLidOpen;
            if (BagLidOpen != lidOpen) BagLidOpen = lidOpen;
            bool heldInHand = bag != null && bag.IsHeldInHand;
            if (BagHeldInHand != heldInHand) BagHeldInHand = heldInHand;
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

            // Hide the networked back-mounted bag whenever the owning player has it off the back in-hand. The
            // in-hand bag's visual is their own local mesh; remote players don't need a second ghost on the
            // avatar's spine while it's being held.
            if (backpack != null && BackpackLevel >= 1)
            {
                bool shouldShow = !BagHeldInHand;
                if (backpack.gameObject.activeSelf != shouldShow) backpack.gameObject.SetActive(shouldShow);
            }

            AnimateNetworkedLid();
        }

        private void AnimateNetworkedLid()
        {
            if (backpackLidHinge == null) return;
            if (!lidRotCaptured) { lidClosedRot = backpackLidHinge.localRotation; lidRotCaptured = true; }
            float target = BagLidOpen ? 1f : 0f;
            // Separate open vs close speed so the lid pops open fast and closes with a satisfying thunk, matching
            // the local chest-style routine in BackpackInventory.ChestLidRoutine.
            float t = target > lid01 ? lidOpenSeconds : lidCloseSeconds;
            lid01 = Mathf.SmoothDamp(lid01, target, ref lidVel, Mathf.Max(0.01f, t * 0.5f));
            backpackLidHinge.localRotation = lidClosedRot * Quaternion.Euler(lidOpenAngle * lid01, 0f, 0f);
        }

        private void FollowHead()
        {
            if (head == null || backpack == null || !backpack.gameObject.activeSelf) return;
            var yaw = Quaternion.Euler(0f, head.eulerAngles.y, 0f);
            backpack.SetPositionAndRotation(head.position + yaw * backpackOffset, yaw);
        }
    }
}
