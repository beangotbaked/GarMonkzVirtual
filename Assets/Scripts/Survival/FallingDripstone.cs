namespace GarMonkz.Survival
{
    using System.Collections;
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// A roof dripstone that rattles when the player is underneath (shake + dust + crack sound), then falls with gravity.
    /// Hitting the player deals MinDamage-MaxDamage to PlayerHealth. On impact it shatters, and after a cooldown it
    /// re-attaches to a new random roof point inside its zone (explicit roof points, or a bounds volume).
    /// Detection works at ANY ceiling height: the roof-to-floor height is measured live (on start and after every
    /// respawn, up to <see cref="MaxDrop"/> m), the BoxCollider trigger column is fitted to it, and as a second path the
    /// dripstone checks ~10x a second whether the local player's head is anywhere in the column below it with a clear
    /// line of sight (so a ledge in between still blocks it).
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class FallingDripstone : MonoBehaviour
    {
        public enum DripState { Armed, Warning, Falling, Cooldown }

        [Header("Damage")]
        [SerializeField] private int minDamage = 5;
        [SerializeField] private int maxDamage = 10;

        [Header("Timing")]
        [SerializeField] private float warningShakeDuration = 1f;
        [Tooltip("Maximum fall speed (m/s). It accelerates with gravity up to this.")]
        [SerializeField] private float fallSpeed = 14f;
        [SerializeField] private float gravityMultiplier = 1.5f;
        [Tooltip("Seconds after shattering before it re-attaches to a new roof point.")]
        [SerializeField] private float respawnCooldown = 4f;
        [SerializeField] private float regrowSeconds = 0.5f;

        [Header("Detection")]
        [Tooltip("Half-width of the detection column under the dripstone.")]
        [SerializeField] private float detectionRadius = 0.7f;
        [SerializeField] private float hitRadius = 0.14f;

        [Header("Roof spawn area (assigned zone)")]
        [Tooltip("Optional explicit roof points. If empty, a random point inside Roof Bounds is used.")]
        [SerializeField] private List<Transform> roofPoints = new List<Transform>();
        [SerializeField] private Bounds roofBounds = new Bounds(Vector3.zero, new Vector3(4f, 4f, 4f));
        [SerializeField] private LayerMask surfaceLayers = 1;
        [SerializeField] private float minRoofHeight = 1.6f;
        [SerializeField, HideInInspector] private float floorDistance = 3f;

        [Header("Parts")]
        [SerializeField] private Transform visual;
        [Tooltip("Point at the bottom of the dripstone used for hit tests.")]
        [SerializeField] private Transform tip;
        [SerializeField] private ParticleSystem warningDust;
        [SerializeField] private ParticleSystem shatterBurst;
        [SerializeField] private float shakeAmplitude = 0.025f;

        private const int CastMask = ~(1 << 2); // everything but Ignore Raycast (triggers, chunks, hands)
        /// <summary>Tallest roof-to-floor drop that is measured / detected.</summary>
        public const float MaxDrop = 200f;
        private float nextScan;
        private Transform playerHead;

        private readonly HashSet<Collider> inside = new HashSet<Collider>();
        private readonly List<Collider> stale = new List<Collider>();
        private BoxCollider detection;
        private Vector3 visualScale = Vector3.one;
        private Vector3 velocity;
        private float stateStart;

        public DripState State { get; private set; } = DripState.Armed;
        public int MinDamage => minDamage;
        public int MaxDamage => maxDamage;
        public Bounds RoofBounds => roofBounds;
        public int LastDamageDealt { get; private set; }
        public float FloorDistance => floorDistance;

        private void Awake()
        {
            detection = GetComponent<BoxCollider>();
            detection.isTrigger = true;
            if (visual != null) visualScale = visual.localScale;
            MeasureFloor(); // the saved height can be stale (caves were resized): measure the real drop
            FitDetection();
        }

        /// <summary>Re-measures the roof-to-floor height under this dripstone. Returns false if no floor was found.</summary>
        public bool MeasureFloor()
        {
            if (!Physics.Raycast(transform.position + Vector3.down * 0.05f, Vector3.down, out var floor, MaxDrop, surfaceLayers, QueryTriggerInteraction.Ignore)) return false;
            floorDistance = transform.position.y - floor.point.y;
            return true;
        }

        /// <summary>Is the local player's head in the column under this dripstone (any height) with nothing solid in between?</summary>
        public bool PlayerBelow()
        {
            if (playerHead == null)
            {
                var p = GorillaLocomotion.Player.Instance;
                if (p == null) return false;
                playerHead = p.headCollider.transform;
            }
            var head = playerHead.position;
            var top = tip != null ? tip.position : transform.position;
            if (head.y > top.y || head.y < transform.position.y - floorDistance - 0.5f) return false;
            var flat = new Vector2(head.x - transform.position.x, head.z - transform.position.z);
            if (flat.magnitude > detectionRadius) return false;
            var to = head - top;
            // a ledge / pillar between the dripstone and the player shields them
            return !Physics.Raycast(top, to.normalized, to.magnitude - 0.25f, surfaceLayers, QueryTriggerInteraction.Ignore);
        }

        private void OnTriggerEnter(Collider other) { if (LocalPlayerUtil.IsLocalPlayer(other)) inside.Add(other); }
        private void OnTriggerExit(Collider other) { inside.Remove(other); }

        private void Update()
        {
            stale.Clear();
            foreach (var c in inside) if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) stale.Add(c);
            foreach (var c in stale) inside.Remove(c);

            switch (State)
            {
                case DripState.Armed:
                    // in the column (trigger) or found by the ~10 Hz scan - either way only with a clear line of sight,
                    // so a platform / ledge overhead shields the player instead of setting off a pointless drop
                    if ((inside.Count > 0 || Time.time >= nextScan) && PlayerBelow()) Trigger();
                    if (Time.time >= nextScan) nextScan = Time.time + 0.1f;
                    break;

                case DripState.Warning:
                    visual.localPosition = Random.insideUnitSphere * shakeAmplitude;
                    visual.localRotation = Quaternion.Euler(Random.Range(-3f, 3f), 0f, Random.Range(-3f, 3f));
                    if (Time.time - stateStart >= warningShakeDuration) BeginFall();
                    break;

                case DripState.Falling:
                    Fall(Time.deltaTime);
                    break;

                case DripState.Cooldown:
                    if (Time.time - stateStart >= respawnCooldown)
                    {
                        PlaceOnRandomRoofPoint();
                        StartCoroutine(Regrow());
                        stateStart = float.MaxValue; // wait for Regrow
                    }
                    break;
            }
        }

        /// <summary>Starts the warning rattle (also usable from scripts/events).</summary>
        public void Trigger()
        {
            if (State != DripState.Armed) return;
            State = DripState.Warning;
            stateStart = Time.time;
            if (warningDust != null) warningDust.Play();
            MiningFeedback.Play(MiningSound.Crack, transform.position, 0.8f);
        }

        private void BeginFall()
        {
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            if (warningDust != null) warningDust.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            velocity = Vector3.zero;
            State = DripState.Falling;
            stateStart = Time.time;
        }

        private void Fall(float dt)
        {
            velocity += Physics.gravity * (gravityMultiplier * dt);
            if (velocity.magnitude > fallSpeed) velocity = velocity.normalized * fallSpeed;
            var step = velocity * dt;

            if (Physics.SphereCast(tip.position + Vector3.up * hitRadius, hitRadius, Vector3.down, out var hit, step.magnitude + hitRadius, CastMask, QueryTriggerInteraction.Ignore))
            {
                if (LocalPlayerUtil.IsLocalPlayer(hit.collider)) HitPlayer(hit.point);
                Shatter(hit.point);
                return;
            }

            visual.position += step;
            if (transform.position.y - visual.position.y > floorDistance + 5f) Shatter(tip.position); // safety net
        }

        private void HitPlayer(Vector3 point)
        {
            int damage = Random.Range(minDamage, maxDamage + 1);
            LastDamageDealt = damage;
            if (PlayerHealth.Local != null) PlayerHealth.Local.TakeDamage(damage);
            FloatingPopup.Show("-" + damage, point + Vector3.up * 0.35f, new Color(1f, 0.35f, 0.3f), 0.07f, 1f);
        }

        private void Shatter(Vector3 point)
        {
            visual.gameObject.SetActive(false);
            if (shatterBurst != null)
            {
                shatterBurst.transform.position = point;
                shatterBurst.Emit(36);
            }
            MiningFeedback.Play(MiningSound.Shatter, point, 0.85f);
            State = DripState.Cooldown;
            stateStart = Time.time;
        }

        private IEnumerator Regrow()
        {
            visual.gameObject.SetActive(true);
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            for (float t = 0f; t < regrowSeconds; t += Time.deltaTime)
            {
                visual.localScale = visualScale * Mathf.SmoothStep(0.15f, 1f, t / regrowSeconds);
                yield return null;
            }
            visual.localScale = visualScale;
            State = DripState.Armed;
            stateStart = Time.time;
        }

        /// <summary>
        /// Moves to a random downward-facing roof point in the zone (with at least MinRoofHeight of clearance) and
        /// resizes the detection column to reach the floor. Works in Edit mode too. Returns false if no spot was found.
        /// </summary>
        public bool PlaceOnRandomRoofPoint()
        {
            for (int attempt = 0; attempt < 24; attempt++)
            {
                Vector3 origin;
                if (roofPoints.Count > 0)
                {
                    var p = roofPoints[Random.Range(0, roofPoints.Count)];
                    if (p == null) continue;
                    origin = p.position + Vector3.down * 0.3f;
                }
                else
                {
                    origin = new Vector3(Random.Range(roofBounds.min.x, roofBounds.max.x), roofBounds.center.y, Random.Range(roofBounds.min.z, roofBounds.max.z));
                }

                if (Physics.CheckSphere(origin, 0.05f, surfaceLayers, QueryTriggerInteraction.Ignore)) continue; // started inside a pillar/ledge
                // the roof must be this zone's own ceiling (near the roof bounds), not something far above it
                float roofReach = roofPoints.Count > 0 ? 4f : roofBounds.extents.y * 2f + 6f;
                if (!Physics.Raycast(origin, Vector3.up, out var roof, roofReach, surfaceLayers, QueryTriggerInteraction.Ignore) || roof.normal.y > -0.7f) continue;
                if (!Physics.Raycast(roof.point + Vector3.down * 0.05f, Vector3.down, out var floor, MaxDrop, surfaceLayers, QueryTriggerInteraction.Ignore)) continue;
                float height = roof.point.y - floor.point.y;
                if (height < minRoofHeight) continue;
                if (Physics.CheckSphere(roof.point + Vector3.down * 0.6f, 0.3f, surfaceLayers, QueryTriggerInteraction.Ignore)) continue; // no room to hang

                transform.SetPositionAndRotation(roof.point, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                floorDistance = height;
                FitDetection();
                return true;
            }
            return false;
        }

        private void FitDetection()
        {
            if (detection == null) detection = GetComponent<BoxCollider>();
            detection.isTrigger = true;
            detection.center = new Vector3(0f, -floorDistance * 0.5f, 0f);
            detection.size = new Vector3(detectionRadius * 2f, floorDistance, detectionRadius * 2f);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.4f);
            Gizmos.DrawWireCube(roofBounds.center, roofBounds.size);
        }
    }
}
