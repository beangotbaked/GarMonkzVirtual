namespace GarMonkz.Networking
{
    using Fusion;
    using GarMonkz.Events;
    using UnityEngine;

    /// <summary>
    /// Shared-Mode networked owner of the rare cave events. Spawned once by the session's master client and marked
    /// as a Master Client Object, so authority moves to the next master if that player leaves. The state authority
    /// runs the Golden Meteor (~4 min) and Prismatic Rift (~12 min) timers, picks the spawn point and holds the
    /// shared crystal HP; every client renders that state through the local CaveEventManager.
    /// </summary>
    public class CaveEventDirector : NetworkBehaviour
    {
        public static CaveEventDirector Instance { get; private set; }

        [Networked] public TickTimer NextMeteor { get; set; }
        [Networked] public TickTimer NextRift { get; set; }
        [Networked] public TickTimer MeteorExpire { get; set; }
        [Networked] public TickTimer RiftExpire { get; set; }
        [Networked] public NetworkBool MeteorActive { get; set; }
        [Networked] public NetworkBool RiftActive { get; set; }
        [Networked] public int MeteorPoint { get; set; }
        [Networked] public int RiftPoint { get; set; }
        [Networked] public int MeteorHP { get; set; }
        [Networked] public int RiftHP { get; set; }
        [Networked] public int MeteorSerial { get; set; }
        [Networked] public int RiftSerial { get; set; }

        private CaveEventManager Manager => CaveEventManager.Instance;

        public override void Spawned()
        {
            Instance = this;
            if (HasStateAuthority && Manager != null)
            {
                if (!MeteorActive && !NextMeteor.IsRunning) NextMeteor = TickTimer.CreateFromSeconds(Runner, Manager.Settings(CaveEventKind.GoldenMeteor).intervalSeconds);
                if (!RiftActive && !NextRift.IsRunning) NextRift = TickTimer.CreateFromSeconds(Runner, Manager.Settings(CaveEventKind.PrismaticRift).intervalSeconds);
            }
            if (Manager != null) Manager.AttachDirector(this);
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Instance == this) Instance = null;
            if (Manager != null) Manager.DetachDirector(this);
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || Manager == null) return;

            // Golden Meteor
            if (!MeteorActive && NextMeteor.Expired(Runner)) StartEvent(CaveEventKind.GoldenMeteor);
            else if (MeteorActive && (MeteorHP <= 0 || MeteorExpire.Expired(Runner))) EndEvent(CaveEventKind.GoldenMeteor);

            // Prismatic Rift Titan
            if (!RiftActive && NextRift.Expired(Runner)) StartEvent(CaveEventKind.PrismaticRift);
            else if (RiftActive && (RiftHP <= 0 || RiftExpire.Expired(Runner))) EndEvent(CaveEventKind.PrismaticRift);
        }

        public override void Render()
        {
            if (Manager == null) return;
            Manager.ApplyState(CaveEventKind.GoldenMeteor, MeteorActive, MeteorPoint, MeteorHP, MeteorSerial);
            Manager.ApplyState(CaveEventKind.PrismaticRift, RiftActive, RiftPoint, RiftHP, RiftSerial);
        }

        private void StartEvent(CaveEventKind k)
        {
            var s = Manager.Settings(k);
            int point = Random.Range(0, Manager.PointCount(k));
            if (k == CaveEventKind.GoldenMeteor)
            {
                MeteorPoint = point; MeteorHP = s.maxHealth; MeteorExpire = TickTimer.CreateFromSeconds(Runner, s.durationSeconds);
                MeteorSerial++; MeteorActive = true; NextMeteor = TickTimer.None;
            }
            else
            {
                RiftPoint = point; RiftHP = s.maxHealth; RiftExpire = TickTimer.CreateFromSeconds(Runner, s.durationSeconds);
                RiftSerial++; RiftActive = true; NextRift = TickTimer.None;
            }
        }

        private void EndEvent(CaveEventKind k)
        {
            var s = Manager.Settings(k);
            if (k == CaveEventKind.GoldenMeteor) { MeteorActive = false; NextMeteor = TickTimer.CreateFromSeconds(Runner, s.intervalSeconds); }
            else { RiftActive = false; NextRift = TickTimer.CreateFromSeconds(Runner, s.intervalSeconds); }
        }

        public float SecondsUntil(CaveEventKind k)
        {
            if (Runner == null) return 0f;
            var t = k == CaveEventKind.GoldenMeteor ? NextMeteor : NextRift;
            return t.RemainingTime(Runner) ?? 0f;
        }

        /// <summary>Any client's pickaxe hit on the shared event crystal; the state authority applies it.</summary>
        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_Hit(int kind, int damage)
        {
            if (kind == (int)CaveEventKind.GoldenMeteor) { if (MeteorActive) MeteorHP = Mathf.Max(0, MeteorHP - damage); }
            else if (RiftActive) RiftHP = Mathf.Max(0, RiftHP - damage);
        }

        /// <summary>Starts an event right away (testing / admin).</summary>
        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_ForceStart(int kind)
        {
            if (kind == (int)CaveEventKind.GoldenMeteor) { if (!MeteorActive) NextMeteor = TickTimer.CreateFromTicks(Runner, 1); }
            else if (!RiftActive) NextRift = TickTimer.CreateFromTicks(Runner, 1);
        }
    }
}
