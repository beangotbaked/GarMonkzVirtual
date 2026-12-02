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

        /// <summary>Raised after a node breaks: (node, worldPosition). Used by MiningMasteryTracker.</summary>
        public static event System.Action<OreNode, Vector3> NodeBroken;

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
            NodeBroken?.Invoke(this, transform.position);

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

            // Spawn above the top of the node's mesh so chunks never start inside the collider or the floor.
            float topY = transform.position.y + 0.4f;
            if (renderers.Length > 0)
            {
                var b = renderers[0].bounds;
                for (int r = 1; r < renderers.Length; r++) b.Encapsulate(renderers[r].bounds);
                topY = b.max.y + 0.08f;
            }

            for (int i = 0; i < dropCount; i++)
            {
                // Spawn 0.6 m above the node centre with a 0.4–0.7 m outward radial offset so
                // every chunk is fully outside the node's volume before physics begins.
                // SetPresent(false) has already disabled all node colliders at this point, so
                // there is no overlap regardless, but the extra clearance means chunks land
                // visibly around the break point and are immediately grabbable.
                float radius = Random.Range(0.4f, 0.7f);
                float angle  = Random.Range(0f, Mathf.PI * 2f);
                var outward  = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var position = transform.position + outward * radius + Vector3.up * 0.6f;

                var chunk = Instantiate(dropPrefab, position, Random.rotation);
                int harvestZone = PlayerProgress.Instance != null
                    ? PlayerProgress.Instance.ZoneAt(transform.position)
                    : 0;
                chunk.SetHarvestZone(harvestZone);
                var body  = chunk.GetComponent<Rigidbody>();
                if (body == null) continue;

                // Continuous so fast-moving chunks do not tunnel through thin platforms.
                body.collisionDetectionMode = CollisionDetectionMode.Continuous;
                // Gentle outward-and-upward pop — same feel as before but from a clear spawn point.
                var direction = (Vector3.up * 0.75f + outward * 0.55f).normalized;
                body.linearVelocity  = direction * dropPopSpeed;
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
                // Run the formation's break / regrow animation (hides breakParts, dims the rock base, etc.)
                if (present) formation.Restore(); else formation.Break();
            }

            // Always toggle every renderer on the node so the entire node — including the grey rock
            // cradle that NodeFormation dims but does NOT disable — completely disappears when broken
            // and reappears cleanly on respawn.  NodeFormation.Update only sets localScale on breakParts;
            // it never touches Renderer.enabled, so this does not conflict with the regrow animation.
            foreach (var r in renderers)
            {
                r.enabled = present;
            }

            foreach (var c in colliders)
            {
                c.enabled = present;
            }
        }
    }
}
