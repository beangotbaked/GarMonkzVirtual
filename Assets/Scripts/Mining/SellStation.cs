namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Sell bin / chute. Its trigger zone covers the bin and the space in front of it: walking up to it (or dipping a
    /// hand, the pickaxe or the backpack in) empties the backpack for Money; a chunk tossed in is sold on its own too.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class SellStation : MonoBehaviour
    {
        [SerializeField] private TMP_Text display;
        [SerializeField] private float feedbackSeconds = 2.5f;
        [Tooltip("Minimum time between automatic backpack sales.")]
        [SerializeField] private float bagSellCooldown = 1f;

        private readonly HashSet<Collider> playerCollidersInside = new HashSet<Collider>();
        private readonly List<Collider> stale = new List<Collider>();
        private PlayerEconomyManager economy;
        private float lastBagSellTime = float.NegativeInfinity;
        private float feedbackUntil;
        private int comboTotal;

        private void Start()
        {
            economy = PlayerEconomyManager.Instance;
            if (economy == null)
            {
                Debug.LogWarning("[SellStation] No PlayerEconomyManager in the scene.", this);
            }
            ShowIdle();
        }

        private void Update()
        {
            stale.Clear();
            foreach (var c in playerCollidersInside)
            {
                if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) stale.Add(c);
            }
            foreach (var c in stale) playerCollidersInside.Remove(c);

            // Standing in the zone keeps selling whatever lands in the bag.
            if (playerCollidersInside.Count > 0)
            {
                TrySellBag();
            }

            if (feedbackUntil > 0f && Time.time > feedbackUntil)
            {
                feedbackUntil = 0f;
                comboTotal = 0;
                ShowIdle();
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (economy == null)
            {
                return;
            }

            var chunk = other.GetComponentInParent<OreChunk>();
            if (chunk != null)
            {
                if (!chunk.IsConsumed)
                {
                    int earned = economy.SellChunk(chunk.Type, chunk.HarvestZone);
                    chunk.Consume();
                    ShowSale(earned);
                    // A chunk tossed in empties the backpack too.
                    TrySellBag();
                }
                return;
            }

            if (IsLocalPlayer(other))
            {
                playerCollidersInside.Add(other);
                TrySellBag();
            }
        }

        private void OnTriggerExit(Collider other)
        {
            playerCollidersInside.Remove(other);
        }

        private void TrySellBag()
        {
            if (economy == null || economy.BagCount == 0 || Time.time - lastBagSellTime < bagSellCooldown)
            {
                return;
            }

            lastBagSellTime = Time.time;
            int earned = economy.SellBag(out _);
            if (earned > 0)
            {
                ShowSale(earned);
            }
        }

        /// <summary>Shows a sale made elsewhere (e.g. the companion drone dumping its storage) on this bin's display.</summary>
        public void ShowExternalSale(int earned)
        {
            if (earned > 0) ShowSale(earned);
        }

        private void ShowSale(int earned)
        {
            comboTotal = Time.time < feedbackUntil ? comboTotal + earned : earned;
            feedbackUntil = Time.time + feedbackSeconds;
            if (display != null)
            {
                display.text = "<color=#7CFC00>+$" + comboTotal + " Sold!</color>\n<size=55%>Balance: $" + economy.Money + "</size>";
            }
            MiningFeedback.Play(MiningSound.Cash, transform.position, 0.8f);
            MiningFeedback.HapticBoth(0.5f, 0.1f);
        }

        private void ShowIdle()
        {
            if (display == null)
            {
                return;
            }

            var sb = new System.Text.StringBuilder("SELL BIN\n<size=42%>");
            for (int i = 0; i < ChunkInfo.RawCount; i++)
            {
                var type = (ChunkType)i;
                sb.Append(ChunkInfo.DisplayName(type)).Append(" $").Append(economy != null ? economy.PriceOf(type) : 0);
                sb.Append(i % 3 == 2 ? "\n" : i < ChunkInfo.RawCount - 1 ? "  ·  " : "");
            }
            display.text = sb.Append("\n<color=#FFC34D>Refined ingots & gems x").Append(ChunkInfo.RefinedMultiplier.ToString("0.#")).Append("</color></size>").ToString();
        }

        private static bool IsLocalPlayer(Collider c) => LocalPlayerUtil.IsLocalPlayer(c);
    }
}
