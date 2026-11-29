namespace GarMonkz.Mining
{
    using System;
    using UnityEngine;

    /// <summary>
    /// Local player's long-term progress, saved in PlayerPrefs: name, XP, lifetime earnings, deepest cave zone
    /// reached, cave-event breaks, and the 5 Trophy Wall trophies (which stay unlocked once earned).
    /// </summary>
    public class PlayerProgress : MonoBehaviour
    {
        public const int TrophyCount = 5;
        private const string P = "GarMonkz.Progress.";

        public static PlayerProgress Instance { get; private set; }

        [Tooltip("Interior bounds of cave Zones 1-6, used to track the deepest zone reached.")]
        [SerializeField] private Bounds[] zoneBounds = new Bounds[6];

        /// <summary>Cave zone (1-6) containing a point, or 0 outside every zone (Hub, tunnels, the Great Shaft).</summary>
        public int ZoneAt(Vector3 point)
        {
            for (int z = zoneBounds.Length - 1; z >= 0; z--) if (zoneBounds[z].Contains(point)) return z + 1;
            return 0;
        }

        /// <summary>Zone (1-6) whose bounds are closest to a point (the zone itself when inside one).</summary>
        public int NearestZone(Vector3 point)
        {
            int best = 1; float bestD = float.PositiveInfinity;
            for (int z = 0; z < zoneBounds.Length; z++)
            {
                float d = zoneBounds[z].SqrDistance(point);
                if (d < bestD) { bestD = d; best = z + 1; }
            }
            return best;
        }

        [Header("Trophy goals")]
        [SerializeField] private int goldTrophyEarnings = 1000;
        [SerializeField] private int moltenTrophyEarnings = 10000;
        [SerializeField] private int trophyXp = 100;

        public static readonly string[] TrophyNames = { "Gold Pickaxe", "Crystal Pickaxe", "Molten Pickaxe", "Void Pickaxe", "Prismatic Titan Pickaxe" };

        public event Action Changed;
        public event Action<int> TrophyUnlocked;

        public string PlayerName { get; private set; }
        public int Xp { get; private set; }
        public int LifetimeEarnings { get; private set; }
        public int DeepestZone { get; private set; }
        public int MeteorBreaks { get; private set; }
        public int RiftBreaks { get; private set; }

        private readonly bool[] unlocked = new bool[TrophyCount];
        private PlayerEconomyManager economy;
        private int lastMoney;
        private float nextZoneCheck;

        public bool IsUnlocked(int trophy) => unlocked[trophy];
        public int UnlockedCount { get { int n = 0; foreach (var u in unlocked) if (u) n++; return n; } }

        public string Requirement(int trophy)
        {
            switch (trophy)
            {
                case 0: return "Earn $" + goldTrophyEarnings.ToString("N0");
                case 1: return "Reach Zone 3";
                case 2: return "Earn $" + moltenTrophyEarnings.ToString("N0");
                case 3: return "Reach Zone 5";
                default: return "Reach Zone 6 + help break a Rift Titan";
            }
        }

        public string ProgressText(int trophy)
        {
            if (unlocked[trophy]) return "UNLOCKED";
            switch (trophy)
            {
                case 0: return "$" + Mathf.Min(LifetimeEarnings, goldTrophyEarnings).ToString("N0") + " / $" + goldTrophyEarnings.ToString("N0");
                case 1: return "Deepest: Zone " + Mathf.Max(1, DeepestZone);
                case 2: return "$" + Mathf.Min(LifetimeEarnings, moltenTrophyEarnings).ToString("N0") + " / $" + moltenTrophyEarnings.ToString("N0");
                case 3: return "Deepest: Zone " + Mathf.Max(1, DeepestZone);
                default: return ((DeepestZone >= 6 ? 1 : 0) + (RiftBreaks > 0 ? 1 : 0)) + " / 2";
            }
        }

        private void Awake()
        {
            Instance = this;
            PlayerName = PlayerPrefs.GetString(P + "Name", "");
            if (string.IsNullOrEmpty(PlayerName))
            {
                PlayerName = "Monke" + UnityEngine.Random.Range(1000, 10000);
                PlayerPrefs.SetString(P + "Name", PlayerName);
            }
            Xp = PlayerPrefs.GetInt(P + "XP", 0);
            LifetimeEarnings = PlayerPrefs.GetInt(P + "Lifetime", 0);
            DeepestZone = PlayerPrefs.GetInt(P + "DeepestZone", 0);
            MeteorBreaks = PlayerPrefs.GetInt(P + "MeteorBreaks", 0);
            RiftBreaks = PlayerPrefs.GetInt(P + "RiftBreaks", 0);
            for (int i = 0; i < TrophyCount; i++) unlocked[i] = PlayerPrefs.GetInt(P + "Trophy." + i, 0) == 1;
        }

        private void OnDestroy() { if (Instance == this) Instance = null; if (economy != null) economy.Changed -= OnEconomyChanged; }

        private void Start()
        {
            economy = PlayerEconomyManager.Instance;
            if (economy != null) { lastMoney = economy.Money; economy.Changed += OnEconomyChanged; }
            Evaluate(false);
        }

        private void Update()
        {
            if (Time.time < nextZoneCheck) return;
            nextZoneCheck = Time.time + 0.5f;
            var player = GorillaLocomotion.Player.Instance;
            if (player == null) return;
            var head = player.headCollider.transform.position;
            for (int z = zoneBounds.Length - 1; z >= 0; z--)
            {
                if (!zoneBounds[z].Contains(head)) continue;
                if (z + 1 > DeepestZone)
                {
                    DeepestZone = z + 1;
                    PlayerPrefs.SetInt(P + "DeepestZone", DeepestZone);
                    PlayerPrefs.Save();
                    Evaluate(true);
                }
                break;
            }
        }

        public void SetPlayerName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            PlayerName = name.Trim().Length > 16 ? name.Trim().Substring(0, 16) : name.Trim();
            PlayerPrefs.SetString(P + "Name", PlayerName);
            Changed?.Invoke();
        }

        public void AddXp(int amount)
        {
            if (amount <= 0) return;
            Xp += amount;
            PlayerPrefs.SetInt(P + "XP", Xp);
            Changed?.Invoke();
        }

        /// <summary>Called when a cave event this player helped with was broken (0 = Golden Meteor, 1 = Rift Titan).</summary>
        public void RegisterEventBreak(int kind)
        {
            if (kind == 0) { MeteorBreaks++; PlayerPrefs.SetInt(P + "MeteorBreaks", MeteorBreaks); }
            else { RiftBreaks++; PlayerPrefs.SetInt(P + "RiftBreaks", RiftBreaks); }
            PlayerPrefs.Save();
            Evaluate(true);
        }

        private void OnEconomyChanged()
        {
            if (economy.Money > lastMoney)
            {
                LifetimeEarnings += economy.Money - lastMoney;
                PlayerPrefs.SetInt(P + "Lifetime", LifetimeEarnings);
            }
            lastMoney = economy.Money;
            Evaluate(true);
        }

        private void Evaluate(bool announce)
        {
            bool[] now =
            {
                LifetimeEarnings >= goldTrophyEarnings,
                DeepestZone >= 3,
                LifetimeEarnings >= moltenTrophyEarnings,
                DeepestZone >= 5,
                DeepestZone >= 6 && RiftBreaks > 0,
            };
            for (int i = 0; i < TrophyCount; i++)
            {
                if (unlocked[i] || !now[i]) continue;
                unlocked[i] = true;
                PlayerPrefs.SetInt(P + "Trophy." + i, 1);
                Xp += trophyXp;
                PlayerPrefs.SetInt(P + "XP", Xp);
                if (announce)
                {
                    var player = GorillaLocomotion.Player.Instance;
                    var at = player != null ? player.headCollider.transform.TransformPoint(new Vector3(0f, 0.1f, 0.7f)) : transform.position;
                    FloatingPopup.Show("Trophy unlocked: " + TrophyNames[i] + "!", at, new Color(1f, 0.85f, 0.3f), 0.06f, 2.5f);
                    MiningFeedback.Play(MiningSound.Chime, at, 0.9f);
                    MiningFeedback.HapticBoth(0.5f, 0.2f);
                }
                TrophyUnlocked?.Invoke(i);
            }
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        [ContextMenu("Reset Progress (keep name)")]
        public void ResetProgress()
        {
            Xp = LifetimeEarnings = DeepestZone = MeteorBreaks = RiftBreaks = 0;
            for (int i = 0; i < TrophyCount; i++) { unlocked[i] = false; PlayerPrefs.DeleteKey(P + "Trophy." + i); }
            foreach (var k in new[] { "XP", "Lifetime", "DeepestZone", "MeteorBreaks", "RiftBreaks" }) PlayerPrefs.DeleteKey(P + k);
            if (economy != null) lastMoney = economy.Money;
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
