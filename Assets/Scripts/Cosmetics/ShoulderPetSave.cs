namespace GarMonkz.Cosmetics
{
    using System;
    using UnityEngine;

    /// <summary>
    /// Persistent data for shoulder pets: which pets the local player owns, which is equipped, and
    /// whether the Abyssal Kraken Boss has ever been defeated (gates the Baby Kraken unlock slot).
    /// Saved in PlayerPrefs alongside <see cref="CosmeticsSave"/>.
    /// </summary>
    public static class ShoulderPetSave
    {
        public struct PetInfo
        {
            public string name;
            public int price;
            public Color badge;
            public string blurb;
            public bool requiresKrakenDefeated;
        }

        // Index 0 = no pet (always owned/free), 1 = Mini Crystal Golem, 2 = Baby Kraken.
        public static readonly PetInfo[] Pets =
        {
            new PetInfo { name = "No Pet",             price = 0,    badge = new Color(0.3f,  0.32f, 0.36f), blurb = "No shoulder pet equipped.",                                                                        requiresKrakenDefeated = false },
            new PetInfo { name = "Mini Crystal Golem", price = 1000, badge = new Color(0.45f, 0.95f, 1f),   blurb = "A chunky glowing crystal-and-stone golem that perches on your shoulder. Hums with cave energy.",   requiresKrakenDefeated = false },
            new PetInfo { name = "Baby Kraken",        price = 1500, badge = new Color(0.25f, 0.4f,  0.85f), blurb = "A tiny replica of the Abyssal Kraken, tamed by its defeater. Secret unlock: defeat the Kraken Boss!", requiresKrakenDefeated = true  },
        };

        private const string EquippedKey = "GarMonkz.ShoulderPet.Equipped";
        private const string OwnedKey    = "GarMonkz.ShoulderPet.Owned";
        private const string KrakenKey   = "GarMonkz.ShoulderPet.KrakenDefeated";

        /// <summary>Raised whenever ownership, equipped pet, or Kraken-defeated flag changes.</summary>
        public static event Action Changed;

        public static int EquippedPet
        {
            get
            {
                int p = PlayerPrefs.GetInt(EquippedKey, 0);
                return (p >= 0 && p < Pets.Length && Owns(p)) ? p : 0;
            }
        }

        /// <summary>True once the local player has seen the Abyssal Kraken Boss die at least once.</summary>
        public static bool KrakenEverDefeated => PlayerPrefs.GetInt(KrakenKey, 0) != 0;

        public static bool Owns(int pet) => pet == 0 || (pet > 0 && pet < Pets.Length && (PlayerPrefs.GetInt(OwnedKey, 0) & (1 << pet)) != 0);

        /// <summary>Whether this pet slot should be visible in the shop panel.</summary>
        public static bool IsPetVisible(int pet)
        {
            if (pet < 0 || pet >= Pets.Length) return false;
            return !Pets[pet].requiresKrakenDefeated || KrakenEverDefeated;
        }

        public static void Equip(int pet)
        {
            if (!Owns(pet)) return;
            PlayerPrefs.SetInt(EquippedKey, pet);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>
        /// Attempts to buy the pet with mining money. Also equips it on success.
        /// Returns false when: already owned, Kraken not defeated (for Baby Kraken), or not enough money.
        /// </summary>
        public static bool TryBuy(int pet)
        {
            if (pet <= 0 || pet >= Pets.Length || Owns(pet)) return false;
            if (Pets[pet].requiresKrakenDefeated && !KrakenEverDefeated) return false;
            var economy = GarMonkz.Mining.PlayerEconomyManager.Instance;
            if (economy == null || !economy.TrySpend(Pets[pet].price)) return false;
            PlayerPrefs.SetInt(OwnedKey, PlayerPrefs.GetInt(OwnedKey, 0) | (1 << pet));
            PlayerPrefs.SetInt(EquippedKey, pet);
            PlayerPrefs.Save();
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Marks the Abyssal Kraken Boss as defeated for this player. Called by
        /// <see cref="GarMonkz.Mining.KrakenBossRewards.ShowerRewards"/> (both networked and offline).
        /// No-op if already marked.
        /// </summary>
        public static void MarkKrakenDefeated()
        {
            if (KrakenEverDefeated) return;
            PlayerPrefs.SetInt(KrakenKey, 1);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
