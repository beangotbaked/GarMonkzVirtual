namespace GarMonkz.Shop
{
    using System;
    using UnityEngine;

    /// <summary>Saved state of the OMNI-TECH WRIST STATION (PlayerPrefs): bought, and worn on the left wrist.</summary>
    public static class OmniWatchSave
    {
        public const string KeyOwned = "GarMonkz.OmniWatchOwned";
        public const string KeyWorn = "GarMonkz.OmniWatchWorn";

        public static event Action Changed;

        public static bool Owned => PlayerPrefs.GetInt(KeyOwned, 0) == 1;
        public static bool Worn => PlayerPrefs.GetInt(KeyWorn, 0) == 1;

        public static void SetOwned()
        {
            PlayerPrefs.SetInt(KeyOwned, 1);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static void SetWorn(bool worn)
        {
            if (worn) PlayerPrefs.SetInt(KeyOwned, 1);
            PlayerPrefs.SetInt(KeyWorn, worn ? 1 : 0);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
