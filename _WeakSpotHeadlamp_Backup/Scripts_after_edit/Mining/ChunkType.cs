namespace GarMonkz.Mining
{
    /// <summary>Kinds of collectible chunk an OreNode can drop. Values index PlayerEconomyManager's price list.</summary>
    public enum ChunkType
    {
        Ore = 0,
        GlowingCrystal = 1,
        Emerald = 2,
        RubyMagmaCore = 3,
        VoidObsidian = 4,
        PrismaticStarCore = 5,
        GoldenShard = 6,
        RiftCore = 7,
    }

    public static class ChunkInfo
    {
        public static readonly int Count = System.Enum.GetValues(typeof(ChunkType)).Length;

        public static string DisplayName(ChunkType type)
        {
            switch (type)
            {
                case ChunkType.GlowingCrystal: return "Crystal";
                case ChunkType.Emerald: return "Emerald";
                case ChunkType.RubyMagmaCore: return "Ruby";
                case ChunkType.VoidObsidian: return "Void";
                case ChunkType.PrismaticStarCore: return "Prismatic";
                case ChunkType.GoldenShard: return "Golden Shard";
                case ChunkType.RiftCore: return "Rift Core";
                default: return "Ore";
            }
        }
    }
}
