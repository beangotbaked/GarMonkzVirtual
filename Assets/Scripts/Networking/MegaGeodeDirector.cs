namespace GarMonkz.Networking
{
    using System.Collections.Generic;
    using Fusion;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Shared-Mode networked owner of the Co-Op Mega-Geodes (spawned once by the session's master client as a Master
    /// Client Object, like the CaveEventDirector). Every client's pickaxe hit on a geode is sent here with
    /// <see cref="RPC_Hit"/>; the state authority applies the co-op shield rule (2+ players within the window, or both
    /// star weak spots at once), tracks health, breaks and regrow timers, and every client renders that state.
    /// </summary>
    public class MegaGeodeDirector : NetworkBehaviour
    {
        public const int MaxGeodes = 8;

        public static MegaGeodeDirector Instance { get; private set; }

        [Networked, Capacity(MaxGeodes)] public NetworkArray<int> Health => default;
        [Networked, Capacity(MaxGeodes)] public NetworkArray<int> Breaks => default;
        [Networked, Capacity(MaxGeodes)] public NetworkArray<TickTimer> ShieldDown => default;
        [Networked, Capacity(MaxGeodes)] public NetworkArray<TickTimer> Regrow => default;
        [Networked, Capacity(MaxGeodes)] public NetworkArray<NetworkBool> Initialized => default;

        private readonly Dictionary<int, MegaGeodeHitTracker> trackers = new Dictionary<int, MegaGeodeHitTracker>();

        public override void Spawned()
        {
            Instance = this;
            MegaGeode.SendHit = (geode, damage, star) => RPC_Hit(geode, damage, star);
            InitGeodes();
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Instance != this) return;
            Instance = null;
            MegaGeode.SendHit = null;
            foreach (var g in MegaGeode.All) if (g != null) g.ReleaseNetworkState();
        }

        private void InitGeodes()
        {
            if (!HasStateAuthority) return;
            foreach (var g in MegaGeode.All)
            {
                if (g == null || g.Index < 0 || g.Index >= MaxGeodes || Initialized[g.Index]) continue;
                Health.Set(g.Index, g.MaxHealth);
                Initialized.Set(g.Index, true);
            }
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;
            InitGeodes();
            foreach (var g in MegaGeode.All)
            {
                if (g == null || g.Index < 0 || g.Index >= MaxGeodes) continue;
                int i = g.Index;
                if (Health[i] <= 0 && Regrow[i].Expired(Runner))
                {
                    Health.Set(i, g.MaxHealth);
                    Regrow.Set(i, TickTimer.None);
                }
            }
        }

        public override void Render()
        {
            foreach (var g in MegaGeode.All)
            {
                if (g == null || g.Index < 0 || g.Index >= MaxGeodes || !Initialized[g.Index]) continue;
                int i = g.Index;
                g.ApplyNetworkState(Health[i], Breaks[i], ShieldDown[i].RemainingTime(Runner) ?? 0f, Regrow[i].RemainingTime(Runner) ?? 0f);
            }
        }

        /// <summary>A player's pickaxe hit on a geode (star = 0/1 weak spot, -1 none). Applied by the state authority.</summary>
        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_Hit(int geode, int damage, int star, RpcInfo info = default)
        {
            int player = info.Source.IsRealPlayer ? info.Source.PlayerId : Runner.LocalPlayer.PlayerId;
            ApplyHit(geode, player, damage, star);
        }

        /// <summary>State authority only: the co-op shield rule. Returns the damage dealt (0 = blocked, -1 = invalid).</summary>
        public int ApplyHit(int geode, int player, int damage, int star)
        {
            if (!HasStateAuthority || geode < 0 || geode >= MaxGeodes || !Initialized[geode] || Health[geode] <= 0) return -1;
            var g = MegaGeode.ByIndex(geode);
            if (g == null) return -1;
            if (!trackers.TryGetValue(geode, out var t)) trackers[geode] = t = new MegaGeodeHitTracker();
            int dmg = t.Register(player, damage, star, Runner.SimulationTime, g.CoopWindow, g.StarWindow, g.StarComboMultiplier, out int players, out bool viaStars);
            if (dmg > 0)
            {
                int hp = Mathf.Max(0, Health[geode] - dmg);
                Health.Set(geode, hp);
                ShieldDown.Set(geode, TickTimer.CreateFromSeconds(Runner, g.CoopWindow));
                if (hp == 0)
                {
                    Breaks.Set(geode, Breaks[geode] + 1);
                    Regrow.Set(geode, TickTimer.CreateFromSeconds(Runner, g.RegrowSeconds));
                }
            }
            RPC_Feedback(geode, dmg > 0 ? (viaStars ? 2 : 1) : 0, players, dmg);
            return dmg;
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        public void RPC_Feedback(int geode, int result, int players, int damage)
        {
            var g = MegaGeode.ByIndex(geode);
            if (g != null) g.ShowFeedback(result, players, damage);
        }
    }
}
