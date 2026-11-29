namespace GarMonkz.Mining
{
    using System;
    using UnityEngine;

    /// <summary>
    /// Which cave zones (1-6) the local player has reached on foot, saved in PlayerPrefs. Discovering a zone unlocks
    /// its zipline at the Hub station. Saves made before discovery existed are migrated from PlayerProgress.DeepestZone.
    /// </summary>
    public static class ZoneDiscovery
    {
        public const int ZoneCount = 6;
        private const string Key = "GarMonkz.ZoneDiscovered.";
        private static bool migrated;

        /// <summary>Raised with the zone number the first time a zone is discovered.</summary>
        public static event Action<int> Discovered;

        public static bool IsDiscovered(int zone)
        {
            Migrate();
            return PlayerPrefs.GetInt(Key + zone, 0) == 1;
        }

        /// <summary>Marks a zone discovered. Returns true only the first time.</summary>
        public static bool Discover(int zone)
        {
            if (zone < 1 || zone > ZoneCount || IsDiscovered(zone)) return false;
            PlayerPrefs.SetInt(Key + zone, 1);
            PlayerPrefs.Save();
            Discovered?.Invoke(zone);
            return true;
        }

        public static void ResetAll()
        {
            for (int z = 1; z <= ZoneCount; z++) PlayerPrefs.DeleteKey(Key + z);
            PlayerPrefs.Save();
            for (int z = 1; z <= ZoneCount; z++) Discovered?.Invoke(z); // let listeners refresh (lock state)
        }

        private static void Migrate()
        {
            if (migrated) return;
            var progress = PlayerProgress.Instance;
            if (progress == null) return; // try again once it exists
            migrated = true;
            for (int z = 1; z <= Mathf.Min(progress.DeepestZone, ZoneCount); z++) PlayerPrefs.SetInt(Key + z, 1);
        }
    }

    /// <summary>
    /// Trigger volume just inside a zone's entrance (past its tier barrier). The first time the local player enters,
    /// the zone is saved as discovered and a "Zone Discovered! Zipline Unlocked" banner + chime plays.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class ZoneDiscoveryTrigger : MonoBehaviour
    {
        [SerializeField, Range(1, ZoneDiscovery.ZoneCount)] private int zone = 1;
        [SerializeField] private string zoneName = "Zone";
        [SerializeField] private Color bannerColor = new Color(0.45f, 1f, 0.75f);

        private static GarMonkz.Events.EventAnnouncer announcer;

        public int Zone => zone;

        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        private void OnTriggerEnter(Collider other)
        {
            if (!LocalPlayerUtil.IsLocalPlayer(other)) return;
            if (!ZoneDiscovery.Discover(zone)) return;

            if (announcer == null) announcer = FindFirstObjectByType<GarMonkz.Events.EventAnnouncer>();
            if (announcer != null)
                announcer.Show("Zone " + zone + " Discovered!\n<size=65%>" + zoneName + "  ·  Lift back to the Hub inside</size>", bannerColor, 4f);
            var p = other.transform.position;
            MiningFeedback.Play(MiningSound.Upgrade, p, 0.8f);
            MiningFeedback.Play(MiningSound.Chime, p, 0.6f);
            MiningFeedback.HapticBoth(0.4f, 0.15f);
        }
    }
}
