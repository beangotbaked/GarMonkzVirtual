namespace GarMonkz.Mining
{
    using System;
    using UnityEngine;

    /// <summary>
    /// Local player's economy: Money, backpack (level, capacity and stored chunks per type) and pickaxe tier,
    /// saved with PlayerPrefs. Everything else (backpack, sell bin, upgrade machine, pickaxe, networked avatar)
    /// reads from and reacts to this.
    /// </summary>
    public class PlayerEconomyManager : MonoBehaviour
    {
        private const string KeyMoney = "GarMonkz.Money";
        private const string KeyBackpackLevel = "GarMonkz.BackpackLevel";
        private const string KeyPickaxeTier = "GarMonkz.PickaxeTier";
        private const string KeyDroneOwned = "GarMonkz.DroneOwned";

        public static PlayerEconomyManager Instance { get; private set; }

        [Header("Backpack")]
        [Tooltip("Capacity per backpack level. Level 0 is the starting (no backpack) capacity.")]
        [SerializeField] private int[] backpackCapacities = { 3, 8, 15, 30, 50 };
        [Tooltip("Cost to go from level i to level i+1.")]
        [SerializeField] private int[] backpackUpgradeCosts = { 25, 75, 200, 500 };

        [Header("Pickaxe")]
        [Tooltip("Mining damage per tier. Element 0 is Tier 1.")]
        [SerializeField] private int[] pickaxeDamageByTier = { 1, 2, 3, 5, 8, 12 };
        [Tooltip("Cost to go from tier i+1 to tier i+2.")]
        [SerializeField] private int[] pickaxeUpgradeCosts = { 40, 120, 300, 750, 1800 };

        [Header("Sell prices")]
        [Tooltip("Price per chunk, indexed by ChunkType: Ore, Glowing Crystal, Emerald, Ruby Magma Core, Void Obsidian, Prismatic Star Core.")]
        [SerializeField] private int[] sellPrices = { 5, 15, 40, 100, 250, 600 };

        /// <summary>Raised after any value changes (money, bag, levels).</summary>
        public event Action Changed;

        private int[] stored = new int[ChunkInfo.Count];

        public int Money { get; private set; }
        public int BackpackLevel { get; private set; }
        public int PickaxeTier { get; private set; }

        public int StoredCount(ChunkType type) => stored[(int)type];
        public int StoredOre => stored[(int)ChunkType.Ore];
        public int StoredCrystals => stored[(int)ChunkType.GlowingCrystal];

        public int BagCount
        {
            get { int n = 0; foreach (var s in stored) n += s; return n; }
        }

        public int BagCapacity => backpackCapacities[Mathf.Clamp(BackpackLevel, 0, backpackCapacities.Length - 1)];
        public bool IsBagFull => BagCount >= BagCapacity;
        public bool HasBackpack => BackpackLevel >= 1;

        public int MaxBackpackLevel => Mathf.Min(backpackCapacities.Length - 1, backpackUpgradeCosts.Length);
        public bool CanUpgradeBackpack => BackpackLevel < MaxBackpackLevel;
        public int NextBackpackCost => CanUpgradeBackpack ? backpackUpgradeCosts[BackpackLevel] : 0;
        public int NextBackpackCapacity => CanUpgradeBackpack ? backpackCapacities[BackpackLevel + 1] : BagCapacity;

        public int MaxPickaxeTier => Mathf.Min(pickaxeDamageByTier.Length, pickaxeUpgradeCosts.Length + 1);
        public bool CanUpgradePickaxe => PickaxeTier < MaxPickaxeTier;
        public int PickaxeDamage => pickaxeDamageByTier[Mathf.Clamp(PickaxeTier - 1, 0, pickaxeDamageByTier.Length - 1)];
        public int NextPickaxeCost => CanUpgradePickaxe ? pickaxeUpgradeCosts[PickaxeTier - 1] : 0;
        public int NextPickaxeDamage => CanUpgradePickaxe ? pickaxeDamageByTier[PickaxeTier] : PickaxeDamage;

        // Catalog lookups (used by the Tech Shop panel to list every tier / level).
        public int PickaxeDamageAtTier(int tier) => pickaxeDamageByTier[Mathf.Clamp(tier - 1, 0, pickaxeDamageByTier.Length - 1)];
        public int PickaxeCostForTier(int tier) => tier >= 2 && tier - 2 < pickaxeUpgradeCosts.Length ? pickaxeUpgradeCosts[tier - 2] : 0;
        public int BackpackCapacityAtLevel(int level) => backpackCapacities[Mathf.Clamp(level, 0, backpackCapacities.Length - 1)];
        public int BackpackCostForLevel(int level) => level >= 1 && level - 1 < backpackUpgradeCosts.Length ? backpackUpgradeCosts[level - 1] : 0;

        public int PriceOf(ChunkType type) => sellPrices.Length == 0 ? 0 : sellPrices[Mathf.Clamp((int)type, 0, sellPrices.Length - 1)];

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[PlayerEconomyManager] A second PlayerEconomyManager was found and disabled.", this);
                Destroy(this);
                return;
            }

            Instance = this;
            Load();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Stores one chunk in the backpack. Returns false if the bag is full.</summary>
        public bool TryStore(ChunkType type)
        {
            if (IsBagFull)
            {
                return false;
            }

            stored[(int)type]++;
            SaveAndNotify();
            return true;
        }

        /// <summary>Empties the backpack for Money. Returns the amount earned (0 if the bag was empty).</summary>
        public int SellBag(out int itemsSold)
        {
            itemsSold = BagCount;
            if (itemsSold == 0)
            {
                return 0;
            }

            int earned = 0;
            for (int i = 0; i < stored.Length; i++)
            {
                earned += stored[i] * PriceOf((ChunkType)i);
                stored[i] = 0;
            }

            Money += earned;
            SaveAndNotify();
            return earned;
        }

        /// <summary>Sells a single loose chunk (e.g. one tossed straight into the sell bin).</summary>
        public int SellChunk(ChunkType type)
        {
            int price = PriceOf(type);
            Money += price;
            SaveAndNotify();
            return price;
        }

        public bool TryUpgradeBackpack()
        {
            if (!CanUpgradeBackpack || Money < NextBackpackCost)
            {
                return false;
            }

            Money -= NextBackpackCost;
            BackpackLevel++;
            SaveAndNotify();
            return true;
        }

        public bool TryUpgradePickaxe()
        {
            if (!CanUpgradePickaxe || Money < NextPickaxeCost)
            {
                return false;
            }

            Money -= NextPickaxeCost;
            PickaxeTier++;
            SaveAndNotify();
            return true;
        }

        /// <summary>Spends Money on a shop item. Returns false (and spends nothing) if it can't be afforded.</summary>
        public bool TrySpend(int amount)
        {
            if (amount < 0 || Money < amount)
            {
                return false;
            }

            Money -= amount;
            SaveAndNotify();
            return true;
        }

        /// <summary>Whether the companion mining drone has been bought (saved in PlayerPrefs).</summary>
        public bool HasDrone { get; private set; }

        public bool TryBuyDrone(int cost)
        {
            if (HasDrone || Money < cost)
            {
                return false;
            }

            Money -= cost;
            HasDrone = true;
            SaveAndNotify();
            return true;
        }

        /// <summary>Sells a batch of chunks counted per ChunkType (e.g. the drone's storage). Returns Money earned.</summary>
        public int SellCounts(int[] counts)
        {
            int earned = 0;
            for (int i = 0; i < counts.Length; i++) earned += counts[i] * PriceOf((ChunkType)i);
            if (earned > 0)
            {
                Money += earned;
                SaveAndNotify();
            }
            return earned;
        }

        [ContextMenu("Reset Saved Progress")]
        public void ResetProgress()
        {
            Money = 0;
            BackpackLevel = 0;
            PickaxeTier = 1;
            HasDrone = false;
            Array.Clear(stored, 0, stored.Length);
            SaveAndNotify();
        }

        // Ore / Glowing Crystal keep their original keys so existing saves still load.
        private static string BagKey(ChunkType type)
        {
            switch (type)
            {
                case ChunkType.Ore: return "GarMonkz.Bag.Ore";
                case ChunkType.GlowingCrystal: return "GarMonkz.Bag.Crystals";
                default: return "GarMonkz.Bag." + type;
            }
        }

        private void Load()
        {
            Money = Mathf.Max(0, PlayerPrefs.GetInt(KeyMoney, 0));
            BackpackLevel = Mathf.Clamp(PlayerPrefs.GetInt(KeyBackpackLevel, 0), 0, MaxBackpackLevel);
            PickaxeTier = Mathf.Clamp(PlayerPrefs.GetInt(KeyPickaxeTier, 1), 1, MaxPickaxeTier);
            HasDrone = PlayerPrefs.GetInt(KeyDroneOwned, 0) == 1;
            int room = BagCapacity;
            for (int i = 0; i < stored.Length; i++)
            {
                stored[i] = Mathf.Clamp(PlayerPrefs.GetInt(BagKey((ChunkType)i), 0), 0, room);
                room -= stored[i];
            }
        }

        private void SaveAndNotify()
        {
            PlayerPrefs.SetInt(KeyMoney, Money);
            PlayerPrefs.SetInt(KeyBackpackLevel, BackpackLevel);
            PlayerPrefs.SetInt(KeyPickaxeTier, PickaxeTier);
            PlayerPrefs.SetInt(KeyDroneOwned, HasDrone ? 1 : 0);
            for (int i = 0; i < stored.Length; i++) PlayerPrefs.SetInt(BagKey((ChunkType)i), stored[i]);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
