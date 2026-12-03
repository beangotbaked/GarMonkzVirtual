namespace GarMonkz.Networking
{
    using System.Collections.Generic;
    using Fusion;
    using GarMonkz.KingOfTheHill;
    using UnityEngine;

    /// <summary>
    /// Shared-Mode networked owner of the King of the Hill game mode. Spawned once per Fusion session by the
    /// master client (as a Master Client Object), so authority moves to the next master if the current owner
    /// leaves. The state authority holds:
    /// <list type="bullet">
    ///   <item>The current <see cref="Phase"/> (Waiting / Countdown / Live / Ending).</item>
    ///   <item>The configured match duration and <see cref="KothModifier"/> (writable only by the host, i.e.
    ///   the lowest <see cref="PlayerRef.RawEncoded"/> in <see cref="NetworkRunner.ActivePlayers"/> — in
    ///   Fusion Shared Mode players are assigned refs in join order, so the lowest one still connected has
    ///   been in the lobby the longest; if they leave, the next-lowest naturally becomes host on the next
    ///   tick, which is also what the UI reads).</item>
    ///   <item>The round timer and per-player point tally — points accrue once per tick while that player is
    ///   inside the Hill zone (reported from each client via <see cref="RPC_ReportInHill"/>).</item>
    /// </list>
    /// If no Fusion runner is active, <see cref="KingOfTheHillSystem"/> falls back to a local-only simulation
    /// so solo play still works.
    /// </summary>
    public class KothDirector : NetworkBehaviour
    {
        public static KothDirector Instance { get; private set; }

        public enum Phase { Waiting = 0, Countdown = 1, Live = 2, Ending = 3 }

        [Networked] public int PhaseId { get; set; }
        [Networked] public int ModifierId { get; set; }
        [Networked] public float MatchDurationSeconds { get; set; }
        [Networked] public TickTimer PhaseTimer { get; set; }
        [Networked] public PlayerRef Leader { get; set; }
        [Networked] public PlayerRef Winner { get; set; }

        /// <summary>Points tally per player (ring-buffered by PlayerRef.PlayerId, capacity 20 = <see cref="FusionConnectionManager.MaxPlayers"/>).</summary>
        [Networked, Capacity(20)] public NetworkArray<int> Scores => default;
        /// <summary>Which player refs are present in the tally (parallel to Scores).</summary>
        [Networked, Capacity(20)] public NetworkArray<PlayerRef> ScoreRefs => default;

        // Local accumulators: each client posts "I'm in the hill this tick" to the authority via RPC, which
        // increments the matching score slot. A small debounce keeps the RPC traffic bounded (~2 Hz).
        private float nextInHillReport;
        private const float ReportPeriod = 0.5f;

        public override void Spawned()
        {
            Instance = this;
            if (HasStateAuthority)
            {
                PhaseId = (int)Phase.Waiting;
                ModifierId = (int)KothModifier.Normal;
                MatchDurationSeconds = 120f;
                for (int i = 0; i < Scores.Length; i++) Scores.Set(i, 0);
                for (int i = 0; i < ScoreRefs.Length; i++) ScoreRefs.Set(i, PlayerRef.None);
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Instance == this) Instance = null;
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;
            var phase = (Phase)PhaseId;

            if (phase == Phase.Countdown && PhaseTimer.Expired(Runner))
            {
                BeginLive();
            }
            else if (phase == Phase.Live)
            {
                if (PhaseTimer.Expired(Runner)) EndMatch();
                else RecomputeLeader();
            }
            else if (phase == Phase.Ending && PhaseTimer.Expired(Runner))
            {
                ResetToWaiting();
            }
        }

        // ---------------------------------------------------------- Host authority
        /// <summary>True if <paramref name="src"/> is the longest-tenured player still in the session (lowest PlayerRef).</summary>
        public bool IsHost(PlayerRef src)
        {
            if (Runner == null) return false;
            var smallest = PlayerRef.None;
            foreach (var p in Runner.ActivePlayers)
            {
                if (!p.IsRealPlayer) continue;
                if (smallest == PlayerRef.None || p.RawEncoded < smallest.RawEncoded) smallest = p;
            }
            return smallest == src;
        }

        /// <summary>Convenience for local scripts (returns LocalPlayer when it matches).</summary>
        public bool LocalIsHost() => Runner != null && IsHost(Runner.LocalPlayer);

        public PlayerRef CurrentHost()
        {
            if (Runner == null) return PlayerRef.None;
            var smallest = PlayerRef.None;
            foreach (var p in Runner.ActivePlayers)
            {
                if (!p.IsRealPlayer) continue;
                if (smallest == PlayerRef.None || p.RawEncoded < smallest.RawEncoded) smallest = p;
            }
            return smallest;
        }

        public int ActivePlayerCount()
        {
            if (Runner == null) return 0;
            int n = 0; foreach (var _ in Runner.ActivePlayers) n++; return n;
        }

        // ---------------------------------------------------------- Host configuration RPCs
        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_SetDuration(float seconds, RpcInfo info = default)
        {
            if (!IsHost(info.Source)) return;
            if ((Phase)PhaseId != Phase.Waiting) return;
            MatchDurationSeconds = Mathf.Clamp(seconds, 30f, 600f);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_SetModifier(int modifierId, RpcInfo info = default)
        {
            if (!IsHost(info.Source)) return;
            if ((Phase)PhaseId != Phase.Waiting) return;
            ModifierId = Mathf.Clamp(modifierId, 0, (int)KothModifier.SlipperyIce);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_StartMatch(RpcInfo info = default)
        {
            if (!IsHost(info.Source)) return;
            if ((Phase)PhaseId != Phase.Waiting) return;
            BeginCountdown(countdownSeconds: 4f);
        }

        /// <summary>Automatic pre-match trigger — any client requests this; authority starts the countdown
        /// if at least two players are present and nobody has started a manual countdown yet.</summary>
        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_RequestAutoStart(RpcInfo info = default)
        {
            if ((Phase)PhaseId != Phase.Waiting) return;
            if (ActivePlayerCount() < 2) return;
            BeginCountdown(countdownSeconds: 10f);
        }

        /// <summary>Each client reports whether its local player is inside the hill at this moment. The
        /// authority turns those reports into score ticks.</summary>
        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ReportInHill(RpcInfo info = default)
        {
            if ((Phase)PhaseId != Phase.Live) return;
            int slot = SlotFor(info.Source, create: true);
            if (slot < 0) return;
            // Each report = ReportPeriod seconds of hill time → ReportPeriod points.
            Scores.Set(slot, Scores.Get(slot) + Mathf.RoundToInt(ReportPeriod * 10f));
        }

        // ---------------------------------------------------------- Authority state transitions
        private void BeginCountdown(float countdownSeconds)
        {
            PhaseId = (int)Phase.Countdown;
            PhaseTimer = TickTimer.CreateFromSeconds(Runner, countdownSeconds);
        }

        private void BeginLive()
        {
            PhaseId = (int)Phase.Live;
            PhaseTimer = TickTimer.CreateFromSeconds(Runner, MatchDurationSeconds);
            for (int i = 0; i < Scores.Length; i++) Scores.Set(i, 0);
            for (int i = 0; i < ScoreRefs.Length; i++) ScoreRefs.Set(i, PlayerRef.None);
            Leader = PlayerRef.None;
            Winner = PlayerRef.None;
        }

        private void EndMatch()
        {
            Winner = ComputeTopPlayer();
            PhaseId = (int)Phase.Ending;
            PhaseTimer = TickTimer.CreateFromSeconds(Runner, 8f);
        }

        private void ResetToWaiting()
        {
            PhaseId = (int)Phase.Waiting;
            PhaseTimer = TickTimer.None;
            for (int i = 0; i < Scores.Length; i++) Scores.Set(i, 0);
            for (int i = 0; i < ScoreRefs.Length; i++) ScoreRefs.Set(i, PlayerRef.None);
            Leader = PlayerRef.None;
            Winner = PlayerRef.None;
        }

        private void RecomputeLeader()
        {
            PlayerRef best = PlayerRef.None;
            int bestScore = -1;
            for (int i = 0; i < Scores.Length; i++)
            {
                if (ScoreRefs.Get(i) == PlayerRef.None) continue;
                int s = Scores.Get(i);
                if (s > bestScore) { bestScore = s; best = ScoreRefs.Get(i); }
            }
            Leader = best;
        }

        private PlayerRef ComputeTopPlayer()
        {
            PlayerRef best = PlayerRef.None;
            int bestScore = -1;
            for (int i = 0; i < Scores.Length; i++)
            {
                if (ScoreRefs.Get(i) == PlayerRef.None) continue;
                int s = Scores.Get(i);
                if (s > bestScore) { bestScore = s; best = ScoreRefs.Get(i); }
            }
            return best;
        }

        private int SlotFor(PlayerRef p, bool create)
        {
            for (int i = 0; i < ScoreRefs.Length; i++) if (ScoreRefs.Get(i) == p) return i;
            if (!create) return -1;
            for (int i = 0; i < ScoreRefs.Length; i++)
            {
                if (ScoreRefs.Get(i) == PlayerRef.None)
                {
                    ScoreRefs.Set(i, p);
                    Scores.Set(i, 0);
                    return i;
                }
            }
            return -1;
        }

        // ---------------------------------------------------------- Read helpers for the local UI
        public int ScoreOf(PlayerRef p)
        {
            for (int i = 0; i < ScoreRefs.Length; i++) if (ScoreRefs.Get(i) == p) return Scores.Get(i);
            return 0;
        }

        public float PhaseTimeRemaining()
        {
            return Mathf.Max(0f, PhaseTimer.RemainingTime(Runner) ?? 0f);
        }

        // ---------------------------------------------------------- Local tick-reporter
        /// <summary>Called by <see cref="KingOfTheHillSystem"/> every frame; posts "in hill" reports while live.</summary>
        public void LocalTick(bool isLocalInHill)
        {
            if (Runner == null || !Runner.IsRunning) return;
            if ((Phase)PhaseId != Phase.Live) return;
            if (!isLocalInHill) return;
            if (Time.unscaledTime < nextInHillReport) return;
            nextInHillReport = Time.unscaledTime + ReportPeriod;
            RPC_ReportInHill();
        }
    }
}
