namespace GarMonkz.Events
{
    using GarMonkz.Mining;
    using GarMonkz.Survival;
    using UnityEngine;

    /// <summary>
    /// A falling cave-in boulder. Spawned high above a CollapseZone during a Cave-In Event,
    /// falls under gravity, and on impact with the local player deals fatal damage with the
    /// Collapse penalty tagged. Self-destroys after <see cref="lifetime"/> seconds.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(Collider))]
    public class FallingBoulder : MonoBehaviour
    {
        [Tooltip("Damage dealt on contact with the local player (default: fatal).")]
        [SerializeField] private float impactDamage = 999f;

        [Tooltip("Seconds before the boulder vanishes after spawning.")]
        [SerializeField] private float lifetime = 12f;

        [Tooltip("Boulder is destroyed this many seconds after first ground impact.")]
        [SerializeField] private float settleSeconds = 4f;

        [Tooltip("Scale randomisation range (mult of base scale).")]
        [SerializeField] private Vector2 scaleRange = new Vector2(0.8f, 1.4f);

        [Tooltip("Random initial downward velocity.")]
        [SerializeField] private float initialDown = 2.5f;

        [Tooltip("Impact SFX volume.")]
        [SerializeField] private float impactVolume = 1f;

        private Rigidbody body;
        private float spawnedAt;
        private float settleAt = -1f;
        private bool settled;

        public static FallingBoulder Spawn(FallingBoulder prefab, Vector3 position, Transform parent = null)
        {
            var b = Instantiate(prefab, position, Quaternion.Euler(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f)));
            if (parent != null) b.transform.SetParent(parent, true);
            return b;
        }

        public static FallingBoulder SpawnPlaceholder(Vector3 position, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "CaveIn Boulder";
            go.transform.position = position;
            go.transform.rotation = Random.rotation;
            float s = Random.Range(0.45f, 0.9f);
            go.transform.localScale = new Vector3(s, s, s);
            // Convert default sphere collider to non-trigger (it already is non-trigger by default).
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 80f;
            rb.linearDamping = 0.05f;
            var boulder = go.AddComponent<FallingBoulder>();
            if (parent != null) go.transform.SetParent(parent, true);
            return boulder;
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            float s = Random.Range(scaleRange.x, scaleRange.y);
            transform.localScale *= s;
            body.linearVelocity = new Vector3(Random.Range(-0.5f, 0.5f), -initialDown, Random.Range(-0.5f, 0.5f));
            body.angularVelocity = Random.insideUnitSphere * 2f;
            spawnedAt = Time.time;
        }

        private void Update()
        {
            if (Time.time - spawnedAt > lifetime) { Destroy(gameObject); return; }
            if (settled && Time.time > settleAt) { Destroy(gameObject); }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!settled)
            {
                settled = true;
                settleAt = Time.time + settleSeconds;
                MiningFeedback.Play(MiningSound.Clunk, transform.position, impactVolume);
                MiningFeedback.Play(MiningSound.Rumble, transform.position, 0.4f);
                CaveGlowFX.Burst(transform.position + Vector3.up * 0.15f, new Color(0.45f, 0.35f, 0.25f), 24, 2.5f);
                // Freeze rotation to prevent infinite rolling
                body.freezeRotation = true;
                body.linearVelocity *= 0.3f;
            }

            if (impactDamage <= 0f) return;
            // Check for local player hit
            if (LocalPlayerUtil.IsLocalPlayer(collision.collider))
            {
                TryKillLocal();
                return;
            }
            // Also check if the collider's parent is the Player rigidbody
            var ph = collision.collider.GetComponentInParent<PlayerHealth>();
            if (ph != null && ph == PlayerHealth.Local)
            {
                TryKillLocal();
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            // Boulders use non-trigger colliders, but safety guard in case a collider is a trigger.
            if (impactDamage <= 0f) return;
            if (LocalPlayerUtil.IsLocalPlayer(other)) TryKillLocal();
        }

        private void TryKillLocal()
        {
            if (PlayerHealth.Local == null || PlayerHealth.Local.IsDead) return;
            CollapseDeathPenalty.MarkCollapseDeath();
            PlayerHealth.Local.TakeDamage(impactDamage);
        }
    }
}
