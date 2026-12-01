namespace GarMonkz.Survival
{
    using GarMonkz.Events;
    using GarMonkz.Mining;
    using GarMonkz.Shop;
    using UnityEngine;

    /// <summary>
    /// Applies the high-stakes death penalty when the local player dies to a Cave-In collapse
    /// or Kraken Caves hazard. Hooked into PlayerHealth.Died.
    ///
    /// Penalty:
    ///   - Clear/drop current unbanked Backpack contents.
    ///   - Destroy any physically equipped pickaxe and reset PickaxeTier to starter (Tier 1).
    ///   - Deduct $250 from Money, clamped at $0.
    ///   - Respawn is handled by PlayerHealth itself (its respawnPoint should be the Overworld
    ///     Sky-Pillar so that the dramatic respawn always lands there).
    ///
    /// Hazards call <see cref="MarkCollapseDeath"/> right before dealing fatal damage; the Died
    /// event hands off to <see cref="OnDied"/> here, which reads+clears that flag.
    /// </summary>
    public class CollapseDeathPenalty : MonoBehaviour
    {
        public static CollapseDeathPenalty Instance { get; private set; }

        private static bool pendingCollapse;

        /// <summary>Called by a hazard before applying fatal damage, so the Died handler knows this was a collapse death.</summary>
        public static void MarkCollapseDeath() => pendingCollapse = true;

        /// <summary>True when a collapse death penalty is pending (handy for VFX hooks).</summary>
        public static bool IsCollapseDeathPending => pendingCollapse;

        [Header("Penalty")]
        [SerializeField] private int moneyPenalty = 250;
        [SerializeField, Tooltip("Reset the player's PickaxeTier back to 1 (Wooden) on collapse death.")]
        private bool resetPickaxeOwnership = true;
        [SerializeField, Tooltip("Clear all stored backpack contents on collapse death.")]
        private bool clearBackpack = true;

        [Header("Drop prefabs (optional)")]
        [Tooltip("If any are wired, the player's lost backpack contents also physically drop at the death location (one chunk per unit held). Indexed by raw ChunkType (0=Ore, 1=Crystal...).")]
        [SerializeField] private OreChunk[] chunkDropPrefabs;

        [SerializeField] private float dropScatter = 0.6f;

        [Header("Announce")]
        [SerializeField] private EventAnnouncer announcer;
        [SerializeField] private Color messageColor = new Color(1f, 0.3f, 0.3f);

        private Vector3 lastDeathPos;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (PlayerHealth.Local != null)
            {
                PlayerHealth.Local.Died     -= OnDied;
                PlayerHealth.Local.Damaged  -= OnDamaged;
            }
        }

        private void Start()
        {
            Hook();
        }

        private void OnEnable()
        {
            Hook();
        }

        private void Hook()
        {
            // PlayerHealth.Local may not exist yet when Awake fires; retry here.
            if (PlayerHealth.Local != null)
            {
                PlayerHealth.Local.Died    -= OnDied;
                PlayerHealth.Local.Damaged -= OnDamaged;
                PlayerHealth.Local.Died    += OnDied;
                PlayerHealth.Local.Damaged += OnDamaged;
            }
        }

        private void OnDamaged(float amount)
        {
            // Capture the death position just before DieAndRespawn teleports the rig to Sky-Pillar.
            if (PlayerHealth.Local != null && PlayerHealth.Local.Current <= 0f)
            {
                var p = GorillaLocomotion.Player.Instance;
                if (p != null) lastDeathPos = p.headCollider.transform.position;
            }
        }

        private void OnDied()
        {
            // Hook called every frame, but Died is only raised once per death — guard anyway.
            if (!pendingCollapse) return;
            pendingCollapse = false;

            var economy = PlayerEconomyManager.Instance;
            if (economy == null) return;

            // 1. Drop (or clear) backpack contents
            if (clearBackpack)
            {
                int totalDropped = 0;
                int totalValueLost = 0;
                for (int i = 0; i < ChunkInfo.Count; i++)
                {
                    int held = economy.StoredCount((ChunkType)i);
                    if (held <= 0) continue;
                    totalDropped += held;
                    totalValueLost += held * economy.PriceOf((ChunkType)i);
                    SpawnDroppedChunks((ChunkType)i, held);
                }
                economy.ClearBackpack();
                if (totalDropped > 0)
                {
                    Announce("<color=#FF5555>You lost " + totalDropped + " chunk" + (totalDropped == 1 ? "" : "s")
                        + " worth $" + totalValueLost.ToString("N0") + " in the collapse!</color>", 4.5f);
                }
            }

            // 2. Destroy equipped pickaxe and reset ownership
            if (resetPickaxeOwnership)
            {
                DestroyEquippedPickaxe();
                economy.ResetPickaxeToStarter();
            }

            // 3. Deduct money (clamped)
            if (moneyPenalty > 0 && economy.Money > 0)
            {
                int deducted = economy.DeductMoneyClamped(moneyPenalty);
                Announce("<color=#FF5555>-$" + deducted.ToString("N0") + " collapse recovery fee</color>", 3.5f);
            }

            // 4. Big dramatic announce
            Announce("<color=#FF2222>CAVE COLLAPSE — ejected to the Sky-Pillar!</color>", 6f);
            MiningFeedback.Play(MiningSound.Explosion, lastDeathPos, 0.9f);
            MiningFeedback.HapticBoth(0.9f, 0.6f);
        }

        private void DestroyEquippedPickaxe()
        {
            var player = GorillaLocomotion.Player.Instance;
            if (player == null) return;

            // Release held items and then destroy any PickaxeItem instances that were in the hands.
            foreach (var g in GearItem.All)
            {
                if (g is PickaxeItem px && px != null && px.IsHeld)
                {
                    var hand = px.Holder;
                    if (hand != null) hand.ReleaseHeld();
                    Destroy(px.gameObject);
                }
            }
            var economy = PlayerEconomyManager.Instance;
            if (economy != null) economy.SetEquippedPickaxe(0, 0);
        }

        private void SpawnDroppedChunks(ChunkType type, int count)
        {
            if (chunkDropPrefabs == null || chunkDropPrefabs.Length == 0) return;
            int rawIdx = (int)ChunkInfo.Raw(type);
            if (rawIdx < 0 || rawIdx >= chunkDropPrefabs.Length) return;
            var prefab = chunkDropPrefabs[rawIdx];
            if (prefab == null) return;

            for (int i = 0; i < count; i++)
            {
                var offset = Random.insideUnitSphere * dropScatter; offset.y = Mathf.Abs(offset.y);
                var chunk = Instantiate(prefab, lastDeathPos + offset, Random.rotation);
                var body = chunk.GetComponent<Rigidbody>();
                if (body != null) body.linearVelocity = Random.insideUnitSphere * 1.8f + Vector3.up * 0.8f;
            }
        }

        private void Announce(string msg, float seconds)
        {
            var a = announcer != null ? announcer : FindFirstObjectByType<EventAnnouncer>();
            if (a != null) { a.Show(msg, messageColor, seconds); return; }
            FloatingPopup.Show(msg, lastDeathPos + Vector3.up * 0.2f, messageColor, 0.07f, seconds);
        }
    }
}
