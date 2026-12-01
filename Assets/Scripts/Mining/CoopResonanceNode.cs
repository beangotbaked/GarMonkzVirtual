namespace GarMonkz.Mining
{
    using System.Collections;
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// Zone-6 co-operative resonance node. Requires 2 or more different players to swing at it
    /// within <see cref="coopWindow"/> seconds before damage is applied.
    /// Each shatter increments <see cref="MiningMasteryTracker.CoopNodesDestroyed"/>.
    ///
    /// Uses OnTriggerEnter rather than IMineable so it can identify the attacking pickaxe's owner
    /// without modifying PickaxeMiner. The node's collider must be a trigger; a PickaxeMiner
    /// Component (anywhere in the hitting object's parent chain) is required to register a hit.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class CoopResonanceNode : MonoBehaviour
    {
        [Header("Combat")]
        [SerializeField] private int maxHealth = 50;
        [SerializeField] private float coopWindow = 2.5f;
        [Tooltip("Allow a solo player to break the node (useful for single-player testing).")]
        [SerializeField] private bool soloBreakable = false;
        [SerializeField] private float minSwingSpeed = 1.2f;
        [SerializeField] private float hitCooldownPerMiner = 0.6f;

        [Header("Visuals")]
        [SerializeField] private Transform visual;
        [SerializeField] private float punchAmount = 0.12f;
        [SerializeField] private float punchDuration = 0.14f;
        [SerializeField] private ChunkType glowType = ChunkType.VoidObsidian;

        [Header("Respawn")]
        [SerializeField] private float respawnSeconds = 20f;

        private int health;
        private bool broken;
        private Vector3 baseScale;
        private Coroutine punchRoutine;

        // Per-miner cooldown: instanceID → next allowed hit time
        private readonly Dictionary<int, float> hitTimestamps = new Dictionary<int, float>();
        // Recent unique hitter IDs within the coop window
        private readonly List<(int id, float time)> recentHits = new List<(int, float)>();

        private void Awake()
        {
            health    = maxHealth;
            baseScale = visual != null ? visual.localScale : transform.localScale;
            // ensure trigger
            var col = GetComponent<Collider>();
            col.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (broken) return;

            // Only react to swinging pickaxes
            var miner = other.GetComponentInParent<PickaxeMiner>();
            if (miner == null) return;

            // Speed guard (the rigidbody belongs to the pickaxe head)
            var rb = other.attachedRigidbody ?? other.GetComponentInParent<Rigidbody>();
            if (rb != null && rb.linearVelocity.magnitude < minSwingSpeed) return;

            int minerId = miner.gameObject.GetInstanceID();

            // Per-miner cooldown
            if (hitTimestamps.TryGetValue(minerId, out float next) && Time.time < next) return;
            hitTimestamps[minerId] = Time.time + hitCooldownPerMiner;

            // Register hit in the coop tracker
            float now = Time.time;
            recentHits.RemoveAll(h => now - h.time > coopWindow || h.id == minerId);
            recentHits.Add((minerId, now));

            int uniqueMiners = recentHits.Count;
            bool coopValid = soloBreakable ? true : uniqueMiners >= 2;

            if (!coopValid)
            {
                // Show prompt if this is the first hit in a window
                if (uniqueMiners == 1 && Time.time - lastHintTime > 2f)
                {
                    lastHintTime = Time.time;
                    var pos = transform.position + Vector3.up * 0.4f;
                    FloatingPopup.Show("⚡ Strike together!", pos, new Color(1f, 0.85f, 0.2f), 0.07f, 1.5f);
                }
                // Still play a hit reaction so solo players know the node is there
                PlayPunch();
                return;
            }

            // Coop confirmed — apply damage
            int damage = miner.CurrentDamage > 0 ? miner.CurrentDamage : 1;
            health -= damage;
            PlayPunch();
            CaveGlowFX.Burst(transform.position, CaveGlowFX.ColorFor(glowType), 12, 2f);

            if (health <= 0) Shatter();
        }

        private float lastHintTime = float.NegativeInfinity;

        private void Shatter()
        {
            broken = true;
            SetVisible(false);
            CaveGlowFX.Burst(transform.position + Vector3.up * 0.3f, CaveGlowFX.ColorFor(glowType), 48, 4.5f);
            MiningFeedback.Play(MiningSound.Shatter, transform.position, 1f);

            if (MiningMasteryTracker.Instance != null)
                MiningMasteryTracker.Instance.RegisterCoopBreak();

            FloatingPopup.Show(
                "<color=#7CFC00>Resonance Node Shattered!</color>",
                transform.position + Vector3.up * 0.5f,
                new Color(0.4f, 1f, 0.5f), 0.08f, 2.5f);

            recentHits.Clear();
            hitTimestamps.Clear();
            StartCoroutine(Respawn());
        }

        private IEnumerator Respawn()
        {
            yield return new WaitForSeconds(respawnSeconds);
            health = maxHealth;
            broken = false;
            SetVisible(true);
        }

        private void PlayPunch()
        {
            if (punchRoutine != null) StopCoroutine(punchRoutine);
            punchRoutine = StartCoroutine(PunchRoutine());
        }

        private IEnumerator PunchRoutine()
        {
            var t = visual != null ? visual : transform;
            for (float elapsed = 0f; elapsed < punchDuration; elapsed += Time.deltaTime)
            {
                float k = Mathf.Sin(elapsed / punchDuration * Mathf.PI);
                t.localScale = baseScale * (1f + punchAmount * k);
                yield return null;
            }
            t.localScale = baseScale;
            punchRoutine = null;
        }

        private void SetVisible(bool on)
        {
            foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = on;
            foreach (var c in GetComponentsInChildren<Collider>())  c.enabled = on;
        }
    }
}
