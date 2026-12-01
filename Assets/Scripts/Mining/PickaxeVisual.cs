namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// Swaps the pickaxe head material per tier (iron -> gold -> glowing emerald -> glowing amethyst).
    /// On the local pickaxe it follows the PlayerEconomyManager; on networked avatars NetworkPlayerGear calls <see cref="Apply"/>.
    /// </summary>
    public class PickaxeVisual : MonoBehaviour
    {
        [SerializeField] private Renderer[] headRenderers;

        [Tooltip("Element 0 = Tier 1.")]
        [SerializeField] private Material[] tierMaterials;

        [Tooltip("On for the local player's pickaxe; off on networked avatars (they get the tier from the network).")]
        [SerializeField] private bool followLocalEconomy = true;

        private PlayerEconomyManager economy;
        private PickaxeMeshBuilder meshBuilder;

        public int CurrentTier { get; private set; }

        private void Start()
        {
            meshBuilder = GetComponent<PickaxeMeshBuilder>();

            if (!followLocalEconomy)
            {
                return;
            }

            economy = PlayerEconomyManager.Instance;
            if (economy != null)
            {
                economy.Changed += OnEconomyChanged;
                Apply(economy.PickaxeTier);
            }
        }

        private void OnDestroy()
        {
            if (economy != null)
            {
                economy.Changed -= OnEconomyChanged;
            }
        }

        public void Apply(int tier)
        {
            CurrentTier = tier;

            // Procedural mesh builder takes full visual control when present.
            if (meshBuilder != null)
            {
                meshBuilder.Rebuild(tier);
                return;
            }

            if (tierMaterials == null || tierMaterials.Length == 0 || tier < 1)
            {
                return;
            }

            var material = tierMaterials[Mathf.Clamp(tier - 1, 0, tierMaterials.Length - 1)];
            foreach (var r in headRenderers)
            {
                if (r != null) r.sharedMaterial = material;
            }
        }

        private void OnEconomyChanged()
        {
            if (economy.PickaxeTier != CurrentTier)
            {
                Apply(economy.PickaxeTier);
            }
        }
    }
}
