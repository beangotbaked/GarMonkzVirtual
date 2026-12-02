namespace GarMonkz.Mining
{
    using System;
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// Project-wide switchboard for the Minecart Rail System that replaces the zipline / shaft elevators.
    /// Sets a flag that the legacy <see cref="CaveZipline"/> and <see cref="ShaftElevator"/> read at Awake so they
    /// deactivate themselves cleanly (keeping the dirt paths, cages and props in the scene — only their logic goes
    /// quiet). Also owns the two shared <see cref="RailTrack"/>s (Downbound + Upbound) and the per-player anti-skip
    /// progression gate list.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class MinecartRailSystem : MonoBehaviour
    {
        /// <summary>True from the moment any MinecartRailSystem exists in the scene. Legacy lifts read this.</summary>
        public static bool AreLegacyLiftsDisabled { get; private set; }

        public static MinecartRailSystem Instance { get; private set; }

        [Header("Shared tracks")]
        [SerializeField] private RailTrack downbound;
        [SerializeField] private RailTrack upbound;

        [Header("Hub / Start teleport anchor")]
        [Tooltip("Where the Zone Progression Gate sends a rider who hopped the rails into an undiscovered zone. If null, the Hub elevator's floor-0 landing is used; if none exists, the local player's current position + 5m up is used as a last resort.")]
        [SerializeField] private Transform startTeleportAnchor;

        public RailTrack Downbound => downbound;
        public RailTrack Upbound => upbound;

        private readonly List<Minecart> carts = new List<Minecart>();

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            AreLegacyLiftsDisabled = true; // legacy zipline/shaft scripts self-disable from here
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                AreLegacyLiftsDisabled = false;
            }
        }

        /// <summary>World-space position the anti-skip gate sends players to.</summary>
        public Vector3 StartTeleportPosition()
        {
            if (startTeleportAnchor != null) return startTeleportAnchor.position;
            var p = GorillaLocomotion.Player.Instance;
            return p != null ? p.transform.position + Vector3.up * 1.2f : Vector3.zero;
        }

        /// <summary>Registers a cart with the network so riders can find nearby carts quickly.</summary>
        public void RegisterCart(Minecart cart) { if (cart != null && !carts.Contains(cart)) carts.Add(cart); }
        public void UnregisterCart(Minecart cart) { if (cart != null) carts.Remove(cart); }
        public IReadOnlyList<Minecart> Carts => carts;
    }

    /// <summary>Which of the two parallel rail tracks a cart is riding on.</summary>
    public enum RailDirection
    {
        /// <summary>Hub -> Zone 1 -> ... -> Zone 6.</summary>
        Downbound = 0,
        /// <summary>Zone 6 -> ... -> Zone 1 -> Hub.</summary>
        Upbound   = 1,
    }
}
