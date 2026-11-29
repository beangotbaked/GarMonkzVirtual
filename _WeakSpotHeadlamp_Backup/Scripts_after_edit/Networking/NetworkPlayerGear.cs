namespace GarMonkz.Networking
{
    using Fusion;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Shares the owner's pickaxe tier and backpack level with everyone, and shows them on the avatar:
    /// the pickaxe head material per tier, and the backpack (hidden until bought) worn behind the head's yaw.
    /// </summary>
    public class NetworkPlayerGear : NetworkBehaviour
    {
        [Networked] public int PickaxeTier { get; set; }
        [Networked] public int BackpackLevel { get; set; }

        [SerializeField] private Transform head;
        [SerializeField] private Transform backpack;
        [SerializeField] private PickaxeVisual pickaxeVisual;

        [Tooltip("Backpack position relative to the head, in the head's yaw-only frame.")]
        [SerializeField] private Vector3 backpackOffset = new Vector3(0f, -0.3f, -0.24f);

        private int shownTier = -1;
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
            if (!HasStateAuthority)
            {
                return;
            }

            var economy = PlayerEconomyManager.Instance;
            if (economy == null)
            {
                return;
            }

            if (PickaxeTier != economy.PickaxeTier) PickaxeTier = economy.PickaxeTier;
            if (BackpackLevel != economy.BackpackLevel) BackpackLevel = economy.BackpackLevel;
        }

        private void ApplyIfChanged()
        {
            if (pickaxeVisual != null && PickaxeTier >= 1 && PickaxeTier != shownTier)
            {
                pickaxeVisual.Apply(PickaxeTier);
                shownTier = PickaxeTier;
            }

            if (backpack != null && BackpackLevel != shownBackpackLevel)
            {
                backpack.gameObject.SetActive(BackpackLevel >= 1);
                shownBackpackLevel = BackpackLevel;
            }
        }

        private void FollowHead()
        {
            if (head == null || backpack == null || !backpack.gameObject.activeSelf)
            {
                return;
            }

            var yaw = Quaternion.Euler(0f, head.eulerAngles.y, 0f);
            backpack.SetPositionAndRotation(head.position + yaw * backpackOffset, yaw);
        }
    }
}
