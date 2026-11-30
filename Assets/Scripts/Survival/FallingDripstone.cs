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
    /// Detection works at ANY ceiling height (30-60+ m in the 3x caves): the roof-to-floor height is measured live (on
    /// start and after every respawn, up to <see cref="MaxDrop"/> m) and the BoxCollider trigger column is fitted to it in
    /// WORLD space (the column used to be sized in local space, so on the 0.5-scaled instances it only reached halfway to
    /// the floor). On top of the trigger, ~10x a second the dripstone sphere-casts straight down from its tip to the floor
    /// and also checks the head / hands against the column, so the rig is found at any height and on any layer. A clear
    /// line of sight is still required, so a solid ledge in between shields the player.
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
        [Tooltip("Half-width (world metres) of the detection column under the dripstone. Independent of the object's scale.")]
        [SerializeField] private float detectionRadius = 1.2f;
        [Tooltip("Radius (world metres) of the falling tip's hit test.")]
        [SerializeField] private float hitRadius = 0.14f;
        [Tooltip("Extra reach (world metres) around the head while falling, so a near miss still counts as a hit.")]
        [SerializeField] private float headHitPadding = 0.12f;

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

        /// <summary>Tallest roof-to-floor drop that is measured / detected.</summary>
        public const float MaxDrop = 200f;
        private const float ScanInterval = 0.1f;
        private static readonly RaycastHit[] castHits = new RaycastHit[64];
        private static readonly RaycastHit[] losHits = new RaycastHit[32];
        private float nextScan;
        private GorillaLocomotion.Player player;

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
            RefreshColumn(); // the saved height can be stale (caves were resized): measure the real drop
            nextScan = Time.time + Random.value * ScanInterval; // spread the scans of all dripstones over frames
        }

        private Vector3 TipPosition => tip != null ? tip.position : transform.position;

        /// <summary>Re-measures the floor and refits the trigger column (also used by the editor upgrade tool).</summary>
        public bool RefreshColumn()
        {
            bool found = MeasureFloor();
            FitDetection();
            return found;
        }

        /// <summary>Re-measures the roof-to-floor height under this dripstone. Returns false if no floor was found.</summary>
        public bool MeasureFloor()
        {
            if (!CastStatic(transform.position + Vector3.down * 0.05f, Vector3.down, MaxDrop, out var floor)) return false;
            floorDistance = transform.position.y - floor.point.y;
            return true;
        }

        /// <summary>
        /// Nearest hit along a ray against solid level geometry only: triggers, anything with a Rigidbody (chunks, held
        /// items, the player rig, the lift) and this dripstone itself are skipped.
        /// </summary>
        private bool CastStatic(Vector3 origin, Vector3 dir, float distance, out RaycastHit best)
        {
            best = default;
            float bestDist = float.MaxValue;
            int n = Physics.RaycastNonAlloc(origin, dir, losHits, distance, surfaceLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = losHits[i];
                if (h.distance >= bestDist || !IsSolidLevel(h.collider)) continue;
                best = h; bestDist = h.distance;
            }
            return bestDist < float.MaxValue;
        }

        private bool IsSolidLevel(Collider c)
        {
            if (c == null || c.isTrigger || c.attachedRigidbody != null) return false;
            return !c.transform.IsChildOf(transform);
        }

        /// <summary>
        /// Is any part of the local Gorilla rig (head, body, hands, held tools) in the column under this dripstone, at
        /// any height, with nothing solid in between?
        /// </summary>
        public bool PlayerBelow()
        {
            if (player == null)
            {
                player = GorillaLocomotion.Player.Instance;
                if (player == null) return false;
            }
            var top = TipPosition;
            float floorY = transform.position.y - floorDistance - 0.5f;

            // 1) head and hands vs the column (cheap, works whatever layer the rig colliders are on)
            if (InColumn(player.headCollider.transform.position, top, floorY)) return true;
            if (player.bodyCollider != null && InColumn(player.bodyCollider.bounds.center, top, floorY)) return true;
            if (player.leftHandFollower != null && InColumn(player.leftHandFollower.position, top, floorY)) return true;
            if (player.rightHandFollower != null && InColumn(player.rightHandFollower.position, top, floorY)) return true;

            // 2) sphere cast straight down from the tip to the floor: anything belonging to the local rig counts
            float reach = Mathf.Min(MaxDrop, floorDistance + 1f);
            int n = Physics.SphereCastNonAlloc(top, detectionRadius, Vector3.down, castHits, reach, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = castHits[i].collider;
                if (c == null || !LocalPlayerUtil.IsLocalPlayer(c)) continue;
                var target = castHits[i].distance > 0f ? castHits[i].point : c.bounds.center;
                if (target.y <= top.y && ClearLine(top, target)) return true;
            }
            return false;
        }

        private bool InColumn(Vector3 p, Vector3 top, float floorY)
        {
            if (p.y > top.y || p.y < floorY) return false;
            float dx = p.x - top.x, dz = p.z - top.z;
            if (dx * dx + dz * dz > detectionRadius * detectionRadius) return false;
            return ClearLine(top, p);
        }

        /// <summary>No solid level geometry (a ledge, pillar, bridge) between the tip and the point.</summary>
        private bool ClearLine(Vector3 from, Vector3 to)
        {
            var d = to - from;
            float len = d.magnitude - 0.25f;
            if (len <= 0.01f) return true;
            return !CastStatic(from, d.normalized, len, out _);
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
                    bool scan = Time.time >= nextScan;
                    if (scan) nextScan = Time.time + ScanInterval;
                    if ((inside.Count > 0 || scan) && PlayerBelow()) Trigger();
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
            var from = TipPosition;
            var to = from + step;

            // the head: closest point of this frame's fall segment (catches near misses / fast falls on any layer)
            if (player == null) player = GorillaLocomotion.Player.Instance;
            if (player != null)
            {
                var head = player.headCollider;
                var hp = head.transform.position;
                var onSeg = ClosestOnSegment(from, to, hp);
                float reach = hitRadius + head.radius * head.transform.lossyScale.x + headHitPadding;
                if ((onSeg - hp).sqrMagnitude <= reach * reach)
                {
                    HitPlayer(onSeg);
                    Shatter(onSeg);
                    return;
                }
            }

            // everything else: the nearest rig collider or solid level surface along the fall (all layers, so rig
            // colliders moved to Ignore Raycast still count; chunks / props with a Rigidbody don't stop it)
            int n = Physics.SphereCastNonAlloc(from + Vector3.up * hitRadius, hitRadius, Vector3.down, castHits, step.magnitude + hitRadius, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; int bestIndex = -1; bool bestIsPlayer = false;
            for (int i = 0; i < n; i++)
            {
                var c = castHits[i].collider;
                if (c == null || castHits[i].distance >= best) continue;
                bool isPlayer = LocalPlayerUtil.IsLocalPlayer(c);
                if (!isPlayer && !IsSolidLevel(c)) continue;
                if (!isPlayer && castHits[i].distance <= 0f) continue; // started inside the roof: ignore
                best = castHits[i].distance; bestIndex = i; bestIsPlayer = isPlayer;
            }
            if (bestIndex >= 0)
            {
                var point = castHits[bestIndex].distance > 0f ? castHits[bestIndex].point : from;
                if (bestIsPlayer) HitPlayer(point);
                Shatter(point);
                return;
            }

            visual.position += step;
            if (transform.position.y - visual.position.y > floorDistance + 5f) Shatter(TipPosition); // safety net
        }

        private static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            var ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < 1e-8f) return a;
            return a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2);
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
                // the roof must be this zone's own ceiling (the first surface straight up from inside the zone). The 3x
                // caves have 30-60+ m ceilings, so allow a long reach above the roof bounds.
                float roofReach = roofPoints.Count > 0 ? 4f : Mathf.Max(roofBounds.extents.y * 2f + 6f, 80f);
                if (!CastStatic(origin, Vector3.up, roofReach, out var roof) || roof.normal.y > -0.7f) continue;
                if (!CastStatic(roof.point + Vector3.down * 0.05f, Vector3.down, MaxDrop, out var floor)) continue;
                float height = roof.point.y - floor.point.y;
                if (height < minRoofHeight) continue;
                if (Physics.CheckSphere(roof.point + Vector3.down * 0.6f, 0.3f, surfaceLayers, QueryTriggerInteraction.Ignore)) continue; // no room to hang

                transform.SetPositionAndRotation(roof.point, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                floorDistance = height;
                FitDetection();
                return true;
            }
            RefreshColumn(); // no new spot: stay here, but keep the column matched to the real floor
            return false;
        }

        /// <summary>
        /// Sizes the trigger column so it runs from the roof all the way down to the floor in WORLD units, whatever the
        /// dripstone's scale (BoxCollider size / center are in local space, so divide by the lossy scale).
        /// </summary>
        private void FitDetection()
        {
            if (detection == null) detection = GetComponent<BoxCollider>();
            detection.isTrigger = true;
            var s = transform.lossyScale;
            float sx = Mathf.Max(1e-4f, Mathf.Abs(s.x)), sy = Mathf.Max(1e-4f, Mathf.Abs(s.y)), sz = Mathf.Max(1e-4f, Mathf.Abs(s.z));
            float height = Mathf.Max(0.5f, floorDistance + 0.5f); // reach slightly into the floor
            detection.center = new Vector3(0f, -height * 0.5f / sy, 0f);
            detection.size = new Vector3(detectionRadius * 2f / sx, height / sy, detectionRadius * 2f / sz);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.4f);
            Gizmos.DrawWireCube(roofBounds.center, roofBounds.size);
        }
    }
}
