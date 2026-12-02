namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// A small, shadowless point light that makes a glowing crystal cluster / ore node light the rock around it.
    /// <see cref="CaveGlowFX"/> decides which ones are on (nearest to the player); this fades it in/out smoothly, adds a
    /// gentle shimmer, and stays dark while its ore node is mined out.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class CrystalGlowLight : MonoBehaviour
    {
        [SerializeField] private float baseIntensity = 1.4f;
        [Tooltip("Higher = kept on from further away (e.g. Mega-Geodes).")]
        [SerializeField] private float priority = 1f;
        [SerializeField] private float shimmer = 0.12f;
        [Tooltip("Optional: dark while this node is broken.")]
        [SerializeField] private OreNode node;

        private Light glow;
        private bool budgetOn;
        private float level;
        private float seed;

        internal float SortKey;
        public float Priority => priority;
        public bool WantsLight => node == null || !node.IsBroken;
        public bool IsLit => glow != null && glow.enabled;

        private void Awake()
        {
            glow = GetComponent<Light>();
            // Quest polish: small crystal-cluster point lights never cast shadows on Quest — the
            // per-light shadow pass would wipe the GPU budget in a chamber that has dozens of them.
            // Reassert LightShadows.None here so an authored prefab accidentally shipped with
            // shadows on can't slip through.
            if (glow != null) glow.shadows = LightShadows.None;
            glow.enabled = false;
            seed = Random.value * 10f;
        }

        private void OnEnable() => CaveGlowFX.Register(this);
        private void OnDisable() => CaveGlowFX.Unregister(this);

        internal void SetBudgetOn(bool on) => budgetOn = on;

        private void Update()
        {
            float target = budgetOn && WantsLight ? 1f : 0f;
            level = Mathf.MoveTowards(level, target, Time.deltaTime * 2.5f);
            glow.enabled = level > 0.01f;
            if (glow.enabled) glow.intensity = baseIntensity * level * (1f + shimmer * Mathf.Sin(Time.time * 2.1f + seed));
        }
    }
}
