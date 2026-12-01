namespace GarMonkz.Mining
{
    using System;
    using UnityEngine;

    /// <summary>
    /// Persistent singleton that tracks per-zone ore-break counts and Zone-6 co-op node
    /// destructions. Fires <see cref="Changed"/> whenever any value advances.
    /// Subscribe to this in TechShopPanel to reveal the hidden Night-Vision Goggles slot.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public class MiningMasteryTracker : MonoBehaviour
    {
        public static MiningMasteryTracker Instance { get; private set; }

        /// <summary>Raised after any mastery value changes (zone mine count or coop breaks).</summary>
        public event Action Changed;

        private const string KeyPrefix = "GarMonkz.Mastery.Zone.";
        private const string KeyCoop   = "GarMonkz.Mastery.CoopBreaks";

        // Zone 1-6 quotas: index 0 = zone 1
        public static readonly int[] Quotas = { 10, 25, 35, 45, 60, 75 };
        private const int ZoneCount = 6;

        private readonly int[] mined = new int[ZoneCount];

        public int CoopNodesDestroyed { get; private set; }

        public bool AllQuotasMet
        {
            get
            {
                for (int i = 0; i < ZoneCount; i++)
                    if (mined[i] < Quotas[i]) return false;
                return true;
            }
        }

        public int ZoneMineCount(int zone)
            => (zone >= 1 && zone <= ZoneCount) ? mined[zone - 1] : 0;

        public int ZoneQuota(int zone)
            => (zone >= 1 && zone <= ZoneCount) ? Quotas[zone - 1] : 0;

        // ---- Unity lifecycle ----

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            Load();
        }

        private void Start()
        {
            OreNode.NodeBroken += OnNodeBroken;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            OreNode.NodeBroken -= OnNodeBroken;
        }

        // ---- ore event handler ----

        private void OnNodeBroken(OreNode node, Vector3 position)
        {
            if (PlayerProgress.Instance == null) return;
            int zone = PlayerProgress.Instance.ZoneAt(position);
            if (zone < 1 || zone > ZoneCount) return;

            int idx  = zone - 1;
            int prev = mined[idx];
            mined[idx]++;
            PlayerPrefs.SetInt(KeyPrefix + zone, mined[idx]);
            PlayerPrefs.Save();

            // Always fire so the shop panel can show live progress on every mine.
            Changed?.Invoke();
        }

        // ---- co-op node tracking ----

        public void RegisterCoopBreak()
        {
            CoopNodesDestroyed++;
            PlayerPrefs.SetInt(KeyCoop, CoopNodesDestroyed);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        // ---- persistence ----

        private void Load()
        {
            for (int i = 0; i < ZoneCount; i++)
                mined[i] = PlayerPrefs.GetInt(KeyPrefix + (i + 1), 0);
            CoopNodesDestroyed = PlayerPrefs.GetInt(KeyCoop, 0);
        }

        [ContextMenu("Reset All Mastery")]
        public void ResetAll()
        {
            for (int i = 0; i < ZoneCount; i++)
            {
                mined[i] = 0;
                PlayerPrefs.SetInt(KeyPrefix + (i + 1), 0);
            }
            CoopNodesDestroyed = 0;
            PlayerPrefs.SetInt(KeyCoop, 0);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
