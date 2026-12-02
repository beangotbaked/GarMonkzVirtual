namespace GarMonkz.Mining
{
    using System.Collections;
    using GarMonkz.Networking;
    using UnityEngine;

    /// <summary>
    /// Colossal crystal altar at the centre of the Kraken's Maw arena. Players shatter it with
    /// pickaxes to awaken the <see cref="AbyssalKrakenBoss"/>. Shatter state (and the regeneration
    /// cooldown after victory) is routed through <see cref="KrakenBossDirector"/> so every player in
    /// the Fusion session sees the same altar state. Local simulation when no director is spawned.
    /// </summary>
    public class HeartOfTheKraken : MonoBehaviour, IMineable
    {
        [Header("Altar")]
        [SerializeField] private int maxHealth = 25;
        [SerializeField] private float shakeRadius = 60f;
        [SerializeField] private float cooldownSeconds = 180f;

        [Header("Procedural visual (if no prefab)")]
        [SerializeField] private float coreRadius = 2.4f;
        [SerializeField] private float pedestalHeight = 1.4f;

        private Renderer[] renderers;
        private Collider[] colliders;
        private Transform core;
        private Vector3 baseCoreScale;
        private Coroutine pulseRoutine;
        private KrakenBossArena arena;
        private float lastHit = float.NegativeInfinity;
        private float localCooldownUntil;
        private bool localShattered;

        public int Health { get; private set; }
        public bool IsShattered => KrakenBossDirector.Instance != null
            ? KrakenBossDirector.Instance.HeartShattered
            : localShattered;

        public void SetArena(KrakenBossArena a) => arena = a;

        private void Awake()
        {
            Health = maxHealth;
            if (core == null) core = transform;
            renderers = GetComponentsInChildren<Renderer>(true);
            colliders = GetComponentsInChildren<Collider>(true);
            baseCoreScale = core.localScale;
        }

        private void OnEnable()
        {
            if (pulseRoutine == null) pulseRoutine = StartCoroutine(Pulse());
        }

        private void OnDisable()
        {
            if (pulseRoutine != null) { StopCoroutine(pulseRoutine); pulseRoutine = null; }
        }

        /// <summary>Builds a procedural crystal altar when no prefab was assigned on the arena.</summary>
        public void BuildProceduralVisual(Material crystalMaterial)
        {
            // Rough stone pedestal.
            var pedestal = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pedestal.name = "HeartPedestal";
            pedestal.transform.SetParent(transform, worldPositionStays: false);
            pedestal.transform.localPosition = new Vector3(0f, pedestalHeight * 0.5f, 0f);
            pedestal.transform.localScale = new Vector3(coreRadius * 1.4f, pedestalHeight, coreRadius * 1.4f);

            // Core crystal cluster — six capsules radiating from the centre.
            var coreGo = new GameObject("HeartCore");
            coreGo.transform.SetParent(transform, worldPositionStays: false);
            coreGo.transform.localPosition = new Vector3(0f, pedestalHeight + coreRadius * 0.8f, 0f);
            core = coreGo.transform;
            baseCoreScale = core.localScale;

            for (int i = 0; i < 7; i++)
            {
                var shard = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                shard.name = $"HeartShard{i}";
                shard.transform.SetParent(core, worldPositionStays: false);
                shard.transform.localRotation = Quaternion.Euler(Random.Range(-40f, 40f), i * 51.4f, Random.Range(-40f, 40f));
                shard.transform.localPosition = shard.transform.localRotation * Vector3.up * coreRadius * 0.2f;
                shard.transform.localScale = new Vector3(coreRadius * 0.4f, coreRadius * 0.8f, coreRadius * 0.4f);
                if (crystalMaterial != null)
                    shard.GetComponent<Renderer>().sharedMaterial = crystalMaterial;
            }

            // One central collider the pickaxe hits.
            var hitBox = coreGo.AddComponent<SphereCollider>();
            hitBox.radius = coreRadius * 0.95f;

            // Dramatic warm glow.
            var lightGo = new GameObject("HeartLight");
            lightGo.transform.SetParent(core, false);
            var light = lightGo.AddComponent<Light>();
            light.type      = LightType.Point;
            light.color     = new Color(1f, 0.35f, 0.55f);
            light.intensity = 4.5f;
            light.range     = 22f;
            light.shadows   = LightShadows.None;

            renderers = GetComponentsInChildren<Renderer>(true);
            colliders = GetComponentsInChildren<Collider>(true);
        }

        // ---------------------------------------------------------------- IMineable

        bool IMineable.ReceiveHit(int damage, int pickaxeTier, Vector3 hitPoint) => TryTakeHit(damage);

        private bool TryTakeHit(int damage)
        {
            if (damage <= 0) return false;

            // Already shattered? No further damage until it regenerates.
            if (IsShattered) return false;

            // Shared network path.
            var director = KrakenBossDirector.Instance;
            if (director != null)
            {
                director.RPC_HitHeart(damage);
                lastHit = Time.time;
                PlayHitFeedback();
                return true;
            }

            // Local fallback (offline / no director spawned yet).
            if (Time.time < localCooldownUntil) return false;
            Health = Mathf.Max(0, Health - damage);
            lastHit = Time.time;
            PlayHitFeedback();
            if (Health == 0) Shatter(local: true);
            return true;
        }

        private void PlayHitFeedback()
        {
            MiningFeedback.Play(MiningSound.Crack, transform.position, 0.8f);
            MiningFeedback.HapticBoth(0.4f, 0.08f);
            CaveGlowFX.Sparks(transform.position + Vector3.up * 1.5f, new Color(1f, 0.4f, 0.6f), 18);
        }

        /// <summary>Called by the director when the altar is first shattered, or locally in offline mode.</summary>
        public void Shatter(bool local)
        {
            if (localShattered) return;
            localShattered = true;
            SetVisualPresent(false);

            MiningFeedback.Play(MiningSound.Shatter, transform.position, 1f);
            MiningFeedback.Play(MiningSound.Rumble, transform.position, 1f);
            CaveGlowFX.Burst(transform.position + Vector3.up * 1.5f, new Color(1f, 0.4f, 0.6f), 90, 10f);
            CameraShake.Shake(shakeRadius, 1.6f, 1.2f);

            if (arena != null && arena.Boss != null)
                arena.Boss.Awaken();
        }

        /// <summary>Called by the director when the regeneration cooldown has elapsed.</summary>
        public void Restore()
        {
            localShattered = false;
            Health = maxHealth;
            localCooldownUntil = 0f;
            SetVisualPresent(true);
            MiningFeedback.Play(MiningSound.Chime, transform.position, 0.8f);
            CaveGlowFX.Burst(transform.position + Vector3.up * 1.5f, new Color(1f, 0.6f, 0.75f), 30, 4f);
        }

        /// <summary>Starts the regeneration countdown on the local altar when the boss dies.</summary>
        public float LocalCooldownSeconds => cooldownSeconds;

        public void BeginLocalCooldown()
        {
            localCooldownUntil = Time.time + cooldownSeconds;
            if (!gameObject.activeInHierarchy) return;
            StartCoroutine(LocalRestoreCountdown());
        }

        private IEnumerator LocalRestoreCountdown()
        {
            while (Time.time < localCooldownUntil) yield return null;
            Restore();
        }

        private void SetVisualPresent(bool present)
        {
            if (renderers != null)
                foreach (var r in renderers) if (r != null) r.enabled = present;
            if (colliders != null)
                foreach (var c in colliders) if (c != null) c.enabled = present;
        }

        private IEnumerator Pulse()
        {
            while (true)
            {
                if (!IsShattered && core != null)
                {
                    float k = 1f + 0.06f * Mathf.Sin(Time.time * 2.4f);
                    core.localScale = baseCoreScale * k;
                }
                yield return null;
            }
        }

        /// <summary>Director-driven: apply replicated state every Render tick.</summary>
        public void ApplyNetworkState(int networkedHealth, bool shattered)
        {
            Health = networkedHealth;
            if (shattered && !localShattered) Shatter(local: false);
            else if (!shattered && localShattered) Restore();
        }
    }
}
