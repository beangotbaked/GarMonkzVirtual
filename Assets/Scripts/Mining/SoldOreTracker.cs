namespace GarMonkz.Mining
{
    using System;
    using UnityEngine;

    /// <summary>
    /// Persistent per-zone sold-ore tally that drives the Kraken Caves unlock. Counts every chunk the local player
    /// SELLS (bag drains at the Sell Bin, holographic sell orb, companion drone auto-sell, lone chunks tossed in),
    /// split by the zone the chunk was harvested in. Kraken-Key ownership and consumption is persisted here too
    /// so the key survives scene reloads and the chained door stays open for a player who already forged it.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public class SoldOreTracker : MonoBehaviour
    {
        public static SoldOreTracker Instance { get; private set; }

        /// <summary>Raised after any sold-ore / key value changes.</summary>
        public event Action Changed;

        /// <summary>Sold-ore quota from Zone 1-5 (combined) needed for the Kraken Key.</summary>
        public const int LowerZonesQuota = 50;

        /// <summary>Sold-ore quota from Zone 6 (alone) needed for the Kraken Key.</summary>
        public const int Zone6Quota = 25;

        /// <summary>Cash cost to forge the Ore-Forged Kraken Key at the Shop inside the mines.</summary>
        public const int KrakenKeyCost = 10000;

        private const string KeyPrefix = "GarMonkz.SoldOre.Zone.";
        private const string KeyKeyForged = "GarMonkz.KrakenKey.Forged";
        private const string KeyKeyConsumed = "GarMonkz.KrakenKey.Consumed";
        private const int ZoneCount = 6;

        private readonly int[] soldByZone = new int[ZoneCount];

        /// <summary>Total chunks sold that were harvested in Zones 1-5.</summary>
        public int SoldLowerZones
        {
            get { int n = 0; for (int i = 0; i < 5; i++) n += soldByZone[i]; return n; }
        }

        /// <summary>Total chunks sold that were harvested in Zone 6.</summary>
        public int SoldZone6 => soldByZone[5];

        /// <summary>Number of ores sold from a single cave zone (1-6).</summary>
        public int SoldInZone(int zone) => (zone >= 1 && zone <= ZoneCount) ? soldByZone[zone - 1] : 0;

        /// <summary>True once the three forge requirements (ores + cash) are simultaneously met.</summary>
        public bool CanForgeKrakenKey
        {
            get
            {
                if (KeyForged) return false;
                if (SoldLowerZones < LowerZonesQuota) return false;
                if (SoldZone6 < Zone6Quota) return false;
                var econ = PlayerEconomyManager.Instance;
                return econ != null && econ.Money >= KrakenKeyCost;
            }
        }

        /// <summary>True once the sold-ore quotas are met (cash may be short).</summary>
        public bool QuotasMet => SoldLowerZones >= LowerZonesQuota && SoldZone6 >= Zone6Quota;

        /// <summary>True once the Ore-Forged Kraken Key has been forged at the shop (persistent).</summary>
        public bool KeyForged { get; private set; }

        /// <summary>True once the forged key has been consumed on the chained Kraken Door (persistent).</summary>
        public bool KeyConsumed { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            Load();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// Registers that <paramref name="count"/> chunks harvested in zone <paramref name="zone"/> (1-6) were just
        /// sold. Chunks harvested outside the six cave zones (hub, surface, tunnels) are ignored for the quota.
        /// </summary>
        public void RegisterSold(int zone, int count)
        {
            if (count <= 0 || zone < 1 || zone > ZoneCount) return;
            soldByZone[zone - 1] += count;
            PlayerPrefs.SetInt(KeyPrefix + zone, soldByZone[zone - 1]);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>Marks the Ore-Forged Kraken Key as forged (called by the shop when the player claims it).</summary>
        public void MarkKeyForged()
        {
            if (KeyForged) return;
            KeyForged = true;
            PlayerPrefs.SetInt(KeyKeyForged, 1);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>Marks the key as consumed on the chained door — the door stays open from here on.</summary>
        public void MarkKeyConsumed()
        {
            if (KeyConsumed) return;
            KeyConsumed = true;
            PlayerPrefs.SetInt(KeyKeyConsumed, 1);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        private void Load()
        {
            for (int i = 0; i < ZoneCount; i++)
                soldByZone[i] = Mathf.Max(0, PlayerPrefs.GetInt(KeyPrefix + (i + 1), 0));
            KeyForged = PlayerPrefs.GetInt(KeyKeyForged, 0) == 1;
            KeyConsumed = PlayerPrefs.GetInt(KeyKeyConsumed, 0) == 1;
        }

        [ContextMenu("Reset Sold-Ore Progress")]
        public void ResetAll()
        {
            for (int i = 0; i < ZoneCount; i++)
            {
                soldByZone[i] = 0;
                PlayerPrefs.SetInt(KeyPrefix + (i + 1), 0);
            }
            KeyForged = false;
            KeyConsumed = false;
            PlayerPrefs.SetInt(KeyKeyForged, 0);
            PlayerPrefs.SetInt(KeyKeyConsumed, 0);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
