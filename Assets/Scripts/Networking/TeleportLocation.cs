namespace GarMonkz.Networking
{
    /// <summary>
    /// Named destinations BeanGotBaked can teleport selected players to from the Teleport tab on the Rooms &amp;
    /// Settings panel. The numeric values are part of the RPC wire format, so only append new entries - never
    /// renumber the existing ones.
    /// </summary>
    public enum TeleportLocation
    {
        Overworld        = 0,
        CosmeticsOutpost = 1,
        MineShop         = 2,
        Zone3            = 3,
        Zone4            = 4,
        Zone5            = 5,
        Zone6Door        = 6, // Zone 6 - Kraken Door
        KrakenZone1      = 7,
        KrakenZone2      = 8,
        KrakenZone3      = 9,
        KrakensMaw       = 10, // Boss arena
    }

    /// <summary>Static metadata about a <see cref="TeleportLocation"/> (display label + enumeration order).</summary>
    public static class TeleportLocationInfo
    {
        /// <summary>The destinations in the order the Teleport tab shows them.</summary>
        public static readonly TeleportLocation[] Ordered = new[]
        {
            TeleportLocation.Overworld,
            TeleportLocation.CosmeticsOutpost,
            TeleportLocation.MineShop,
            TeleportLocation.Zone3,
            TeleportLocation.Zone4,
            TeleportLocation.Zone5,
            TeleportLocation.Zone6Door,
            TeleportLocation.KrakenZone1,
            TeleportLocation.KrakenZone2,
            TeleportLocation.KrakenZone3,
            TeleportLocation.KrakensMaw,
        };

        /// <summary>Button label shown on the Teleport tab.</summary>
        public static string DisplayName(TeleportLocation loc)
        {
            switch (loc)
            {
                case TeleportLocation.Overworld:        return "OVERWORLD";
                case TeleportLocation.CosmeticsOutpost: return "COSMETICS OUTPOST";
                case TeleportLocation.MineShop:         return "MINE SHOP";
                case TeleportLocation.Zone3:            return "ZONE 3";
                case TeleportLocation.Zone4:            return "ZONE 4";
                case TeleportLocation.Zone5:            return "ZONE 5";
                case TeleportLocation.Zone6Door:        return "ZONE 6 (KRAKEN DOOR)";
                case TeleportLocation.KrakenZone1:      return "KRAKEN ZONE 1";
                case TeleportLocation.KrakenZone2:      return "KRAKEN ZONE 2";
                case TeleportLocation.KrakenZone3:      return "KRAKEN ZONE 3";
                case TeleportLocation.KrakensMaw:       return "KRAKEN'S MAW (BOSS)";
                default:                                return loc.ToString();
            }
        }
    }
}
