namespace GarMonkz.Networking
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// Drop one of these on a Transform anywhere in the scene to register it as a safe teleport spawn point for a
    /// named <see cref="TeleportLocation"/>. The Rooms &amp; Settings panel's owner-only Teleport tab looks up these
    /// anchors by location and teleports the selected players to the anchor's world position.
    ///
    /// If several anchors share the same <see cref="TeleportLocation"/>, the panel distributes the selected players
    /// across them so they land in a small ring at the destination rather than on top of each other. If none is
    /// registered for a location, the teleport falls back to a best-effort reference point (<see cref="FallbackFor"/>)
    /// and the Mine Shop / Hub <see cref="MinecartRailSystem.StartTeleportPosition"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public class TeleportDestinationAnchor : MonoBehaviour
    {
        [SerializeField] private TeleportLocation location;
        [Tooltip("Lateral spread (metres) added to each additional player so they don't stack on the exact same point.")]
        [SerializeField, Range(0f, 3f)] private float spreadRadius = 0.9f;

        public TeleportLocation Location => location;
        public float SpreadRadius => spreadRadius;

        private static readonly Dictionary<TeleportLocation, List<TeleportDestinationAnchor>> Registry =
            new Dictionary<TeleportLocation, List<TeleportDestinationAnchor>>();

        private void OnEnable()
        {
            if (!Registry.TryGetValue(location, out var list))
            {
                list = new List<TeleportDestinationAnchor>();
                Registry[location] = list;
            }
            if (!list.Contains(this)) list.Add(this);
        }

        private void OnDisable()
        {
            if (Registry.TryGetValue(location, out var list)) list.Remove(this);
        }

        /// <summary>True if at least one anchor is registered for the given location.</summary>
        public static bool IsRegistered(TeleportLocation loc)
        {
            return Registry.TryGetValue(loc, out var list) && list.Count > 0 && list[0] != null;
        }

        /// <summary>
        /// Returns a safe world-space landing point for <paramref name="loc"/>. When several anchors are registered,
        /// <paramref name="playerIndex"/> picks between them (so each selected player lands at a slightly different
        /// spot) and the anchor's <see cref="SpreadRadius"/> offsets them further apart.
        /// </summary>
        public static Vector3 ResolvePosition(TeleportLocation loc, int playerIndex)
        {
            if (Registry.TryGetValue(loc, out var list) && list.Count > 0)
            {
                // Drop any destroyed anchors first.
                for (int i = list.Count - 1; i >= 0; i--) if (list[i] == null) list.RemoveAt(i);
                if (list.Count > 0)
                {
                    var anchor = list[playerIndex % list.Count];
                    if (anchor != null)
                    {
                        float ring = anchor.spreadRadius * (playerIndex / Mathf.Max(1, list.Count));
                        if (ring > 0.001f)
                        {
                            // Golden-angle offset so consecutive players spread around the point instead of in a line.
                            float ang = playerIndex * 137.508f * Mathf.Deg2Rad;
                            var offset = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * ring;
                            return anchor.transform.position + offset;
                        }
                        return anchor.transform.position;
                    }
                }
            }
            return FallbackFor(loc);
        }

        /// <summary>
        /// A reasonable fallback world position when no <see cref="TeleportDestinationAnchor"/> is wired up for a
        /// location. These are intentionally forgiving (above the world's floor, inside the local player's safe zone)
        /// so that teleporting without anchors never strands a player inside solid geometry.
        /// </summary>
        public static Vector3 FallbackFor(TeleportLocation loc)
        {
            // The mines were moved ~1500m straight down; see WorldLayout.MinesOffsetY. The three Kraken zones and the
            // boss arena are even deeper. The specific coordinates below only kick in if the scene is missing an
            // anchor for that location: in that case we aim for a position comfortably above the known floor so the
            // player drops into empty air and the ground spawn resolves them safely.
            const float mines = GarMonkz.Mining.WorldLayout.MinesOffsetY;
            switch (loc)
            {
                case TeleportLocation.Overworld:        return new Vector3(0f, 2f, 0f);
                case TeleportLocation.CosmeticsOutpost: return new Vector3(45f, 4f, 0f);
                case TeleportLocation.MineShop:         return new Vector3(0f, mines + 10f, 0f);
                case TeleportLocation.Zone3:            return new Vector3(0f, mines + 10f, -60f);
                case TeleportLocation.Zone4:            return new Vector3(0f, mines + 10f, -120f);
                case TeleportLocation.Zone5:            return new Vector3(0f, mines + 10f, -180f);
                case TeleportLocation.Zone6Door:        return new Vector3(0f, mines + 10f, -240f);
                case TeleportLocation.KrakenZone1:      return new Vector3(0f, mines - 20f, -260f);
                case TeleportLocation.KrakenZone2:      return new Vector3(0f, mines - 40f, -300f);
                case TeleportLocation.KrakenZone3:      return new Vector3(0f, mines - 60f, -340f);
                case TeleportLocation.KrakensMaw:       return new Vector3(0f, mines - 80f, -400f);
                default:                                return Vector3.zero;
            }
        }
    }
}
