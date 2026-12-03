namespace GarMonkz.Networking
{
    using Fusion;
    using GarMonkz.Cosmetics;
    using GarMonkz.Mining;
    using GarMonkz.Survival;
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

        /// <summary>Shoulder pet ID replicated to all clients (0 = none, 1 = Crystal Golem, 2 = Baby Kraken).</summary>
        [Networked] public int EquippedPetId { get; set; }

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
            int pet = GarMonkz.Cosmetics.ShoulderPetSave.EquippedPet;
            if (EquippedPetId != pet) EquippedPetId = pet;
        }

        private void Apply()
        {
            if (visual == null) return;
            var fur = FurColor; if (fur.a <= 0f) fur = CosmeticsSave.FurColors[0].color; // not yet replicated
            visual.SetFur(fur);
            visual.SetHat(Mathf.Clamp(EquippedHatIndex, 0, CosmeticsSave.Hats.Length - 1));
            visual.SetName(PlayerName.ToString());
            visual.SetPet(Mathf.Clamp(EquippedPetId, 0, GarMonkz.Cosmetics.ShoulderPetSave.Pets.Length - 1));
        }

        // ------------------------------------------------------------------ Owner-only remote teleport
        //
        // BeanGotBaked's Teleport tab calls RPC_TeleportToLocation on each selected player's NetworkGorillaAppearance.
        // RpcSources.All + RpcTargets.StateAuthority means only the authoritative client for that avatar (i.e. the
        // target player themselves) actually runs the receive handler, so only that player's local rig moves. The
        // receiver double-checks that the sender's display name matches RoomSettingsPanel.OwnerName; any player who
        // tries to send the RPC without being BeanGotBaked is silently ignored. The sender's PlayerName is looked up
        // from their NetworkGorillaAppearance via info.Source, so a client cannot simply spoof a name string.

        /// <summary>
        /// Teleport this avatar's local player to <paramref name="locationId"/>. Only honored when the sender's
        /// networked PlayerName matches <see cref="RoomSettingsPanel.OwnerName"/>.
        /// </summary>
        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_TeleportToLocation(int locationId, int playerIndex, RpcInfo info = default)
        {
            if (!IsSenderOwner(info)) return;
            if (!HasStateAuthority) return; // only the target player applies it

            var loc = (TeleportLocation)locationId;
            var pos = TeleportDestinationAnchor.ResolvePosition(loc, Mathf.Max(0, playerIndex));
            SafeTeleportLocalRig(pos);
            MiningFeedback.Play(MiningSound.Whoosh, pos, 0.85f);
            MiningFeedback.Play(MiningSound.Chime, pos, 0.5f, 1.3f);
            MiningFeedback.HapticBoth(0.5f, 0.2f);
        }

        /// <summary>True if the RPC source is the local-session "BeanGotBaked" owner (name matched from their networked appearance).</summary>
        private bool IsSenderOwner(RpcInfo info)
        {
            if (Runner == null) return false;
            var source = info.Source;
            if (!source.IsRealPlayer) return false;
            foreach (var a in FindObjectsByType<NetworkGorillaAppearance>(FindObjectsSortMode.None))
            {
                if (a == null || a.Object == null) continue;
                if (a.Object.StateAuthority != source) continue;
                return string.Equals((a.PlayerName.ToString() ?? string.Empty).Trim(), RoomSettingsPanel.OwnerName,
                    System.StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }

        /// <summary>Moves the owning client's whole Gorilla rig to <paramref name="position"/> and resets its motion.</summary>
        private static void SafeTeleportLocalRig(Vector3 position)
        {
            // PlayerHealth is the project's standard "teleport me" surface; use it whenever it exists so damage
            // flashes and spawn protection fire correctly, and release anything the hands were carrying first so a
            // held dynamite / chunk doesn't get dragged through a wall.
            var health = PlayerHealth.Local;
            var player = GorillaLocomotion.Player.Instance;
            if (player != null)
            {
                foreach (var hand in new[] { player.leftHandFollower, player.rightHandFollower })
                {
                    var h = hand != null ? hand.GetComponent<GorillaHand>() : null;
                    if (h != null) h.ReleaseHeld();
                }
            }
            if (health != null && !health.IsDead) { health.TeleportTo(position); return; }
            if (player == null) return;
            var body = player.GetComponent<Rigidbody>();
            var offset = position - player.transform.position;
            if (body != null) { body.position = position; body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            player.transform.position = position;
            if (player.leftHandFollower != null) player.leftHandFollower.position += offset;
            if (player.rightHandFollower != null) player.rightHandFollower.position += offset;
            Physics.SyncTransforms();
            player.InitializeValues();
        }
    }
}
