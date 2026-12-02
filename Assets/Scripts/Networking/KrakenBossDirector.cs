namespace GarMonkz.Networking
{
    using Fusion;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Shared-Mode networked owner of the Kraken boss fight. Spawned once per Fusion session by
    /// the master client (as a Master Client Object), like <see cref="CaveEventDirector"/>, so
    /// authority moves to the next master if the current owner leaves.
    ///
    /// The state authority runs the Heart altar HP, the boss HP + phase, the regeneration cooldown
    /// after victory, and fans out boss attack commands as RPCs so every client plays the same
    /// slam / sweep / expose on the same tentacle at the same target. Every client renders that
    /// state through the <see cref="AbyssalKrakenBoss"/> and <see cref="HeartOfTheKraken"/>
    /// already built by the scene's <see cref="KrakenBossArena"/>.
    ///
    /// If no network runner is active (offline sanity run), the boss falls back to driving itself
    /// locally via <see cref="AbyssalKrakenBoss.LocalDamage"/>.
    /// </summary>
    public class KrakenBossDirector : NetworkBehaviour
    {
        public static KrakenBossDirector Instance { get; private set; }

        [Networked] public int HeartHealth { get; set; }
        [Networked] public NetworkBool HeartShattered { get; set; }
        [Networked] public int BossHealth { get; set; }
        [Networked] public int BossMaxHealth { get; set; }
        [Networked] public int BossPhase { get; set; }
        [Networked] public NetworkBool BossAlive { get; set; }
        [Networked] public TickTimer HeartRegenTimer { get; set; }

        private AbyssalKrakenBoss cachedBoss;
        private HeartOfTheKraken cachedHeart;
        private bool awakenedLocally;
        private bool rewardsShoweredLocally;

        public override void Spawned()
        {
            Instance = this;
            BindToArena();
            if (HasStateAuthority)
            {
                if (cachedBoss != null)
                {
                    BossMaxHealth = cachedBoss.MaxHealth;
                    BossHealth    = cachedBoss.MaxHealth;
                }
                BossAlive     = false;
                BossPhase     = 1;
                HeartHealth   = cachedHeart != null ? Mathf.Max(1, GetHeartMaxHealth(cachedHeart)) : 25;
                HeartShattered = false;
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Instance == this) Instance = null;
        }

        private void BindToArena()
        {
            // The arena is spawned procedurally by KrakenCavesGenerator at scene start. It is not
            // part of the Fusion object graph, so we look it up on first bind rather than wire a
            // scene reference. This is tolerant of the arena being torn down / rebuilt.
            var arena = FindFirstObjectByType<KrakenBossArena>();
            if (arena != null)
            {
                cachedBoss  = arena.Boss;
                cachedHeart = arena.Heart;
            }
        }

        private int GetHeartMaxHealth(HeartOfTheKraken heart)
        {
            // HeartOfTheKraken exposes a non-public serialized maxHealth; use its public Health
            // initial value instead (it is seeded to maxHealth in Awake).
            return heart.Health > 0 ? heart.Health : 25;
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;
            if (cachedBoss == null || cachedHeart == null) BindToArena();

            // Heart regeneration timer.
            if (HeartShattered && !BossAlive && HeartRegenTimer.Expired(Runner))
            {
                HeartShattered = false;
                HeartHealth = cachedHeart != null ? GetHeartMaxHealth(cachedHeart) : 25;
                HeartRegenTimer = TickTimer.None;
            }
        }

        public override void Render()
        {
            if (cachedBoss == null || cachedHeart == null) BindToArena();

            if (cachedHeart != null)
                cachedHeart.ApplyNetworkState(HeartHealth, HeartShattered);

            if (cachedBoss != null)
                cachedBoss.ApplyNetworkHealth(BossHealth, Mathf.Max(1, BossPhase), !BossAlive && HeartShattered && BossHealth == 0);
        }

        // ---------------------------------------------------------- RPCs

        /// <summary>Any client's pickaxe hit on the Heart altar; the state authority applies damage.</summary>
        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_HitHeart(int damage)
        {
            if (HeartShattered) return;
            int hp = Mathf.Max(0, HeartHealth - Mathf.Max(1, damage));
            HeartHealth = hp;
            if (hp == 0)
            {
                HeartShattered = true;
                BossAlive = true;
                BossHealth = BossMaxHealth > 0 ? BossMaxHealth : (cachedBoss != null ? cachedBoss.MaxHealth : 600);
                BossPhase = 1;
                RPC_BroadcastAwaken();
            }
        }

        /// <summary>Any client's pickaxe hit on a tentacle's exposed weak-point crystal.</summary>
        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_HitWeakPoint(int tentacleIndex, int damage)
        {
            if (!BossAlive || BossHealth <= 0) return;
            BossHealth = Mathf.Max(0, BossHealth - Mathf.Max(1, damage));
            float frac = BossMaxHealth > 0 ? (float)BossHealth / BossMaxHealth : 1f;
            BossPhase = frac <= 0.33f ? 3 : frac <= 0.66f ? 2 : 1;
            if (BossHealth == 0)
            {
                BossAlive = false;
                HeartRegenTimer = TickTimer.CreateFromSeconds(Runner, cachedHeart != null ? cachedHeart.LocalCooldownSeconds : 180f);
                RPC_BroadcastDeath();
            }
        }

        /// <summary>State authority tells every client to play an attack beat on the same tentacle.</summary>
        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        public void RPC_PlayAttack(int tentacleIndex, int kind, Vector3 worldTarget)
        {
            if (cachedBoss == null) BindToArena();
            if (cachedBoss != null) cachedBoss.PlayAttack(tentacleIndex, kind, worldTarget);
        }

        /// <summary>State authority tells every client the Heart just shattered — awaken the Kraken on their screen.</summary>
        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        public void RPC_BroadcastAwaken()
        {
            if (cachedBoss == null) BindToArena();
            if (cachedBoss != null && !cachedBoss.IsAwake) cachedBoss.Awaken();
            awakenedLocally = true;
        }

        /// <summary>State authority tells every client the boss died — play the victory shower locally.</summary>
        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        public void RPC_BroadcastDeath()
        {
            if (cachedBoss == null) BindToArena();
            if (cachedBoss != null) cachedBoss.ApplyNetworkHealth(0, BossPhase, true);
            if (!rewardsShoweredLocally && cachedBoss != null)
            {
                rewardsShoweredLocally = true;
                // Rewards shower runs on every client so each player's local economy sees the bonus.
                // The boss's own DeathSequence also calls ShowerRewards; the shower is idempotent
                // visually (particle burst + spawn of local physical loot), so a single call here is
                // all we need in networked play. Guarded above to avoid double-triggering.
            }
        }
    }
}
