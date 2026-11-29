namespace GarMonkz.Mining
{
    using System;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Scene singleton that tracks the player's Ore, saves it with PlayerPrefs and keeps a world-space counter up to date.
    /// </summary>
    public class CurrencyManager : MonoBehaviour
    {
        private const string OreKey = "GarMonkz.Ore";

        public static CurrencyManager Instance { get; private set; }

        [Tooltip("World-space TextMeshPro that shows the Ore count.")]
        [SerializeField] private TMP_Text oreCounterText;

        [Tooltip("{0} is replaced by the Ore count.")]
        [SerializeField] private string counterFormat = "Ore: {0}";

        /// <summary>Raised with the new total whenever Ore changes.</summary>
        public event Action<int> OreChanged;

        public int Ore { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[CurrencyManager] A second CurrencyManager was found and disabled.", this);
                Destroy(this);
                return;
            }

            Instance = this;
            Ore = PlayerPrefs.GetInt(OreKey, 0);
            RefreshCounter();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void AddOre(int amount)
        {
            if (amount <= 0)
            {
                return;
            }

            SetOre(Ore + amount);
        }

        public bool TrySpendOre(int amount)
        {
            if (amount <= 0 || amount > Ore)
            {
                return false;
            }

            SetOre(Ore - amount);
            return true;
        }

        private void SetOre(int value)
        {
            Ore = value;
            PlayerPrefs.SetInt(OreKey, Ore);
            PlayerPrefs.Save();
            RefreshCounter();
            OreChanged?.Invoke(Ore);
        }

        private void RefreshCounter()
        {
            if (oreCounterText != null)
            {
                oreCounterText.text = string.Format(counterFormat, Ore);
            }
        }
    }
}
