namespace GarMonkz.Shop
{
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// The OMNI watch's virtual Sell Bin: a glowing holographic deposit orb beside the wrist. Any ore / crystal / ingot
    /// brought into it sells on the spot for Money; touching the orb to your backpack (reach the left hand over the
    /// shoulder) sells the whole bag.
    /// </summary>
    [RequireComponent(typeof(SphereCollider))]
    public class HoloSellOrb : MonoBehaviour
    {
        [SerializeField] private float backpackReach = 0.32f;
        [SerializeField] private Renderer glow;
        [SerializeField] private Color color = new Color(1f, 0.82f, 0.3f);

        private float pulse, nextBagSale;
        private MaterialPropertyBlock block;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        public int LastSale { get; private set; }
        public int TotalSold { get; private set; }
        public int ItemsSold { get; private set; }

        private void Awake() => block = new MaterialPropertyBlock();

        private void OnTriggerEnter(Collider other)
        {
            var economy = PlayerEconomyManager.Instance;
            var chunk = other.GetComponentInParent<OreChunk>();
            if (economy == null || chunk == null || chunk.IsConsumed) return;
            int earned = economy.SellChunk(chunk.Type, chunk.HarvestZone);
            var holder = chunk.Holder;
            chunk.Consume();
            Sold(earned, 1);
            if (holder != null) holder.Pulse(0.4f, 0.06f);
        }

        private void Update()
        {
            var economy = PlayerEconomyManager.Instance;
            var bag = BackpackInventory.Local;
            if (economy != null && bag != null && economy.BagCount > 0 && Time.time >= nextBagSale
                && (bag.transform.position - transform.position).sqrMagnitude < backpackReach * backpackReach)
            {
                nextBagSale = Time.time + 1f;
                int earned = economy.SellBag(out int sold);
                if (sold > 0) { Sold(earned, sold); MiningFeedback.HapticBoth(0.5f, 0.15f); }
            }

            pulse = Mathf.MoveTowards(pulse, 0f, Time.deltaTime * 2f);
            transform.Rotate(0f, 60f * Time.deltaTime, 0f, Space.Self);
            if (glow != null)
            {
                glow.GetPropertyBlock(block);
                block.SetColor(EmissionId, color * (1.2f + 0.4f * Mathf.Sin(Time.time * 3f) + 3f * pulse));
                glow.SetPropertyBlock(block);
            }
        }

        private void Sold(int earned, int count)
        {
            LastSale = earned; TotalSold += earned; ItemsSold += count;
            pulse = 1f;
            MiningFeedback.Play(MiningSound.Cash, transform.position, 0.8f);
            CaveGlowFX.Sparks(transform.position, color, 14);
            FloatingPopup.Show("+$" + earned.ToString("N0") + (count > 1 ? "  (" + count + " items)" : ""), transform.position + Vector3.up * 0.08f, new Color(0.5f, 1f, 0.5f), 0.04f, 1.3f);
        }
    }
}
