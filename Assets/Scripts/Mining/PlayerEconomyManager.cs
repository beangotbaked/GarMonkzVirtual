namespace GarMonkz.Mining
{
    using System;
    using UnityEngine;

    /// <summary>
    /// Local player's economy: Money, gear ownership and the stored chunks per type, saved with PlayerPrefs.
    /// Gear is physical: buying only marks a pickaxe tier / backpack level as owned (the item drops out of the
    /// dispenser chute). The backpack actually worn (<see cref="BackpackLevel"/>) sets the item cap, and the pickaxe
    /// actually held in a Gorilla hand (<see cref="EquippedPickaxeTier"/>) is what gets synced to the avatar.
    /// New players own nothing: no pickaxe, no backpack (0 slots), empty hands.
    /// </summary>
    public class PlayerEconomyManager : MonoBehaviour
    {
        private const string KeyMoney = "GarMonkz.Money";
        private const string KeyBackpackLevel = "GarMonkz.BackpackLevel";
        private const string KeyPickaxeTier = "GarMonkz.PickaxeTier";
        private const string KeyDroneOwned = "GarMonkz.DroneOwned";
        private const string KeyBackpackOwned = "GarMonkz.BackpackOwned";
        private const string KeyScannerOwned = "GarMonkz.ScannerOwned";

        public static PlayerEconomyManager Instance { get; private set; }

        [Header("Backpack")]
        [Tooltip("Item cap per worn backpack level. Level 0 = no backpack (nothing can be stored).")]
        [SerializeField] private int[] backpackCapacities = { 0, 10, 20, 35, 50 };
        [Tooltip("Cost to go from level i to level i+1.")]
        [SerializeField] private int[] backpackUpgradeCosts = { 25, 75, 200, 500 };

        [Header("Pickaxe")]
        [Tooltip("Mining damage per tier. Element 0 is Tier 1.")]
        [SerializeField] private int[] pickaxeDamageByTier = { 1, 2, 3, 5, 8, 12, 18 };
        [Tooltip("Cost to go from tier i+1 to tier i+2 (Tier 1, the Wooden Pickaxe, is free).")]
        [SerializeField] private int[] pickaxeUpgradeCosts = { 40, 120, 300, 750, 1800, 4000 };

        [Header("Sell prices")]
        [Tooltip("Price per chunk, indexed by ChunkType: Ore, Glowing Crystal, Emerald, Ruby Magma Core, Void Obsidian, Prismatic Star Core.")]
        [SerializeField] private int[] sellPrices = { 5, 15, 40, 100, 250, 600 };

        /// <summary>Raised after any value changes (money, bag, levels).</summary>
        public event Action Changed;

        private int[] stored = new int[ChunkInfo.Count];
        // Parallel ledger: pending (in-bag) chunk counts per harvest zone (1-6). Drained to SoldOreTracker on sell.
        private readonly int[] bagByHarvestZone = new int[6];
        private const string KeyBagZonePrefix = "GarMonkz.Bag.HarvestZone.";

        public int Money { get; private set; }
        /// <summary>Level of the backpack currently worn on the back (0 = none). Sets the item cap.</summary>
        public int BackpackLevel { get; private set; }
        /// <summary>Highest backpack level bought.</summary>
        public int OwnedBackpackLevel { get; private set; }
        /// <summary>Highest pickaxe tier owned (0 = none yet). Used for shop progression and the leaderboard.</summary>
        public int PickaxeTier { get; private set; }
        public int OwnedPickaxeTier => PickaxeTier;
        /// <summary>Tier of the pickaxe held in a Gorilla hand right now (0 = empty hands). Not saved.</summary>
        public int EquippedPickaxeTier { get; private set; }
        /// <summary>Which hand holds that pickaxe: 0 none, 1 left, 2 right.</summary>
        public int EquippedPickaxeHand { get; private set; }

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
        public bool CanUpgradeBackpack => OwnedBackpackLevel < MaxBackpackLevel;
        public int NextBackpackCost => CanUpgradeBackpack ? backpackUpgradeCosts[OwnedBackpackLevel] : 0;
        public int NextBackpackCapacity => CanUpgradeBackpack ? backpackCapacities[OwnedBackpackLevel + 1] : BagCapacity;

        public int MaxPickaxeTier => Mathf.Min(pickaxeDamageByTier.Length, pickaxeUpgradeCosts.Length + 1);
        public bool CanUpgradePickaxe => PickaxeTier < MaxPickaxeTier;
        /// <summary>Damage of the held pickaxe (or of the best owned one when nothing is held).</summary>
        public int PickaxeDamage => PickaxeDamageAtTier(EquippedPickaxeTier > 0 ? EquippedPickaxeTier : Mathf.Max(1, PickaxeTier));
        public int NextPickaxeCost => CanUpgradePickaxe ? PickaxeCostForTier(PickaxeTier + 1) : 0;
        public int NextPickaxeDamage => CanUpgradePickaxe ? PickaxeDamageAtTier(PickaxeTier + 1) : PickaxeDamage;

        // Catalog lookups (used by the Tech Shop panel to list every tier / level).
        public int PickaxeDamageAtTier(int tier) => pickaxeDamageByTier[Mathf.Clamp(tier - 1, 0, pickaxeDamageByTier.Length - 1)];
        public int PickaxeCostForTier(int tier) => tier >= 2 && tier - 2 < pickaxeUpgradeCosts.Length ? pickaxeUpgradeCosts[tier - 2] : 0;
        public int BackpackCapacityAtLevel(int level) => backpackCapacities[Mathf.Clamp(level, 0, backpackCapacities.Length - 1)];
        public int BackpackCostForLevel(int level) => level >= 1 && level - 1 < backpackUpgradeCosts.Length ? backpackUpgradeCosts[level - 1] : 0;

        /// <summary>Sell price. Refined ingots / cut gems are worth ChunkInfo.RefinedMultiplier x their raw type.</summary>
        public int PriceOf(ChunkType type)
        {
            if (sellPrices.Length == 0) return 0;
            int raw = sellPrices[Mathf.Clamp((int)ChunkInfo.Raw(type), 0, sellPrices.Length - 1)];
            return ChunkInfo.IsRefined(type) ? Mathf.CeilToInt(raw * ChunkInfo.RefinedMultiplier - 0.001f) : raw;
        }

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
        public bool TryStore(ChunkType type) => TryStoreFromZone(type, 0);

        /// <summary>
        /// Stores one chunk in the backpack and records the cave zone it was harvested in (1-6, 0 for elsewhere).
        /// On sale the per-zone tally is handed to <see cref="SoldOreTracker"/> for the Kraken-Key quotas.
        /// </summary>
        public bool TryStoreFromZone(ChunkType type, int harvestZone)
        {
            if (!HasBackpack || IsBagFull)
            {
                return false;
            }

            stored[(int)type]++;
            if (harvestZone >= 1 && harvestZone <= bagByHarvestZone.Length) bagByHarvestZone[harvestZone - 1]++;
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

            // Hand the per-zone tally off to the sold-ore tracker (Kraken-Key quota) before clearing.
            if (SoldOreTracker.Instance != null)
            {
                for (int z = 0; z < bagByHarvestZone.Length; z++)
                    if (bagByHarvestZone[z] > 0) SoldOreTracker.Instance.RegisterSold(z + 1, bagByHarvestZone[z]);
            }
            for (int z = 0; z < bagByHarvestZone.Length; z++) bagByHarvestZone[z] = 0;

            Money += earned;
            SaveAndNotify();
            return earned;
        }

        /// <summary>Sells a single loose chunk (e.g. one tossed straight into the sell bin).</summary>
        public int SellChunk(ChunkType type) => SellChunk(type, 0);

        /// <summary>Sells a single loose chunk, with the cave zone it was harvested in for the Kraken-Key quota.</summary>
        public int SellChunk(ChunkType type, int harvestZone)
        {
            int price = PriceOf(type);
            Money += price;
            if (SoldOreTracker.Instance != null && harvestZone >= 1 && harvestZone <= 6)
                SoldOreTracker.Instance.RegisterSold(harvestZone, 1);
            SaveAndNotify();
            return price;
        }

        /// <summary>Buys the next backpack level (ownership only - the physical bag drops out of the dispenser).</summary>
        public bool TryBuyBackpack(int level)
        {
            if (level != OwnedBackpackLevel + 1 || level > MaxBackpackLevel) return false;
            int cost = BackpackCostForLevel(level);
            if (Money < cost) return false;
            Money -= cost;
            OwnedBackpackLevel = level;
            SaveAndNotify();
            return true;
        }

        /// <summary>
        /// Wears an owned backpack (its physical item was brought over the shoulder). Fails if the stored items would
        /// not fit. <paramref name="previousLevel"/> is the bag that was taken off (0 = none).
        /// </summary>
        public bool TryWearBackpack(int level, out int previousLevel)
        {
            previousLevel = BackpackLevel;
            if (level < 1 || level > OwnedBackpackLevel || level == BackpackLevel) return false;
            if (BagCount > BackpackCapacityAtLevel(level)) return false;
            BackpackLevel = level;
            SaveAndNotify();
            return true;
        }

        /// <summary>Buys the next pickaxe tier (ownership only - the physical pickaxe drops out of the dispenser).</summary>
        public bool TryBuyPickaxe(int tier)
        {
            if (tier != PickaxeTier + 1 || tier > MaxPickaxeTier) return false;
            int cost = PickaxeCostForTier(tier);
            if (Money < cost) return false;
            Money -= cost;
            PickaxeTier = tier;
            SaveAndNotify();
            return true;
        }

        /// <summary>Reported by the physical pickaxes as they are picked up / dropped (not saved).</summary>
        public void SetEquippedPickaxe(int tier, int hand)
        {
            tier = Mathf.Max(0, tier);
            if (tier == 0) hand = 0;
            if (tier == EquippedPickaxeTier && hand == EquippedPickaxeHand) return;
            EquippedPickaxeTier = tier;
            EquippedPickaxeHand = hand;
            Changed?.Invoke();
        }

        // Legacy UpgradeMachine API: buys the next level/tier; the item still has to be collected from the dispenser.
        public bool TryUpgradeBackpack() => TryBuyBackpack(OwnedBackpackLevel + 1);
        public bool TryUpgradePickaxe() => TryBuyPickaxe(PickaxeTier + 1);

        /// <summary>Gives bonus Money (e.g. a caught Golden Geode Beetle). Counts toward lifetime earnings.</summary>
        public void AwardMoney(int amount)
        {
            if (amount <= 0) return;
            Money += amount;
            SaveAndNotify();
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

        /// <summary>
        /// Whether the Hazard Scanner has been bought before (saved in PlayerPrefs). It never blocks a purchase: the
        /// shop just offers a lost scanner as a "REPLACE" buy instead of a first-time buy.
        /// </summary>
        public bool HasScanner { get; private set; }

        /// <summary>Records that the Hazard Scanner has been bought (called by the shop after it is paid for).</summary>
        public void MarkScannerOwned()
        {
            if (HasScanner) return;
            HasScanner = true;
            SaveAndNotify();
        }

        /// <summary>Spends <paramref name="count"/> stored chunks of <paramref name="type"/>. Returns false if not enough.</summary>
        public bool TrySpendOre(ChunkType type, int count)
        {
            int idx = (int)ChunkInfo.Raw(type);
            if (idx < 0 || idx >= stored.Length || stored[idx] < count) return false;
            stored[idx] -= count;
            SaveAndNotify();
            return true;
        }

        /// <summary>Returns true if at least <paramref name="count"/> chunks of <paramref name="type"/> are stored.</summary>
        public bool HasEnoughOre(ChunkType type, int count)
        {
            int idx = (int)ChunkInfo.Raw(type);
            return idx >= 0 && idx < stored.Length && stored[idx] >= count;
        }

        /// <summary>Empties the backpack (used by the Cave-In collapse penalty — unbanked chunks are lost).</summary>
        public void ClearBackpack()
        {
            bool any = false;
            for (int i = 0; i < stored.Length; i++) { if (stored[i] != 0) any = true; stored[i] = 0; }
            for (int z = 0; z < bagByHarvestZone.Length; z++) bagByHarvestZone[z] = 0;
            if (any) SaveAndNotify();
        }

        /// <summary>Collapse penalty: drops the player back to the free starter pickaxe (Tier 1). Keeps everything else.</summary>
        public void ResetPickaxeToStarter()
        {
            if (PickaxeTier <= 1) return;
            PickaxeTier = 1;
            EquippedPickaxeTier = 0;
            EquippedPickaxeHand = 0;
            SaveAndNotify();
        }

        /// <summary>Deducts up to <paramref name="amount"/> from Money, clamped so Money never drops below 0. Returns the amount actually deducted.</summary>
        public int DeductMoneyClamped(int amount)
        {
            if (amount <= 0 || Money <= 0) return 0;
            int deducted = Mathf.Min(Money, amount);
            Money -= deducted;
            SaveAndNotify();
            return deducted;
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

        /// <summary>
        /// Sells a batch of chunks counted per ChunkType, attributing them to a single harvest zone (1-6) for the
        /// Kraken-Key quota (e.g. a companion drone that collected everything in Zone 6).
        /// </summary>
        public int SellCountsFromZone(int[] counts, int harvestZone)
        {
            int earned = 0;
            int items = 0;
            for (int i = 0; i < counts.Length; i++) { earned += counts[i] * PriceOf((ChunkType)i); items += counts[i]; }
            if (earned > 0)
            {
                Money += earned;
                SaveAndNotify();
            }
            if (SoldOreTracker.Instance != null && harvestZone >= 1 && harvestZone <= 6 && items > 0)
                SoldOreTracker.Instance.RegisterSold(harvestZone, items);
            return earned;
        }

        [ContextMenu("Reset Saved Progress")]
        public void ResetProgress()
        {
            Money = 0;
            BackpackLevel = 0;
            OwnedBackpackLevel = 0;
            PickaxeTier = 0;
            HasDrone = false;
            HasScanner = false;
            Array.Clear(stored, 0, stored.Length);
            Array.Clear(bagByHarvestZone, 0, bagByHarvestZone.Length);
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
            OwnedBackpackLevel = Mathf.Clamp(Mathf.Max(PlayerPrefs.GetInt(KeyBackpackOwned, 0), BackpackLevel), 0, MaxBackpackLevel);
            PickaxeTier = Mathf.Clamp(PlayerPrefs.GetInt(KeyPickaxeTier, 0), 0, MaxPickaxeTier); // new players own no pickaxe
            HasDrone = PlayerPrefs.GetInt(KeyDroneOwned, 0) == 1;
            HasScanner = PlayerPrefs.GetInt(KeyScannerOwned, 0) == 1;
            int room = BagCapacity;
            for (int i = 0; i < stored.Length; i++)
            {
                stored[i] = Mathf.Clamp(PlayerPrefs.GetInt(BagKey((ChunkType)i), 0), 0, room);
                room -= stored[i];
            }
            int bagTotal = BagCount;
            int zoneSum = 0;
            for (int z = 0; z < bagByHarvestZone.Length; z++)
            {
                bagByHarvestZone[z] = Mathf.Max(0, PlayerPrefs.GetInt(KeyBagZonePrefix + (z + 1), 0));
                zoneSum += bagByHarvestZone[z];
            }
            // If the stored zone ledger overflows (e.g. after a bag shrink), clamp it proportionally.
            if (zoneSum > bagTotal && bagTotal >= 0)
            {
                for (int z = 0; z < bagByHarvestZone.Length; z++)
                    bagByHarvestZone[z] = zoneSum == 0 ? 0 : Mathf.Max(0, bagByHarvestZone[z] * bagTotal / zoneSum);
            }
        }

        private void SaveAndNotify()
        {
            PlayerPrefs.SetInt(KeyMoney, Money);
            PlayerPrefs.SetInt(KeyBackpackLevel, BackpackLevel);
            PlayerPrefs.SetInt(KeyBackpackOwned, OwnedBackpackLevel);
            PlayerPrefs.SetInt(KeyPickaxeTier, PickaxeTier);
            PlayerPrefs.SetInt(KeyDroneOwned, HasDrone ? 1 : 0);
            PlayerPrefs.SetInt(KeyScannerOwned, HasScanner ? 1 : 0);
            for (int i = 0; i < stored.Length; i++) PlayerPrefs.SetInt(BagKey((ChunkType)i), stored[i]);
            for (int z = 0; z < bagByHarvestZone.Length; z++) PlayerPrefs.SetInt(KeyBagZonePrefix + (z + 1), bagByHarvestZone[z]);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
