namespace GarMonkz.Events
{
    using System.Collections;
    using GarMonkz.Mining;
    using GarMonkz.Survival;
    using UnityEngine;

    public enum KrakenHazardKind
    {
        /// <summary>Toxic vent — damage-over-time trigger zone. Lingering = fatal.</summary>
        AbyssalVent,
        /// <summary>Falling stalactite — proximity-triggered single-drop boulder.</summary>
        Stalactite,
    }

    /// <summary>
    /// Kraken Caves hazard. Place in the Kraken Caves to make the endgame area feel genuinely
    /// dangerous. Deaths from this hazard apply the Collapse penalty (drop bag, reset pickaxe,
    /// $250 deduction, dramatic Sky-Pillar respawn).
    ///
    /// AbyssalVent  — BoxCollider trigger, deals periodic DoT, lingering players take fatal damage.
    /// Stalactite   — proximity-triggered falling boulder (one-shot, re-arms after respawnSeconds).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class KrakenHazard : MonoBehaviour
    {
        [SerializeField] private KrakenHazardKind kind = KrakenHazardKind.AbyssalVent;

        [Header("Abyssal Vent")]
        [Tooltip("Damage per second while the player stands in the trigger.")]
        [SerializeField] private float ventDps = 20f;
        [Tooltip("Seconds of continuous exposure before the Collapse penalty is applied on death.")]
        [SerializeField] private float ventFatalLinger = 3.5f;
        [Tooltip("Particle system playing while the vent is active.")]
        [SerializeField] private ParticleSystem ventParticles;
        [Tooltip("Pulsing light inside the vent.")]
        [SerializeField] private Light ventGlow;

        [Header("Stalactite")]
        [Tooltip("Collider or trigger that wakes the stalactite when the player enters. Can be this component's own Collider.")]
        [SerializeField] private Collider proximityTrigger;
        [Tooltip("The visual stalactite mesh that falls.")]
        [SerializeField] private Transform stalactiteBody;
        [Tooltip("Seconds between the player entering and the stalactite dropping.")]
        [SerializeField] private float stalactiteDropDelay = 0.6f;
        [Tooltip("How fast the stalactite falls.")]
        [SerializeField] private float stalactiteFallSpeed = 18f;
        [Tooltip("Max fall distance before the stalactite re-arms.")]
        [SerializeField] private float stalactiteMaxDrop = 10f;
        [Tooltip("Seconds between falls (the stalactite regrows).")]
        [SerializeField] private float stalactiteRespawnSeconds = 15f;
        [Tooltip("Fatal damage dealt when it hits the player.")]
        [SerializeField] private float stalactiteDamage = 999f;

        [Header("Feedback")]
        [SerializeField] private float damageTickInterval = 0.4f;

        // -- shared runtime --
        private Collider mainCollider;
        private float nextTick;
        private float enteredAt;
        private bool playerInside;

        // -- stalactite runtime --
        private Vector3 stalactiteRestPos;
        private Coroutine stalactiteRoutine;
        private bool stalactiteArmed = true;

        private void Awake()
        {
            mainCollider = GetComponent<Collider>();
            mainCollider.isTrigger = true;
            if (kind == KrakenHazardKind.Stalactite && proximityTrigger == null)
                proximityTrigger = mainCollider;
            if (kind == KrakenHazardKind.Stalactite && stalactiteBody != null)
                stalactiteRestPos = stalactiteBody.localPosition;
        }

        private void OnEnable()
        {
            if (ventParticles != null && kind == KrakenHazardKind.AbyssalVent) ventParticles.Play(true);
        }

        private void OnDisable()
        {
            if (ventParticles != null) ventParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        private void Update()
        {
            if (kind == KrakenHazardKind.AbyssalVent)
            {
                UpdateVent();
            }
            // Stalactite driven by proximity trigger + coroutine; no per-frame tick needed.
        }

        // ---- Abyssal Vent ----

        private void UpdateVent()
        {
            if (!playerInside || PlayerHealth.Local == null || PlayerHealth.Local.IsDead) return;

            if (Time.time >= nextTick)
            {
                nextTick = Time.time + damageTickInterval;
                float lingered = Time.time - enteredAt;
                if (lingered >= ventFatalLinger)
                {
                    CollapseDeathPenalty.MarkCollapseDeath();
                    PlayerHealth.Local.TakeDamage(999f);
                    playerInside = false;
                }
                else
                {
                    PlayerHealth.Local.TakeDamage(ventDps * damageTickInterval);
                }
            }

            if (ventGlow != null)
            {
                float k = Mathf.PingPong(Time.time * 1.8f, 1f);
                ventGlow.intensity = 2f + k * 2f;
            }
        }

        // ---- Stalactite ----

        private void TriggerStalactiteDrop()
        {
            if (!stalactiteArmed || stalactiteRoutine != null) return;
            stalactiteRoutine = StartCoroutine(StalactiteDropRoutine());
        }

        private IEnumerator StalactiteDropRoutine()
        {
            stalactiteArmed = false;
            if (stalactiteBody == null) { yield return new WaitForSeconds(stalactiteRespawnSeconds); stalactiteArmed = true; stalactiteRoutine = null; yield break; }

            // Telegraph crack sound
            MiningFeedback.Play(MiningSound.Crack, stalactiteBody.position, 0.7f);
            yield return new WaitForSeconds(stalactiteDropDelay);

            Vector3 start = stalactiteBody.localPosition;
            Vector3 end   = start + Vector3.down * stalactiteMaxDrop;
            float elapsed = 0f;
            float duration = stalactiteMaxDrop / Mathf.Max(0.1f, stalactiteFallSpeed);
            bool killed = false;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                stalactiteBody.localPosition = Vector3.Lerp(start, end, elapsed / duration);

                if (!killed && PlayerHealth.Local != null && !PlayerHealth.Local.IsDead)
                {
                    var player = GorillaLocomotion.Player.Instance;
                    if (player != null)
                    {
                        float dist = Vector3.Distance(stalactiteBody.position, player.headCollider.transform.position);
                        if (dist < 0.6f)
                        {
                            CollapseDeathPenalty.MarkCollapseDeath();
                            PlayerHealth.Local.TakeDamage(stalactiteDamage);
                            killed = true;
                        }
                    }
                }
                yield return null;
            }

            MiningFeedback.Play(MiningSound.Clunk, stalactiteBody.position, 1f);
            MiningFeedback.Play(MiningSound.Rumble, stalactiteBody.position, 0.5f);
            CaveGlowFX.Burst(stalactiteBody.position, new Color(0.3f, 0.2f, 0.4f), 20, 2.5f);

            // Regrow after respawn delay
            yield return new WaitForSeconds(stalactiteRespawnSeconds);
            stalactiteBody.localPosition = stalactiteRestPos;
            stalactiteArmed = true;
            stalactiteRoutine = null;
        }

        // ---- trigger entry ----

        private void OnTriggerEnter(Collider other)
        {
            if (!LocalPlayerUtil.IsLocalPlayer(other)) return;

            switch (kind)
            {
                case KrakenHazardKind.AbyssalVent:
                    playerInside = true;
                    enteredAt = Time.time;
                    nextTick = Time.time + damageTickInterval;
                    MiningFeedback.Play(MiningSound.Hurt, transform.position, 0.3f);
                    MiningFeedback.HapticBoth(0.3f, 0.15f);
                    break;

                case KrakenHazardKind.Stalactite:
                    TriggerStalactiteDrop();
                    break;
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (!LocalPlayerUtil.IsLocalPlayer(other)) return;
            if (kind == KrakenHazardKind.AbyssalVent) playerInside = false;
        }
    }
}
