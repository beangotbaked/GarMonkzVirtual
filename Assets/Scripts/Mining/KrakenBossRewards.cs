namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// Victory loot shower for the Kraken boss fight. Rains high-tier ore chunks (Void, Prismatic,
    /// Rift) across the arena and awards a cash bonus to the local player's economy. The chunk
    /// prefabs are looked up through an optional <see cref="KrakenRewardsCatalog"/> component
    /// placed somewhere in the scene; if none is found the system falls back to spawning primitive
    /// "Kraken Core Shard" pickups that represent the loot visually (grey-out safe in-editor).
    /// </summary>
    public static class KrakenBossRewards
    {
        /// <summary>Called once from <see cref="AbyssalKrakenBoss"/> when the boss hits 0 HP.</summary>
        public static void ShowerRewards(KrakenBossArena arena)
        {
            if (arena == null) return;

            var catalog = KrakenRewardsCatalog.FindActive();
            int totalChunks = catalog != null ? catalog.LootChunkCount : 14;
            int cashBonus   = catalog != null ? catalog.CashBonus      : 2500;

            // Build the spawn table once so chunk ratios match the catalog setting.
            int i = 0;
            foreach (var point in arena.GetLootSpawnPoints(totalChunks))
            {
                var prefab = catalog != null ? catalog.PickPrefab(i) : null;
                if (prefab != null)
                {
                    var chunk = Object.Instantiate(prefab, point, Random.rotation);
                    chunk.SetHarvestZone(6);                      // grants the Kraken Caves bonus on sell
                    chunk.KeepForever();                           // priceless loot: do not despawn
                    var body = chunk.GetComponent<Rigidbody>();
                    if (body != null)
                    {
                        body.collisionDetectionMode = CollisionDetectionMode.Continuous;
                        body.linearVelocity  = Random.insideUnitSphere.normalized * 2.2f + Vector3.up * 1.2f;
                        body.angularVelocity = Random.insideUnitSphere * 6f;
                    }
                }
                else
                {
                    SpawnPlaceholderShard(point);
                }
                i++;
            }

            // Audio/visual shower.
            MiningFeedback.Play(MiningSound.Chime, arena.ArenaCentre, 1f);
            MiningFeedback.Play(MiningSound.Explosion, arena.ArenaCentre, 1f);
            CaveGlowFX.Burst(arena.ArenaCentre + Vector3.up * 3f, new Color(0.85f, 0.5f, 1f), 140, 14f);
            CameraShake.Shake(arena.ArenaCentre, 90f, 1.1f, 1.4f);

            // Cash bonus to the local player.
            if (PlayerEconomyManager.Instance != null && cashBonus > 0)
                PlayerEconomyManager.Instance.AwardMoney(cashBonus);

            // Persist the Kraken-defeated flag so the Baby Kraken shoulder pet slot is revealed.
            GarMonkz.Cosmetics.ShoulderPetSave.MarkKrakenDefeated();

            // Ore counter bump so the mastery tracker and leaderboards see the kill.
            if (CurrencyManager.Instance != null)
                CurrencyManager.Instance.AddOre(totalChunks);
        }

        private static void SpawnPlaceholderShard(Vector3 point)
        {
            // Tiny glowing capsule with a point light + rigidbody so the shower still looks alive
            // even when no OreChunk prefab was wired into the arena.
            var shard = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            shard.name = "KrakenCoreShard";
            shard.transform.position = point;
            shard.transform.localScale = new Vector3(0.35f, 0.75f, 0.35f);

            var rb = shard.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.linearDamping = 0.3f;
            rb.angularDamping = 0.5f;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            rb.linearVelocity = Random.insideUnitSphere.normalized * 1.6f + Vector3.up * 1.0f;
            rb.angularVelocity = Random.insideUnitSphere * 5f;

            var lightGo = new GameObject("ShardLight");
            lightGo.transform.SetParent(shard.transform, false);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.9f, 0.4f, 0.95f);
            light.intensity = 1.4f;
            light.range = 5f;
            light.shadows = LightShadows.None;

            Object.Destroy(shard, 60f);
        }
    }

    /// <summary>
    /// Optional scene-level catalog that maps the Kraken boss rewards to real chunk prefabs. Place
    /// one instance in the scene and assign up to three prefabs (e.g. VoidObsidian, PrismaticStarCore,
    /// RiftCore). The boss rewards shower will rotate through them so every player gets a mix.
    /// </summary>
    public class KrakenRewardsCatalog : MonoBehaviour
    {
        [Tooltip("How many physical chunks to rain on victory.")]
        [SerializeField] private int lootChunkCount = 14;
        [Tooltip("Flat Money bonus added to the local player on victory.")]
        [SerializeField] private int cashBonus = 2500;
        [Tooltip("Chunks rained after the boss dies (cycled in order).")]
        [SerializeField] private OreChunk[] rewardPrefabs;

        public int LootChunkCount => Mathf.Max(1, lootChunkCount);
        public int CashBonus => Mathf.Max(0, cashBonus);

        public OreChunk PickPrefab(int index)
        {
            if (rewardPrefabs == null || rewardPrefabs.Length == 0) return null;
            return rewardPrefabs[Mathf.Abs(index) % rewardPrefabs.Length];
        }

        public static KrakenRewardsCatalog FindActive() => FindFirstObjectByType<KrakenRewardsCatalog>();
    }
}
