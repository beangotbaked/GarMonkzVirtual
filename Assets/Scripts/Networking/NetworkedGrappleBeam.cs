namespace GarMonkz.Networking
{
    using Fusion;
    using GarMonkz.Mining;
    using GarMonkz.Shop;
    using UnityEngine;

    /// <summary>
    /// Photon Fusion 2 (Shared Mode) companion for the <see cref="CrystalZipTether"/> gauntlet.
    /// Replicates whether the local owner is currently firing a tether and the world-space anchor
    /// point it latched onto, so every other player in the session sees the glowing crystal beam
    /// shoot out of a teammate's gauntlet in real time.
    ///
    /// The tool works perfectly fine without a network runner — <see cref="Spawned"/> never fires
    /// in that case and the component silently stays idle, with the local <see cref="CrystalZipTether"/>
    /// driving its own beam renderer.
    /// </summary>
    public class NetworkedGrappleBeam : NetworkBehaviour
    {
        [Networked] public NetworkBool Firing { get; set; }
        [Networked] public Vector3 Origin { get; set; }
        [Networked] public Vector3 Anchor { get; set; }

        private CrystalZipTether owner;
        private bool localFiring;
        private Vector3 localAnchor;

        public void BindOwner(CrystalZipTether tether) => owner = tether;

        public override void Spawned()
        {
            if (owner == null) owner = GetComponent<CrystalZipTether>();
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || owner == null) return;
            // The local gauntlet drives the authoritative state; it's cheap to republish each tick so
            // remote clients see the beam origin follow the hand even while the trigger is held down.
            Firing = owner.IsFiring;
            Origin = owner.transform.position;
            Anchor = owner.AnchorPoint;
        }

        public override void Render()
        {
            if (owner == null || HasStateAuthority) return;
            owner.ApplyRemoteBeam(Firing, Origin, Anchor);
        }

        /// <summary>Called by the local gauntlet when it starts firing — publishes anchor immediately on authority.</summary>
        public void OnLocalFire(Vector3 anchor)
        {
            localFiring = true;
            localAnchor = anchor;
            if (!HasStateAuthority || Object == null || !Object.IsValid) return;
            Firing = true;
            Anchor = anchor;
            Origin = owner != null ? owner.transform.position : transform.position;
        }

        public void OnLocalRelease()
        {
            localFiring = false;
            if (!HasStateAuthority || Object == null || !Object.IsValid) return;
            Firing = false;
        }
    }
}
