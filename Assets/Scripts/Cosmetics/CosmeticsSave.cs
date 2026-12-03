namespace GarMonkz.Cosmetics
{
    using System;
    using UnityEngine;

    /// <summary>
    /// The local player's cosmetics, saved in PlayerPrefs: fur colour (free, chosen from <see cref="FurColors"/>), which
    /// hats are owned (bought with mining money) and which one is worn. Hat indices: 0 = none, 1..5 = <see cref="Hats"/>.
    /// </summary>
    public static class CosmeticsSave
    {
        public struct HatInfo { public string name; public int price; public Color badge; public string blurb; }

        public static readonly HatInfo[] Hats =
        {
            new HatInfo { name = "No Hat", price = 0, badge = new Color(0.3f, 0.32f, 0.36f), blurb = "Show off that fur." },
            new HatInfo { name = "Miner Helmet", price = 150, badge = new Color(1f, 0.8f, 0.15f), blurb = "Hard hat with a working-look headlamp. A true digger's lid." },
            new HatInfo { name = "Party Hat", price = 250, badge = new Color(1f, 0.35f, 0.75f), blurb = "Striped cone with a pom-pom. Every day is a party in the mines." },
            new HatInfo { name = "Cowboy Hat", price = 400, badge = new Color(0.7f, 0.45f, 0.25f), blurb = "Wide brim, dented crown. Yeehaw, monke." },
            new HatInfo { name = "Top Hat", price = 600, badge = new Color(0.12f, 0.12f, 0.14f), blurb = "Tall, black and classy, with a crimson band." },
            new HatInfo { name = "Crystal Crown", price = 1200, badge = new Color(0.35f, 0.95f, 1f), blurb = "Gold crown set with glowing cave crystals. Royalty of the deep." },
        };

        public static readonly (string name, Color color)[] FurColors =
        {
            ("Classic Black", new Color(0.16f, 0.15f, 0.16f)), ("Silverback", new Color(0.55f, 0.55f, 0.58f)),
            ("Chestnut Brown", new Color(0.42f, 0.27f, 0.16f)), ("Ginger", new Color(0.86f, 0.46f, 0.18f)),
            ("Golden", new Color(0.95f, 0.76f, 0.3f)), ("Snow White", new Color(0.92f, 0.92f, 0.95f)),
            ("Ruby Red", new Color(0.75f, 0.15f, 0.18f)), ("Ocean Blue", new Color(0.2f, 0.42f, 0.88f)),
            ("Jungle Green", new Color(0.25f, 0.6f, 0.3f)), ("Royal Purple", new Color(0.52f, 0.3f, 0.78f)),
            ("Bubblegum Pink", new Color(0.96f, 0.52f, 0.72f)), ("Crystal Cyan", new Color(0.3f, 0.86f, 0.92f)),
        };

        private const string FurKey = "GarMonkz.Cosmetics.Fur";
        private const string HatKey = "GarMonkz.Cosmetics.Hat";
        private const string OwnedKey = "GarMonkz.Cosmetics.OwnedHats";
        private const string FurRKey      = "GarMonkz.Cosmetics.FurR";
        private const string FurGKey      = "GarMonkz.Cosmetics.FurG";
        private const string FurBKey      = "GarMonkz.Cosmetics.FurB";
        private const string FurCustomKey = "GarMonkz.Cosmetics.FurCustom";

        /// <summary>Raised whenever fur, hat or ownership changes.</summary>
        public static event Action Changed;

        public static int FurIndex => Mathf.Clamp(PlayerPrefs.GetInt(FurKey, 0), 0, FurColors.Length - 1);
        /// <summary>Returns the custom RGB colour if set via the slider board, otherwise the preset palette colour.</summary>
        public static Color FurColor
        {
            get
            {
                if (PlayerPrefs.GetInt(FurCustomKey, 0) == 1)
                    return new Color(
                        PlayerPrefs.GetFloat(FurRKey, 0.5f),
                        PlayerPrefs.GetFloat(FurGKey, 0.5f),
                        PlayerPrefs.GetFloat(FurBKey, 0.5f));
                return FurColors[FurIndex].color;
            }
        }
        public static int EquippedHat
        {
            get { int h = PlayerPrefs.GetInt(HatKey, 0); return h >= 0 && h < Hats.Length && Owns(h) ? h : 0; }
        }

        public static bool Owns(int hat) => hat == 0 || (hat > 0 && hat < Hats.Length && (PlayerPrefs.GetInt(OwnedKey, 0) & (1 << hat)) != 0);

        public static void SetFur(int index)
        {
            PlayerPrefs.SetInt(FurCustomKey, 0);
            index = Mathf.Clamp(index, 0, FurColors.Length - 1);
            if (index == FurIndex && PlayerPrefs.HasKey(FurKey)) return;
            PlayerPrefs.SetInt(FurKey, index); PlayerPrefs.Save(); Changed?.Invoke();
        }

        /// <summary>Sets a fully custom RGB fur colour from the physical slider board, persists it and notifies listeners.</summary>
        public static void SetFurRgb(Color c)
        {
            PlayerPrefs.SetFloat(FurRKey, Mathf.Clamp01(c.r));
            PlayerPrefs.SetFloat(FurGKey, Mathf.Clamp01(c.g));
            PlayerPrefs.SetFloat(FurBKey, Mathf.Clamp01(c.b));
            PlayerPrefs.SetInt(FurCustomKey, 1);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static void Equip(int hat)
        {
            if (!Owns(hat)) return;
            PlayerPrefs.SetInt(HatKey, hat); PlayerPrefs.Save(); Changed?.Invoke();
        }

        /// <summary>Buys a hat with mining money (and wears it). False if already owned or too expensive.</summary>
        public static bool TryBuy(int hat)
        {
            if (hat <= 0 || hat >= Hats.Length || Owns(hat)) return false;
            var economy = GarMonkz.Mining.PlayerEconomyManager.Instance;
            if (economy == null || !economy.TrySpend(Hats[hat].price)) return false;
            PlayerPrefs.SetInt(OwnedKey, PlayerPrefs.GetInt(OwnedKey, 0) | (1 << hat));
            PlayerPrefs.SetInt(HatKey, hat);
            PlayerPrefs.Save(); Changed?.Invoke();
            return true;
        }

        public static string PlayerName
        {
            get
            {
                var p = GarMonkz.Mining.PlayerProgress.Instance;
                var n = p != null && !string.IsNullOrEmpty(p.PlayerName) ? p.PlayerName : PlayerPrefs.GetString("GarMonkz.Progress.Name", "Monke");
                return n.Length > 16 ? n.Substring(0, 16) : n;
            }
        }
    }
}
