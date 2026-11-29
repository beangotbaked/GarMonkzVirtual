namespace GarMonkz.Survival
{
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Steam / crystal launch geyser. When any part of the local Gorilla rig enters its column, it boosts the rig's
    /// velocity upward (plus an optional horizontal push toward a ledge), with a burst of particles and a whoosh.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class LaunchGeyser : MonoBehaviour
    {
        [Tooltip("Upward launch speed (m/s). Height reached is about speed^2 / 19.6.")]
        [SerializeField] private float launchSpeed = 9f;
        [Tooltip("World-space horizontal velocity added on launch, e.g. toward a high ledge.")]
        [SerializeField] private Vector3 horizontalPush = Vector3.zero;
        [SerializeField] private float cooldown = 1.2f;
        [SerializeField] private float holdSeconds = 0.12f;

        [Header("Visuals")]
        [SerializeField] private ParticleSystem launchBurst;
        [SerializeField] private Light glow;
        [SerializeField] private float glowBase = 1.6f;
        [SerializeField] private float glowPulse = 0.5f;

        private float lastLaunch = float.NegativeInfinity;
        private float flash;

        public int LaunchCount { get; private set; }
        public float LaunchSpeed => launchSpeed;
        public Vector3 HorizontalPush => horizontalPush;

        private void OnTriggerEnter(Collider other) => TryLaunch(other);
        private void OnTriggerStay(Collider other) => TryLaunch(other);

        private void TryLaunch(Collider other)
        {
            if (Time.time - lastLaunch < cooldown || !LocalPlayerUtil.IsLocalPlayer(other)) return;
            if (PlayerHealth.Local != null && PlayerHealth.Local.IsDead) return;
            Launch();
        }

        public void Launch()
        {
            lastLaunch = Time.time;
            LaunchCount++;
            GorillaImpulse.Apply(new Vector3(horizontalPush.x, launchSpeed, horizontalPush.z), holdSeconds);
            if (launchBurst != null) launchBurst.Emit(60);
            MiningFeedback.Play(MiningSound.Whoosh, transform.position, 0.9f);
            MiningFeedback.HapticBoth(0.6f, 0.2f);
            flash = 1f;
        }

        private void Update()
        {
            if (glow == null) return;
            flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 2f);
            glow.intensity = glowBase + glowPulse * Mathf.Sin(Time.time * 3.1f) + flash * 3f;
        }
    }
}
