namespace GarMonkz.Networking
{
    using Fusion;
    using GarMonkz.Cosmetics;
    using UnityEngine;

    /// <summary>
    /// Shares the owner's look with everyone: fur colour, worn hat and player name (from <see cref="CosmeticsSave"/>
    /// and PlayerProgress). Every client applies them to the avatar's <see cref="GorillaAvatarVisual"/>; remote avatars
    /// show a floating name tag. The owner's own networked avatar stays hidden (NetworkPlayerRigSync) - the owner sees
    /// themselves through the LocalGorillaAvatar instead.
    /// </summary>
    public class NetworkGorillaAppearance : NetworkBehaviour
    {
        [Networked] public Color FurColor { get; set; }
        [Networked] public int EquippedHatIndex { get; set; }
        [Networked] public NetworkString<_16> PlayerName { get; set; }

        /// <summary>Shared flag: the owner of this avatar is currently seated on the Cosmetic Outpost throne.</summary>
        [Networked] public NetworkBool SeatedOnOutpostThrone { get; set; }

        [SerializeField] private GorillaAvatarVisual visual;

        public override void Spawned()
        {
            if (visual == null) visual = GetComponentInChildren<GorillaAvatarVisual>(true);
            if (HasStateAuthority) CopyFromLocal();
            if (visual != null) visual.showNameTag = !HasStateAuthority;
            Apply();
        }

        public override void FixedUpdateNetwork()
        {
            if (HasStateAuthority) CopyFromLocal();
        }

        public override void Render() => Apply();

        private void CopyFromLocal()
        {
            var fur = CosmeticsSave.FurColor;
            if (FurColor != fur) FurColor = fur;
            int hat = CosmeticsSave.EquippedHat;
            if (EquippedHatIndex != hat) EquippedHatIndex = hat;
            var n = CosmeticsSave.PlayerName;
            if (PlayerName.ToString() != n) PlayerName = n;
            bool seated = LocalSeatState.SeatedOnOutpostThrone;
            if (SeatedOnOutpostThrone != seated) SeatedOnOutpostThrone = seated;
        }

        private void Apply()
        {
            if (visual == null) return;
            var fur = FurColor; if (fur.a <= 0f) fur = CosmeticsSave.FurColors[0].color; // not yet replicated
            visual.SetFur(fur);
            visual.SetHat(Mathf.Clamp(EquippedHatIndex, 0, CosmeticsSave.Hats.Length - 1));
            visual.SetName(PlayerName.ToString());
        }
    }
}
