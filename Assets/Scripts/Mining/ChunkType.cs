namespace GarMonkz.Mining
{
    /// <summary>
    /// Kinds of collectible chunk. The first eight are raw drops (their values index PlayerEconomyManager's price
    /// list); the rest are their refined versions from the Hub's Geode Crusher &amp; Smelting Forge, worth
    /// <see cref="ChunkInfo.RefinedMultiplier"/>x the raw price. Refined value = raw value + <see cref="ChunkInfo.RawCount"/>.
    /// </summary>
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

        // ---- refined (Geode Crusher & Smelting Forge output) ----
        IronIngot = 8,
        CutCrystal = 9,
        CutEmerald = 10,
        CutRuby = 11,
        VoidIngot = 12,
        CutPrismaticGem = 13,
        GoldIngot = 14,
        CutRiftGem = 15,
    }

    public static class ChunkInfo
    {
        public static readonly int Count = System.Enum.GetValues(typeof(ChunkType)).Length;
        /// <summary>Number of raw (minable) chunk types.</summary>
        public const int RawCount = 8;
        public const float RefinedMultiplier = 2.5f;

        public static bool IsRefined(ChunkType type) => (int)type >= RawCount;
        public static ChunkType Refined(ChunkType raw) => IsRefined(raw) ? raw : (ChunkType)((int)raw + RawCount);
        public static ChunkType Raw(ChunkType type) => IsRefined(type) ? (ChunkType)((int)type - RawCount) : type;
        /// <summary>Metals become ingots, gems become cut gems.</summary>
        public static bool IsIngot(ChunkType type)
        {
            var raw = Raw(type);
            return raw == ChunkType.Ore || raw == ChunkType.VoidObsidian || raw == ChunkType.GoldenShard;
        }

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
                case ChunkType.IronIngot: return "Iron Ingot";
                case ChunkType.CutCrystal: return "Cut Crystal";
                case ChunkType.CutEmerald: return "Cut Emerald";
                case ChunkType.CutRuby: return "Cut Ruby";
                case ChunkType.VoidIngot: return "Void Ingot";
                case ChunkType.CutPrismaticGem: return "Cut Prismatic Gem";
                case ChunkType.GoldIngot: return "Gold Ingot";
                case ChunkType.CutRiftGem: return "Cut Rift Gem";
                default: return "Ore";
            }
        }
    }
}
