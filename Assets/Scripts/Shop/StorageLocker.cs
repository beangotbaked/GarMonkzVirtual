namespace GarMonkz.Shop
{
    using System;
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using UnityEngine;

    // Append new kinds at the end: saved lockers store the numeric value.
    public enum StoredKind { Pickaxe, Backpack, Headlamp, Scanner, Dynamite, DroneCore, Chunk, Lantern }

    /// <summary>One stack in the locker. <see cref="level"/> is the pickaxe tier / bag or lamp level, or the ChunkType.</summary>
    [Serializable]
    public class StoredEntry
    {
        public StoredKind kind;
        public int level;
        public int count;
    }

    /// <summary>
    /// The Hub's Storage Locker: pickaxes, gear, gadgets and mined ores/crystals deposited into its tray are kept here
    /// (saved as JSON in PlayerPrefs, so they survive game restarts) and can be withdrawn one at a time - they then drop
    /// out of the locker's own chute as the real physical item.
    /// </summary>
    public class StorageLocker : MonoBehaviour
    {
        public const string SaveKey = "GarMonkz.StorageLocker";

        public static StorageLocker Instance { get; private set; }

        [Tooltip("The locker's withdraw chute (a non-main ShopDispenser with the gear prefabs assigned).")]
        [SerializeField] private ShopDispenser chute;
        [SerializeField] private GameObject scannerPrefab;
        [SerializeField] private GameObject dynamitePrefab;
        [SerializeField] private GameObject droneCorePrefab;
        [SerializeField] private GameObject lanternPrefab;
        [Tooltip("One prefab per ChunkType (any order).")]
        [SerializeField] private OreChunk[] chunkPrefabs;

        [Serializable] private class SaveData { public List<StoredEntry> entries = new List<StoredEntry>(); }

        private readonly List<StoredEntry> entries = new List<StoredEntry>();

        /// <summary>Raised after anything is deposited or withdrawn.</summary>
        public event Action Changed;

        public IReadOnlyList<StoredEntry> Entries => entries;
        public ShopDispenser Chute => chute;

        public int TotalItems
        {
            get { int n = 0; foreach (var e in entries) n += e.count; return n; }
        }

        private void Awake()
        {
            Instance = this;
            Load();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public int CountOf(StoredKind kind, int level)
        {
            foreach (var e in entries) if (e.kind == kind && e.level == level) return e.count;
            return 0;
        }

        /// <summary>Used by the shop: is this physical gear safely stored here?</summary>
        public bool HasGear(Type gearType, int level)
        {
            if (gearType == typeof(PickaxeItem)) return CountOf(StoredKind.Pickaxe, level) > 0;
            if (gearType == typeof(BackpackItem)) return CountOf(StoredKind.Backpack, level) > 0;
            if (gearType == typeof(HeadlampItem)) return CountOf(StoredKind.Headlamp, level) > 0;
            return false;
        }

        /// <summary>What a physical object would be stored as. False (with a reason) if it can't go in the locker.</summary>
        public static bool Identify(GameObject go, out StoredKind kind, out int level, out string refuse)
        {
            kind = StoredKind.Chunk; level = 0; refuse = null;
            if (go.TryGetComponent<PickaxeItem>(out var pick)) { kind = StoredKind.Pickaxe; level = pick.Tier; return true; }
            if (go.TryGetComponent<BackpackItem>(out var bag)) { kind = StoredKind.Backpack; level = bag.Level; return true; }
            if (go.TryGetComponent<HeadlampItem>(out var lamp)) { kind = StoredKind.Headlamp; level = lamp.Level; return true; }
            if (go.TryGetComponent<HazardScannerGadget>(out _)) { kind = StoredKind.Scanner; return true; }
            if (go.TryGetComponent<Dynamite>(out var tnt))
            {
                if (tnt.IsLit) { refuse = "Lit dynamite can't be stored!"; return false; }
                kind = StoredKind.Dynamite; return true;
            }
            if (go.TryGetComponent<CrystalLantern>(out var lantern))
            {
                if (lantern.IsThrown) { refuse = "Only unused lanterns can be stored"; return false; }
                kind = StoredKind.Lantern; return true;
            }
            if (go.TryGetComponent<DroneCore>(out var core))
            {
                if (!core.CanGrab) { refuse = "That drone core is already active"; return false; }
                kind = StoredKind.DroneCore; return true;
            }
            if (go.TryGetComponent<OreChunk>(out var chunk))
            {
                if (chunk.IsConsumed || chunk.IsAbsorbing) return false;
                kind = StoredKind.Chunk; level = (int)chunk.Type; return true;
            }
            return false;
        }

        /// <summary>Stores a physical item (it is removed from the world). Returns the stack it went into.</summary>
        public bool TryDeposit(GameObject go, out StoredEntry entry, out string refuse)
        {
            entry = null;
            if (!Identify(go, out var kind, out int level, out refuse)) return false;

            if (go.TryGetComponent<OreChunk>(out var chunk)) chunk.Consume();
            else if (go.TryGetComponent<HandGrabbable>(out var grabbable)) grabbable.Stow();
            else Destroy(go);

            entry = Add(kind, level, 1);
            Save();
            Changed?.Invoke();
            return true;
        }

        /// <summary>Takes one item out of a stack and drops it out of the locker chute.</summary>
        public bool TryWithdraw(StoredKind kind, int level)
        {
            if (chute == null) return false;
            var e = entries.Find(x => x.kind == kind && x.level == level);
            if (e == null || e.count <= 0) return false;
            if (!Dispense(kind, level)) return false;
            e.count--;
            if (e.count <= 0) entries.Remove(e);
            Save();
            Changed?.Invoke();
            return true;
        }

        private bool Dispense(StoredKind kind, int level)
        {
            switch (kind)
            {
                case StoredKind.Pickaxe: chute.DispensePickaxe(level); return true;
                case StoredKind.Backpack: chute.DispenseBackpack(level); return true;
                case StoredKind.Headlamp: chute.DispenseHeadlamp(level); return true;
                case StoredKind.Scanner: if (scannerPrefab == null) return false; chute.Dispense(scannerPrefab); return true;
                case StoredKind.Dynamite: if (dynamitePrefab == null) return false; chute.Dispense(dynamitePrefab); return true;
                case StoredKind.DroneCore: if (droneCorePrefab == null) return false; chute.Dispense(droneCorePrefab); return true;
                case StoredKind.Lantern: if (lanternPrefab == null) return false; chute.Dispense(lanternPrefab); return true;
                default:
                    var prefab = ChunkPrefab((ChunkType)level);
                    if (prefab == null) return false;
                    chute.Dispense(prefab.gameObject, g => g.GetComponent<OreChunk>().KeepForever()); // stored ore never despawns
                    return true;
            }
        }

        private OreChunk ChunkPrefab(ChunkType type)
        {
            if (chunkPrefabs == null) return null;
            foreach (var p in chunkPrefabs) if (p != null && p.Type == type) return p;
            return null;
        }

        private StoredEntry Add(StoredKind kind, int level, int amount)
        {
            var e = entries.Find(x => x.kind == kind && x.level == level);
            if (e == null)
            {
                e = new StoredEntry { kind = kind, level = level, count = 0 };
                entries.Add(e);
                entries.Sort(Compare);
            }
            e.count += amount;
            return e;
        }

        /// <summary>Gear first (pickaxes best-first), then gadgets, then ores/crystals.</summary>
        private static int Compare(StoredEntry a, StoredEntry b)
        {
            int k = a.kind.CompareTo(b.kind);
            if (k != 0) return k;
            return a.kind == StoredKind.Chunk ? a.level.CompareTo(b.level) : b.level.CompareTo(a.level);
        }

        // ---------------- persistence ----------------
        private void Load()
        {
            entries.Clear();
            var json = PlayerPrefs.GetString(SaveKey, "");
            if (string.IsNullOrEmpty(json)) return;
            try
            {
                var data = JsonUtility.FromJson<SaveData>(json);
                if (data?.entries == null) return;
                foreach (var e in data.entries)
                    if (e != null && e.count > 0 && Enum.IsDefined(typeof(StoredKind), e.kind)) Add(e.kind, e.level, e.count);
            }
            catch (ArgumentException)
            {
                Debug.LogWarning("[StorageLocker] Saved locker data was unreadable and has been ignored.", this);
            }
        }

        private void Save()
        {
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(new SaveData { entries = new List<StoredEntry>(entries) }));
            PlayerPrefs.Save();
        }

        // ---------------- display helpers (panel + popups) ----------------
        private static readonly Color[] TierColors =
        {
            new Color(0.62f, 0.42f, 0.22f), new Color(0.6f, 0.62f, 0.66f), new Color(1f, 0.76f, 0.2f), new Color(0.15f, 0.9f, 0.45f),
            new Color(0.7f, 0.35f, 1f), new Color(0.45f, 0.15f, 0.85f), new Color(0.95f, 0.95f, 1f),
        };
        private static readonly Color[] RawChunkColors =
        {
            new Color(0.62f, 0.56f, 0.5f),   // Ore
            new Color(0.35f, 0.9f, 1f),      // Glowing Crystal
            new Color(0.2f, 0.9f, 0.45f),    // Emerald
            new Color(1f, 0.3f, 0.2f),       // Ruby Magma Core
            new Color(0.6f, 0.25f, 0.9f),    // Void Obsidian
            new Color(1f, 0.95f, 0.8f),      // Prismatic Star Core
            new Color(1f, 0.82f, 0.3f),      // Golden Shard
            new Color(0.9f, 0.4f, 1f),       // Rift Core
        };

        public static string DisplayName(StoredEntry e)
        {
            switch (e.kind)
            {
                case StoredKind.Pickaxe: return PickaxeItem.TierName(e.level) + " Pickaxe";
                case StoredKind.Backpack: return "Backpack Lv" + e.level;
                case StoredKind.Headlamp: return "Headlamp Lv" + e.level;
                case StoredKind.Scanner: return "Hazard Scanner";
                case StoredKind.Dynamite: return "Mining Dynamite";
                case StoredKind.DroneCore: return "Drone Core";
                case StoredKind.Lantern: return "Crystal Lantern";
                default: return ChunkInfo.DisplayName((ChunkType)e.level);
            }
        }

        public static string BadgeText(StoredEntry e)
        {
            switch (e.kind)
            {
                case StoredKind.Pickaxe: return "T" + e.level;
                case StoredKind.Backpack: return "Lv" + e.level;
                case StoredKind.Headlamp: return "HL" + e.level;
                case StoredKind.Scanner: return "SCN";
                case StoredKind.Dynamite: return "TNT";
                case StoredKind.DroneCore: return "DRN";
                case StoredKind.Lantern: return "LTN";
                default:
                    var type = (ChunkType)e.level;
                    return ChunkInfo.IsRefined(type) ? "REF" : type == ChunkType.Ore ? "ORE" : "GEM";
            }
        }

        public static Color BadgeColor(StoredEntry e)
        {
            switch (e.kind)
            {
                case StoredKind.Pickaxe: return TierColors[Mathf.Clamp(e.level - 1, 0, TierColors.Length - 1)];
                case StoredKind.Backpack: return BackpackTint.ColorFor(e.level);
                case StoredKind.Headlamp: return new Color(1f, 0.93f, 0.6f);
                case StoredKind.Scanner: return new Color(0.2f, 1f, 0.7f);
                case StoredKind.Dynamite: return new Color(0.9f, 0.15f, 0.1f);
                case StoredKind.DroneCore: return new Color(0.25f, 0.9f, 1f);
                case StoredKind.Lantern: return new Color(0.45f, 0.95f, 1f);
                default:
                    var raw = (int)ChunkInfo.Raw((ChunkType)e.level);
                    return RawChunkColors[Mathf.Clamp(raw, 0, RawChunkColors.Length - 1)];
            }
        }

        public static string Description(StoredEntry e)
        {
            var economy = PlayerEconomyManager.Instance;
            switch (e.kind)
            {
                case StoredKind.Pickaxe:
                    return "Mining damage: <b>" + (economy != null ? economy.PickaxeDamageAtTier(e.level) : e.level) + "</b> per hit\nBreaks Tier " + e.level + " barriers.\nGrip it to hold · grip again to drop.";
                case StoredKind.Backpack:
                    return "Holds <b>" + (economy != null ? economy.BackpackCapacityAtLevel(e.level) : 0) + " items</b> max.\nBring it over your shoulder to wear it.";
                case StoredKind.Headlamp:
                    var lamp = HeadlampController.Instance;
                    return lamp != null ? "Beam: <b>" + lamp.StatsFor(e.level).range.ToString("0") + " m</b>.\nHold it to your head to wear it." : "Hold it to your head to wear it.";
                case StoredKind.Scanner: return "Reveals nearby traps.\nHold it and pull the trigger to scan.";
                case StoredKind.Dynamite: return "Grab to light a 3 s fuse,\nthen throw it at an ore cluster.";
                case StoredKind.DroneCore: return "Grab it to boot up your\nCompanion Mining Drone.";
                case StoredKind.Lantern: return "Throw it: it sticks to rock and lights\nthe dark, revealing hazards + ores.";
                default:
                    var type = (ChunkType)e.level;
                    int price = economy != null ? economy.PriceOf(type) : 0;
                    return (ChunkInfo.IsRefined(type) ? "Refined" : "Mined") + " material · sells for <b>$" + price + "</b> each\nStack worth <b>$" + (price * e.count).ToString("N0") + "</b>.";
            }
        }
    }
}
