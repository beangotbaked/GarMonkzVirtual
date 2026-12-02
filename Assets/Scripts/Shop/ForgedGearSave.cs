namespace GarMonkz.Shop
{
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Static helper: maps ForgeMaterial to ore ChunkType, visual properties, and costs.
    /// Also persists which skins the player owns and which are currently active via PlayerPrefs.
    /// </summary>
    public static class ForgedGearSave
    {
        public enum ForgeMaterial { None = 0, Iron, Gold, Emerald, Ruby, Void, Prismatic, Rift }

        // ---- mapping ----

        public static ChunkType OreType(ForgeMaterial m)
        {
            switch (m)
            {
                case ForgeMaterial.Iron:      return ChunkType.Ore;
                case ForgeMaterial.Gold:      return ChunkType.GoldenShard;
                case ForgeMaterial.Emerald:   return ChunkType.Emerald;
                case ForgeMaterial.Ruby:      return ChunkType.RubyMagmaCore;
                case ForgeMaterial.Void:      return ChunkType.VoidObsidian;
                case ForgeMaterial.Prismatic: return ChunkType.PrismaticStarCore;
                case ForgeMaterial.Rift:      return ChunkType.RiftCore;
                default:                       return ChunkType.Ore;
            }
        }

        public static Color MaterialColor(ForgeMaterial m)
            => m == ForgeMaterial.None ? Color.white : CaveGlowFX.ColorFor(OreType(m));

        public static float MaterialMetallic(ForgeMaterial m)
        {
            switch (m)
            {
                case ForgeMaterial.Iron:      return 0.90f;
                case ForgeMaterial.Gold:      return 0.95f;
                case ForgeMaterial.Emerald:   return 0.60f;
                case ForgeMaterial.Ruby:      return 0.65f;
                case ForgeMaterial.Void:      return 0.80f;
                case ForgeMaterial.Prismatic: return 0.85f;
                case ForgeMaterial.Rift:      return 0.88f;
                default:                       return 0.85f;
            }
        }

        public static float MaterialSmooth(ForgeMaterial m)
        {
            switch (m)
            {
                case ForgeMaterial.Iron:      return 0.55f;
                case ForgeMaterial.Gold:      return 0.80f;
                case ForgeMaterial.Emerald:   return 0.70f;
                case ForgeMaterial.Ruby:      return 0.65f;
                case ForgeMaterial.Void:      return 0.75f;
                case ForgeMaterial.Prismatic: return 0.90f;
                case ForgeMaterial.Rift:      return 0.78f;
                default:                       return 0.60f;
            }
        }

        public static string MaterialName(ForgeMaterial m)
        {
            switch (m)
            {
                case ForgeMaterial.Iron:      return "Iron";
                case ForgeMaterial.Gold:      return "Gold";
                case ForgeMaterial.Emerald:   return "Emerald";
                case ForgeMaterial.Ruby:      return "Ruby";
                case ForgeMaterial.Void:      return "Void";
                case ForgeMaterial.Prismatic: return "Prismatic";
                case ForgeMaterial.Rift:      return "Rift";
                default:                       return "None";
            }
        }

        // ore cost in chunks of that type
        public static int OreCost(ForgeMaterial m)
        {
            switch (m)
            {
                case ForgeMaterial.Iron:      return 8;
                case ForgeMaterial.Gold:      return 6;
                case ForgeMaterial.Emerald:   return 5;
                case ForgeMaterial.Ruby:      return 4;
                case ForgeMaterial.Void:      return 3;
                case ForgeMaterial.Prismatic: return 2;
                case ForgeMaterial.Rift:      return 2;
                default:                       return 0;
            }
        }

        // cash cost on top of ore
        public static int CashCost(ForgeMaterial m)
        {
            switch (m)
            {
                case ForgeMaterial.Iron:      return 50;
                case ForgeMaterial.Gold:      return 150;
                case ForgeMaterial.Emerald:   return 300;
                case ForgeMaterial.Ruby:      return 600;
                case ForgeMaterial.Void:      return 1200;
                case ForgeMaterial.Prismatic: return 2500;
                case ForgeMaterial.Rift:      return 4000;
                default:                       return 0;
            }
        }

        // ---- persistence ----

        private static string PickKey(ForgeMaterial m) => "GarMonkz.ForgePickaxe." + (int)m;
        private static string LampKey(ForgeMaterial m) => "GarMonkz.ForgeLamp." + (int)m;
        private const string KeyActivePickaxe = "GarMonkz.ForgePickaxe.Active";
        private const string KeyActiveLamp    = "GarMonkz.ForgeLamp.Active";

        public static bool IsOwnedPickaxe(ForgeMaterial m) => PlayerPrefs.GetInt(PickKey(m), 0) == 1;
        public static bool IsOwnedHeadlamp(ForgeMaterial m) => PlayerPrefs.GetInt(LampKey(m), 0) == 1;

        public static void MarkOwnedPickaxe(ForgeMaterial m) { PlayerPrefs.SetInt(PickKey(m), 1); PlayerPrefs.Save(); }
        public static void MarkOwnedHeadlamp(ForgeMaterial m) { PlayerPrefs.SetInt(LampKey(m), 1); PlayerPrefs.Save(); }

        public static ForgeMaterial ActivePickaxeSkin
        {
            get => (ForgeMaterial)PlayerPrefs.GetInt(KeyActivePickaxe, 0);
            set { PlayerPrefs.SetInt(KeyActivePickaxe, (int)value); PlayerPrefs.Save(); }
        }

        public static ForgeMaterial ActiveHeadlampSkin
        {
            get => (ForgeMaterial)PlayerPrefs.GetInt(KeyActiveLamp, 0);
            set { PlayerPrefs.SetInt(KeyActiveLamp, (int)value); PlayerPrefs.Save(); }
        }
    }
}
