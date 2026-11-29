namespace GarMonkz.Networking
{
    using Fusion;
    using GarMonkz.Mining;

    /// <summary>
    /// Leaderboard stats on each NetworkPlayerPrefab: the owner writes its name, Money and PickaxeTier;
    /// every client reads them to rank connected players on the Hub Leaderboard.
    /// </summary>
    public class NetworkPlayerStats : NetworkBehaviour
    {
        [Networked, Capacity(16)] public NetworkString<_16> PlayerName { get; set; }
        [Networked] public int Money { get; set; }
        [Networked] public int PickaxeTier { get; set; }

        public bool IsLocalPlayer => Object != null && Object.IsValid && Object.HasStateAuthority;

        public override void Spawned() => Push();
        public override void FixedUpdateNetwork() => Push();

        private void Push()
        {
            if (!HasStateAuthority) return;
            var economy = PlayerEconomyManager.Instance;
            var progress = PlayerProgress.Instance;
            if (progress != null && PlayerName.ToString() != progress.PlayerName) PlayerName = progress.PlayerName;
            if (economy == null) return;
            if (Money != economy.Money) Money = economy.Money;
            if (PickaxeTier != economy.PickaxeTier) PickaxeTier = economy.PickaxeTier;
        }
    }
}
