namespace GarMonkz.Mining
{
    using System.Collections;
    using UnityEngine;

    /// <summary>
    /// A breakable ore rock. Each hit punches its scale; at 0 HP it hides, drops collectible chunks,
    /// counts toward CurrencyManager's "Ore mined" total and respawns after a delay.
    /// </summary>
    public class OreNode : MonoBehaviour, IMineable
    {
        [SerializeField] private int maxHealth = 3;
        [Tooltip("Added to CurrencyManager's mined-ore counter when broken (0 = don't count).")]
        [SerializeField] private int oreReward = 1;
        [SerializeField] private float respawnSeconds = 8f;

        [Header("Drops")]
        [Tooltip("Chunk spawned when the node breaks (Ore or Glowing Crystal).")]
        [SerializeField] private OreChunk dropPrefab;
        [SerializeField] private int dropCount = 1;
        [SerializeField] private float dropPopSpeed = 1.6f;

        [Header("Hit reaction")]
        [Tooltip("Transform that is scale-punched on hit (defaults to this object).")]
        [SerializeField] private Transform visual;
        [SerializeField] private float punchAmount = 0.15f;
        [SerializeField] private float punchDuration = 0.15f;

        private Renderer[] renderers;
        private Collider[] colliders;
        private Vector3 baseScale;
        private Coroutine punchRoutine;
        private WeakSpotTarget weakSpot;
        private NodeFormation formation;

        public int Health { get; private set; }
        /// <summary>What this node drops (used e.g. by the Crystal Resonance pulse to find valuable crystals).</summary>
        public ChunkType DropType => dropPrefab != null ? dropPrefab.Type : ChunkType.Ore;
        public bool IsBroken { get; private set; }

        private void Awake()
        {
            if (visual == null)
            {
                visual = transform;
            }

            baseScale = visual.localScale;
            renderers = GetComponentsInChildren<Renderer>(true);
            colliders = GetComponentsInChildren<Collider>(true);
            Health = maxHealth;
            weakSpot = GetComponent<WeakSpotTarget>();
            formation = GetComponentInChildren<NodeFormation>(true);
        }

        private void OnDisable()
        {
            visual.localScale = baseScale;
        }

        bool IMineable.ReceiveHit(int damage, int pickaxeTier, Vector3 hitPoint) => TakeHit(damage);

        /// <summary>Applies mining damage. Returns true if the hit landed.</summary>
        public bool TakeHit(int damage)
        {
            if (IsBroken || damage <= 0)
            {
                return false;
            }

            Health -= damage;
            if (weakSpot != null) weakSpot.NotifyHit();
            if (Health <= 0)
            {
                Break();
            }
            else
            {
                if (punchRoutine != null)
                {
                    StopCoroutine(punchRoutine);
                }
                punchRoutine = StartCoroutine(Punch());
            }

            return true;
        }

        private void Break()
        {
            IsBroken = true;
            visual.localScale = baseScale;
            SetPresent(false);

            if (oreReward > 0 && CurrencyManager.Instance != null)
            {
                CurrencyManager.Instance.AddOre(oreReward);
            }

            SpawnDrops();
            CaveGlowFX.Burst(transform.position + Vector3.up * 0.3f, CaveGlowFX.ColorFor(DropType), 36, 3.5f);
            StartCoroutine(Respawn());
        }

        private void SpawnDrops()
        {
            if (dropPrefab == null)
            {
                return;
            }

            for (int i = 0; i < dropCount; i++)
            {
                var position = transform.position + Vector3.up * 0.35f + Random.insideUnitSphere * 0.08f;
                var chunk = Instantiate(dropPrefab, position, Random.rotation);
                var body = chunk.GetComponent<Rigidbody>();
                var direction = (Vector3.up + Random.insideUnitSphere * 0.6f).normalized;
                body.linearVelocity = direction * dropPopSpeed;
                body.angularVelocity = Random.insideUnitSphere * 6f;
            }
        }

        private IEnumerator Respawn()
        {
            yield return new WaitForSeconds(respawnSeconds);
            Health = maxHealth;
            IsBroken = false;
            SetPresent(true);
        }

        private IEnumerator Punch()
        {
            for (float t = 0f; t < punchDuration; t += Time.deltaTime)
            {
                float k = Mathf.Sin(t / punchDuration * Mathf.PI);
                visual.localScale = baseScale * (1f + punchAmount * k);
                yield return null;
            }

            visual.localScale = baseScale;
            punchRoutine = null;
        }

        private void SetPresent(bool present)
        {
            if (formation != null)
            {
                // the formation keeps a dark, cracked rock base while broken and grows the crystals / ore back
                if (present) formation.Restore(); else formation.Break();
            }
            else
            {
                foreach (var r in renderers)
                {
                    r.enabled = present;
                }
            }

            foreach (var c in colliders)
            {
                c.enabled = present;
            }
        }
    }
}
