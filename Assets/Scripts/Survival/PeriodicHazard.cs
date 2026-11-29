namespace GarMonkz.Survival
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Bubbling magma pool / void spikes: while the local player touches its trigger it deals damage every tick
    /// and knocks the rig back slightly (away from the hazard and a little upward).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class PeriodicHazard : MonoBehaviour
    {
        [SerializeField] private string hazardName = "Magma Pool";
        [SerializeField] private float damagePerTick = 12f;
        [SerializeField] private float tickInterval = 0.5f;
        [Tooltip("Horizontal knockback speed (m/s) away from the hazard. Keep it slight near ledges over lava/void.")]
        [SerializeField] private float knockbackSpeed = 1.2f;
        [SerializeField] private float knockbackUp = 1.6f;

        private readonly HashSet<Collider> inside = new HashSet<Collider>();
        private readonly List<Collider> stale = new List<Collider>();
        private float nextTick;

        public string HazardName => hazardName;
        public float DamagePerTick => damagePerTick;
        public int Ticks { get; private set; }

        private void OnTriggerEnter(Collider other)
        {
            if (!LocalPlayerUtil.IsLocalPlayer(other)) return;
            if (inside.Count == 0) nextTick = Mathf.Min(nextTick, Time.time); // first contact hurts right away
            inside.Add(other);
        }

        private void OnTriggerExit(Collider other) { inside.Remove(other); }

        private void Update()
        {
            stale.Clear();
            foreach (var c in inside) if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) stale.Add(c);
            foreach (var c in stale) inside.Remove(c);
            if (inside.Count == 0 || Time.time < nextTick) return;

            var health = PlayerHealth.Local;
            if (health == null || health.IsDead) return;
            nextTick = Time.time + tickInterval;
            Ticks++;
            health.TakeDamage(damagePerTick);
            MiningFeedback.Play(MiningSound.Sizzle, transform.position, 0.6f);

            var player = GorillaLocomotion.Player.Instance;
            if (player != null)
            {
                var away = Vector3.ProjectOnPlane(player.headCollider.transform.position - transform.position, Vector3.up);
                if (away.sqrMagnitude < 0.0001f) away = -transform.forward;
                GorillaImpulse.Apply(away.normalized * knockbackSpeed + Vector3.up * knockbackUp, 0.1f);
            }
        }
    }
}
