namespace GarMonkz.Survival
{
    using System;
    using System.Collections;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Local player's health (goes on the Gorilla rig's GorillaPlayer). Regenerates after a delay; at 0 HP it plays
    /// a death flash + sound and respawns the rig safely at the Hub respawn point with full HP.
    /// </summary>
    [RequireComponent(typeof(GorillaLocomotion.Player))]
    public class PlayerHealth : MonoBehaviour
    {
        public static PlayerHealth Local { get; private set; }

        [SerializeField] private float maxHealth = 100f;

        [Header("Regeneration")]
        [Tooltip("Seconds without damage before health starts coming back.")]
        [SerializeField] private float regenDelay = 5f;
        [SerializeField] private float regenPerSecond = 8f;

        [Header("Death & respawn")]
        [SerializeField] private Transform respawnPoint;
        [SerializeField] private float respawnDelay = 0.9f;
        [Tooltip("Seconds of invulnerability after respawning.")]
        [SerializeField] private float spawnProtection = 2f;

        [Header("Feedback")]
        [SerializeField] private DamageFlash damageFlash;
        [SerializeField] private Color hurtFlashColor = new Color(0.85f, 0.05f, 0.05f);

        private GorillaLocomotion.Player player;
        private Rigidbody body;
        private float invulnerableUntil;
        private float lastHurtFeedback = float.NegativeInfinity;

        public float Current { get; private set; }
        public float Max => maxHealth;
        public float Normalized => maxHealth > 0f ? Current / maxHealth : 0f;
        public bool IsDead { get; private set; }
        public bool IsRegenerating { get; private set; }
        public float LastDamageTime { get; private set; } = float.NegativeInfinity;

        /// <summary>Raised with the damage amount whenever damage is taken.</summary>
        public event Action<float> Damaged;
        public event Action Died;
        public event Action Respawned;

        private void Awake()
        {
            if (Local != null && Local != this)
            {
                Debug.LogWarning("[PlayerHealth] A second local PlayerHealth was found and disabled.", this);
                enabled = false;
                return;
            }

            Local = this;
            player = GetComponent<GorillaLocomotion.Player>();
            body = GetComponent<Rigidbody>();
            Current = maxHealth;
        }

        private void OnDestroy()
        {
            if (Local == this) Local = null;
        }

        private void Update()
        {
            IsRegenerating = false;
            if (!IsDead && Current < maxHealth && Time.time - LastDamageTime >= regenDelay)
            {
                Current = Mathf.Min(maxHealth, Current + regenPerSecond * Time.deltaTime);
                IsRegenerating = true;
            }
        }

        public void TakeDamage(float amount)
        {
            if (IsDead || amount <= 0f || Time.time < invulnerableUntil)
            {
                return;
            }

            Current = Mathf.Max(0f, Current - amount);
            LastDamageTime = Time.time;
            Damaged?.Invoke(amount);

            if (Time.time - lastHurtFeedback > 0.3f)
            {
                lastHurtFeedback = Time.time;
                if (damageFlash != null) damageFlash.Flash(hurtFlashColor, 0.32f);
                MiningFeedback.Play(MiningSound.Hurt, player.headCollider.transform.position, 0.6f);
                MiningFeedback.HapticBoth(0.5f, 0.08f);
            }

            if (Current <= 0f)
            {
                StartCoroutine(DieAndRespawn());
            }
        }

        public void Heal(float amount)
        {
            if (!IsDead && amount > 0f) Current = Mathf.Min(maxHealth, Current + amount);
        }

        /// <summary>Moves the whole Gorilla rig (body, head, hand followers) to a position and resets its motion.</summary>
        public void TeleportTo(Vector3 position)
        {
            var offset = position - body.position;
            body.position = position;
            transform.position = position;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            player.leftHandFollower.position += offset;
            player.rightHandFollower.position += offset;
            Physics.SyncTransforms();
            player.InitializeValues();
        }

        private IEnumerator DieAndRespawn()
        {
            IsDead = true;
            Died?.Invoke();
            MiningFeedback.Play(MiningSound.Death, player.headCollider.transform.position, 0.9f);
            MiningFeedback.HapticBoth(1f, 0.4f);
            if (damageFlash != null) damageFlash.DeathFade(respawnDelay);
            foreach (var hand in new[] { player.leftHandFollower, player.rightHandFollower })
            {
                var h = hand.GetComponent<GorillaHand>();
                if (h != null) h.ReleaseHeld();
            }

            yield return new WaitForSeconds(respawnDelay);

            if (respawnPoint != null) TeleportTo(respawnPoint.position);
            Current = maxHealth;
            IsDead = false;
            invulnerableUntil = Time.time + spawnProtection;
            if (damageFlash != null) damageFlash.Release(0.8f);
            Respawned?.Invoke();
        }
    }
}
