namespace GarMonkz.Survival
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Kinds of animated, lethal/knockback trap this component drives in Zones 4-6 and the Kraken Caves.
    /// </summary>
    public enum DeepZoneTrapKind
    {
        /// <summary>A barrel-shaped log studded with spikes that spins around its long axis.</summary>
        RotatingSpikeLog,
        /// <summary>A disc of jagged teeth that spins on its own axis like a circular saw.</summary>
        SpinningCrystalSaw,
        /// <summary>A stone/magma piston that rhythmically rises out of the floor and retracts back into it.</summary>
        PistonMagmaCrusher,
    }

    /// <summary>
    /// Animated danger piece shared across the three deep-zone trap variants. One MonoBehaviour drives the shared
    /// trigger/damage/knockback behaviour and picks a motion curve per <see cref="DeepZoneTrapKind"/>:
    /// <list type="bullet">
    /// <item>RotatingSpikeLog — continuous rotation around <see cref="rotationAxis"/>.</item>
    /// <item>SpinningCrystalSaw — continuous rotation around <see cref="rotationAxis"/> (usually local Y) at a
    /// higher RPM.</item>
    /// <item>PistonMagmaCrusher — sinusoidal rise-and-retract between <see cref="restLocalY"/> and that + the
    /// configurable stroke length, so the piston emerges straight out of the rock floor (or wall) and sinks back.</item>
    /// </list>
    /// The damaging collider is a child transform (<see cref="bodyTransform"/>) that moves/rotates with the motion,
    /// while the hazard component itself stays fixed. Any local player touching the body takes
    /// <see cref="damagePerTick"/> damage every <see cref="tickInterval"/> seconds and gets a knockback impulse
    /// away from the body (plus a small upward component so they don't slide into the ground).
    /// </summary>
    [DisallowMultipleComponent]
    public class DeepZoneTrap : MonoBehaviour
    {
        [Header("Kind")]
        [SerializeField] private DeepZoneTrapKind kind = DeepZoneTrapKind.RotatingSpikeLog;
        [Tooltip("Child transform whose rotation/position this trap drives. If left empty, uses this transform.")]
        [SerializeField] private Transform bodyTransform;
        [Tooltip("Trigger collider(s) on the body that hurt the player on contact. If empty, every collider under bodyTransform is used.")]
        [SerializeField] private Collider[] damageColliders;

        [Header("Rotation (log + saw)")]
        [Tooltip("Local-space axis the body spins around. Usually Vector3.right for a horizontal log, Vector3.up for a saw.")]
        [SerializeField] private Vector3 rotationAxis = Vector3.right;
        [SerializeField, Range(-720f, 720f)] private float degreesPerSecond = 160f;

        [Header("Piston")]
        [Tooltip("Local-space direction the piston extends. Usually Vector3.up to rise straight out of the floor.")]
        [SerializeField] private Vector3 pistonAxis = Vector3.up;
        [Tooltip("Stroke length in metres — distance the piston covers between fully retracted and fully extended.")]
        [SerializeField, Range(0.1f, 6f)] private float pistonStroke = 2.2f;
        [Tooltip("Seconds per full cycle (one out, one back).")]
        [SerializeField, Range(0.5f, 10f)] private float pistonPeriod = 3.0f;
        [Tooltip("Phase offset (0..1) so neighbouring pistons don't all extend on the same beat.")]
        [SerializeField, Range(0f, 1f)] private float pistonPhase;
        [Tooltip("How long the piston sits fully retracted at the bottom of its stroke (0..1 of the period). Trapped beneath the floor means the floor stays safe when the piston is down.")]
        [SerializeField, Range(0f, 0.5f)] private float pistonRestFraction = 0.12f;
        [Tooltip("Local Y (metres) where the body sits when the piston is fully retracted. Should be a few cm BELOW the floor so the piston emerges cleanly out of the rock.")]
        [SerializeField] private float restLocalY = -0.6f;

        [Header("Damage")]
        [SerializeField] private float damagePerTick = 22f;
        [SerializeField, Range(0.05f, 2f)] private float tickInterval = 0.4f;
        [Tooltip("Horizontal knockback speed (m/s) away from the trap body on contact.")]
        [SerializeField] private float knockbackSpeed = 2.0f;
        [SerializeField] private float knockbackUp = 1.8f;

        [Header("Feedback")]
        [Tooltip("Sound played once each contact tick.")]
        [SerializeField] private MiningSound hitSound = MiningSound.Hurt;
        [Tooltip("Optional ambient loop source (saw whine, piston rumble). Not required.")]
        [SerializeField] private AudioSource ambientLoop;

        private readonly HashSet<Collider> inside = new HashSet<Collider>();
        private readonly List<Collider> stale = new List<Collider>();
        private float nextTick;
        private Vector3 initialBodyLocalPos;

        public DeepZoneTrapKind Kind => kind;

        // Start, not Awake: the procedural factory configures this trap's fields via reflection AFTER
        // AddComponent, so reading bodyTransform / kind in Awake would see uninitialised defaults. By Start
        // the factory has finished wiring everything up.
        private void Start()
        {
            if (bodyTransform == null) bodyTransform = transform;
            if (damageColliders == null || damageColliders.Length == 0)
                damageColliders = bodyTransform.GetComponentsInChildren<Collider>(true);
            foreach (var c in damageColliders) if (c != null) c.isTrigger = true;
            initialBodyLocalPos = bodyTransform.localPosition;
            if (kind == DeepZoneTrapKind.PistonMagmaCrusher)
            {
                // Start the piston fully retracted below the floor so the first stroke pops up through it.
                bodyTransform.localPosition = initialBodyLocalPos + pistonAxis.normalized * (restLocalY - initialBodyLocalPos.y);
            }
        }

        private void OnEnable()
        {
            if (ambientLoop != null && !ambientLoop.isPlaying) ambientLoop.Play();
        }

        private void OnDisable()
        {
            if (ambientLoop != null && ambientLoop.isPlaying) ambientLoop.Stop();
        }

        private void Update()
        {
            DriveMotion();
            TickDamage();
        }

        private void DriveMotion()
        {
            if (bodyTransform == null) return;
            switch (kind)
            {
                case DeepZoneTrapKind.RotatingSpikeLog:
                case DeepZoneTrapKind.SpinningCrystalSaw:
                {
                    var axis = rotationAxis.sqrMagnitude < 1e-6f ? Vector3.up : rotationAxis.normalized;
                    bodyTransform.Rotate(axis, degreesPerSecond * Time.deltaTime, Space.Self);
                    break;
                }
                case DeepZoneTrapKind.PistonMagmaCrusher:
                {
                    // Smooth 0..1..0 travel with a rest hold at the bottom. The hold is baked into the shape
                    // of the curve so the stroke timing stays identical even when pistonRestFraction changes.
                    float period = Mathf.Max(0.05f, pistonPeriod);
                    float t = ((Time.time / period) + pistonPhase) % 1f;
                    float travel = 1f - Mathf.Clamp01(pistonRestFraction);
                    float extend;
                    if (t <= travel * 0.5f)
                    {
                        // Rising.
                        float r = t / (travel * 0.5f);
                        extend = 0.5f - 0.5f * Mathf.Cos(r * Mathf.PI);
                    }
                    else if (t <= travel)
                    {
                        // Falling.
                        float r = (t - travel * 0.5f) / (travel * 0.5f);
                        extend = 0.5f + 0.5f * Mathf.Cos(r * Mathf.PI);
                    }
                    else
                    {
                        extend = 0f; // rest at the bottom
                    }
                    var axis = pistonAxis.sqrMagnitude < 1e-6f ? Vector3.up : pistonAxis.normalized;
                    var baseLocal = new Vector3(initialBodyLocalPos.x, 0f, initialBodyLocalPos.z);
                    bodyTransform.localPosition = baseLocal + axis * (restLocalY + extend * pistonStroke);
                    break;
                }
            }
        }

        private void TickDamage()
        {
            stale.Clear();
            foreach (var c in inside) if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) stale.Add(c);
            foreach (var c in stale) inside.Remove(c);
            if (inside.Count == 0 || Time.time < nextTick) return;

            var health = PlayerHealth.Local;
            if (health == null || health.IsDead) return;
            nextTick = Time.time + tickInterval;
            health.TakeDamage(damagePerTick);
            MiningFeedback.Play(hitSound, bodyTransform.position, 0.7f);

            var player = GorillaLocomotion.Player.Instance;
            if (player != null)
            {
                var away = Vector3.ProjectOnPlane(player.headCollider.transform.position - bodyTransform.position, Vector3.up);
                if (away.sqrMagnitude < 1e-4f) away = -bodyTransform.forward;
                GorillaImpulse.Apply(away.normalized * knockbackSpeed + Vector3.up * knockbackUp, 0.12f);
                MiningFeedback.HapticBoth(0.5f, 0.15f);
            }
        }

        // The damage colliders live on the body (a child). We proxy their trigger events up to this component via
        // a small helper placed on every damage collider when the trap is built procedurally.
        internal void NotifyEnter(Collider other) { if (LocalPlayerUtil.IsLocalPlayer(other)) inside.Add(other); }
        internal void NotifyExit(Collider other)  { inside.Remove(other); }
    }

    /// <summary>
    /// Small relay that forwards trigger events on a trap's moving body up to its owning <see cref="DeepZoneTrap"/>.
    /// Added automatically by <see cref="DeepZoneTrapFactory"/> when it builds a trap at runtime.
    /// </summary>
    public class DeepZoneTrapRelay : MonoBehaviour
    {
        public DeepZoneTrap Owner;

        private void OnTriggerEnter(Collider other) { if (Owner != null) Owner.NotifyEnter(other); }
        private void OnTriggerExit(Collider other)  { if (Owner != null) Owner.NotifyExit(other); }
    }
}
