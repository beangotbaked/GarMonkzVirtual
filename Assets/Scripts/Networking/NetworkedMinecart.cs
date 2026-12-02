namespace GarMonkz.Mining
{
    using Fusion;
    using UnityEngine;

    /// <summary>
    /// Photon Fusion 2 (Shared Mode) networked companion to <see cref="Minecart"/>. Owns three replicated values:
    /// distance along the active track, current speed, and which track (0 = Downbound, 1 = Upbound). Input authority
    /// belongs to whoever most recently seated on the cart, so passengers see the driver's motion immediately while
    /// remote clients lerp smoothly between network ticks (no jitter, no clipping).
    /// </summary>
    [RequireComponent(typeof(Minecart))]
    public class NetworkedMinecart : NetworkBehaviour
    {
        [Networked] public float NetDistance { get; set; }
        [Networked] public float NetSpeed { get; set; }
        [Networked] public int NetTrackDir { get; set; }

        private Minecart cart;
        private float interpDistance;
        private float interpSpeed;

        public bool IsReady => Object != null && Object.IsValid;

        private void Awake()
        {
            cart = GetComponent<Minecart>();
        }

        public override void Spawned()
        {
            if (cart == null) cart = GetComponent<Minecart>();
            NetDistance = cart.Distance;
            NetSpeed = cart.Speed;
            NetTrackDir = (int)cart.TrackDir;
            interpDistance = NetDistance;
            interpSpeed = NetSpeed;
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || cart == null) return;
            // Driver (the client with state authority in Shared Mode) publishes the cart's authoritative physics.
            NetDistance = cart.Distance;
            NetSpeed = cart.Speed;
            NetTrackDir = (int)cart.TrackDir;
        }

        public override void Render()
        {
            if (cart == null || HasStateAuthority) return;
            // Smoothly follow the authoritative state so passengers never see the cart jitter.
            interpDistance = Mathf.Lerp(interpDistance, NetDistance, Time.deltaTime * 12f);
            interpSpeed    = Mathf.Lerp(interpSpeed,    NetSpeed,    Time.deltaTime * 12f);
            cart.ApplyNetworkedState(interpDistance, interpSpeed, NetTrackDir);
        }

        /// <summary>Pushes a one-shot state (e.g. a direction swap) from the driving client immediately.</summary>
        public void PushState(float distance, float speed, int trackDir)
        {
            if (!HasStateAuthority || !IsReady) return;
            NetDistance = distance;
            NetSpeed = speed;
            NetTrackDir = trackDir;
        }

        /// <summary>Tries to take state authority (Shared Mode) so this client becomes the cart's driver.</summary>
        public void RequestInputAuthority()
        {
            if (Object == null || !Object.IsValid || Runner == null) return;
            if (HasStateAuthority) return;
            Object.RequestStateAuthority();
        }
    }
}
