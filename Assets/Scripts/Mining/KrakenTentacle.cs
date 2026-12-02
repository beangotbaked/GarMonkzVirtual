namespace GarMonkz.Mining
{
    using System.Collections;
    using GarMonkz.Survival;
    using UnityEngine;

    /// <summary>
    /// One Kraken tentacle. A slender column of stacked cubes rooted deep in the abyssal trench that
    /// swings up into the arena for a scripted attack and exposes a weak-point crystal between beats.
    ///
    /// Three attack kinds:
    ///   - <see cref="AttackKind.Slam"/>   : a vertical slam onto a chosen target point; a glowing
    ///                                      telegraph shadow appears first so players can dodge.
    ///   - <see cref="AttackKind.Sweep"/>  : a low horizontal sweep across the bridges (jump over / grapple above).
    ///   - <see cref="AttackKind.Expose"/> : rises up, pauses, and holds its weak-point crystal out so players
    ///                                      can wall-fling onto it and smash it with their pickaxes.
    ///
    /// Attacks are driven by the boss. Damage is applied client-side (each player self-applies).
    /// </summary>
    public class KrakenTentacle : MonoBehaviour
    {
        public enum AttackKind { Slam, Sweep, Expose }

        [Header("Shape")]
        [SerializeField] private int segments = 10;
        [SerializeField] private float baseThickness = 1.4f;
        [SerializeField] private float segmentLength = 1.6f;

        [Header("Damage")]
        [SerializeField] private float slamDamage = 35f;
        [SerializeField] private float slamRadius = 5.5f;
        [SerializeField] private float sweepDamage = 25f;
        [SerializeField] private float sweepThickness = 2.5f;

        [Header("Timings")]
        [SerializeField] private float telegraphDuration = 1.4f;
        [SerializeField] private float slamSmashDuration = 0.35f;
        [SerializeField] private float stunDuration = 4.5f;
        [SerializeField] private float retreatDuration = 0.8f;

        public int Index { get; private set; }
        public AbyssalKrakenBoss Boss { get; private set; }

        private Transform[] bones;
        private Vector3[] restLocal;
        private Vector3 rootLocal;
        private KrakenWeakPoint weakPoint;
        private Material localTentacleMaterial;
        private Material localCrystalMaterial;
        private Transform telegraphGo;
        private Renderer telegraphRenderer;
        private Coroutine attackRoutine;
        private AttackKind currentAttack;
        private Vector3 attackTarget;
        private float currentDamageSuppressUntil;

        public bool IsAttacking { get; private set; }
        public bool IsStunned { get; private set; }

        public void Initialize(AbyssalKrakenBoss boss, int index, Vector3 rootLocalPos,
                               Material tentacleMat, Material crystalMat)
        {
            Boss = boss;
            Index = index;
            rootLocal = rootLocalPos;
            transform.localPosition = rootLocalPos;
            localTentacleMaterial = tentacleMat;
            localCrystalMaterial = crystalMat;
            BuildSegments();
            BuildWeakPoint();
            BuildTelegraph();
            RetreatImmediate();
        }

        private void BuildSegments()
        {
            bones = new Transform[segments];
            restLocal = new Vector3[segments];
            for (int i = 0; i < segments; i++)
            {
                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = $"TentacleSeg{i}";
                seg.transform.SetParent(transform, worldPositionStays: false);
                float taper = Mathf.Lerp(1f, 0.35f, i / (float)(segments - 1));
                seg.transform.localScale = new Vector3(baseThickness * taper, segmentLength, baseThickness * taper);
                seg.transform.localPosition = new Vector3(0f, i * segmentLength, 0f);
                restLocal[i] = seg.transform.localPosition;
                if (localTentacleMaterial != null) seg.GetComponent<Renderer>().sharedMaterial = localTentacleMaterial;
                // No collider damage directly — damage is applied by attack logic so the shape can be rough.
                var col = seg.GetComponent<Collider>();
                if (col != null) col.enabled = false;
                bones[i] = seg.transform;
            }
        }

        private void BuildWeakPoint()
        {
            var wpGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            wpGo.name = "WeakPoint";
            wpGo.transform.SetParent(bones[segments - 1], worldPositionStays: false);
            wpGo.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            wpGo.transform.localScale = Vector3.one * 1.6f;
            if (localCrystalMaterial != null) wpGo.GetComponent<Renderer>().sharedMaterial = localCrystalMaterial;

            var lightGo = new GameObject("WeakPointLight");
            lightGo.transform.SetParent(wpGo.transform, false);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.55f, 0.95f);
            light.intensity = 3.5f;
            light.range = 10f;
            light.shadows = LightShadows.None;

            weakPoint = wpGo.AddComponent<KrakenWeakPoint>();
            weakPoint.BindOwner(this);
        }

        private void BuildTelegraph()
        {
            var tg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tg.name = "SlamTelegraph";
            tg.transform.localScale = new Vector3(5f, 0.02f, 5f);
            // No collider — purely a decal-style disc.
            var c = tg.GetComponent<Collider>();
            if (c != null) Destroy(c);
            telegraphGo = tg.transform;
            telegraphRenderer = tg.GetComponent<Renderer>();
            if (telegraphRenderer != null && localCrystalMaterial != null)
                telegraphRenderer.sharedMaterial = localCrystalMaterial;
            telegraphGo.gameObject.SetActive(false);
        }

        private void RetreatImmediate()
        {
            transform.localPosition = rootLocal - new Vector3(0f, segments * segmentLength * 1.2f, 0f);
        }

        // ---------------------------------------------------------- attacks

        public void BeginAttack(AttackKind kind, Vector3 worldTarget)
        {
            if (attackRoutine != null) StopCoroutine(attackRoutine);
            currentAttack = kind;
            attackTarget = worldTarget;
            attackRoutine = StartCoroutine(RunAttack());
        }

        private IEnumerator RunAttack()
        {
            IsAttacking = true;
            IsStunned = false;
            if (weakPoint != null) weakPoint.SetExposed(false);
            switch (currentAttack)
            {
                case AttackKind.Slam:  yield return SlamAttack();  break;
                case AttackKind.Sweep: yield return SweepAttack(); break;
                case AttackKind.Expose:yield return ExposeAttack();break;
            }
            yield return Retreat();
            IsAttacking = false;
            attackRoutine = null;
        }

        private IEnumerator SlamAttack()
        {
            // 1) Rise half-way out of the trench, telegraph the impact zone.
            ShowTelegraph(attackTarget, 5.5f);
            yield return LerpLocal(rootLocal + new Vector3(0f, segments * segmentLength * 0.55f, 0f),
                                   Quaternion.Euler(0f, 0f, 20f), telegraphDuration);

            // 2) Smash down toward the target.
            Vector3 smashLocalTarget = transform.parent != null
                ? transform.parent.InverseTransformPoint(attackTarget) - Vector3.up * 0.5f
                : attackTarget;
            yield return LerpLocal(smashLocalTarget, Quaternion.Euler(0f, 0f, 90f), slamSmashDuration);
            DealSlamDamage(attackTarget);
            MiningFeedback.Play(MiningSound.Explosion, attackTarget, 1f);
            CameraShake.Shake(attackTarget, 40f, 1.2f, 0.9f);
            HideTelegraph();

            // 3) Stunned: expose the weak-point crystal for ~stunDuration.
            if (weakPoint != null) weakPoint.SetExposed(true);
            IsStunned = true;
            yield return new WaitForSeconds(stunDuration);
            IsStunned = false;
            if (weakPoint != null) weakPoint.SetExposed(false);
        }

        private IEnumerator SweepAttack()
        {
            // Horizontal sweep across the bridges at waist/chest height.
            float startAngle = Random.Range(0f, Mathf.PI * 2f);
            float sweepArc   = Mathf.PI * 0.9f;
            float sweepRadius = 18f;
            float sweepTime  = 1.6f;
            float t = 0f;
            Vector3 centre = transform.parent != null ? transform.parent.position : Vector3.zero;

            // Rise flat.
            yield return LerpLocal(rootLocal + new Vector3(0f, segments * segmentLength * 0.4f, 0f),
                                   Quaternion.Euler(80f, 0f, 0f), telegraphDuration * 0.75f);

            while (t < sweepTime)
            {
                float k = t / sweepTime;
                float angle = startAngle + sweepArc * k;
                var swingTarget = centre + new Vector3(Mathf.Cos(angle), 2f, Mathf.Sin(angle)) * sweepRadius;
                if (transform.parent != null)
                    transform.localPosition = transform.parent.InverseTransformPoint(swingTarget);
                else transform.position = swingTarget;
                DealSweepDamage(swingTarget);
                t += Time.deltaTime;
                yield return null;
            }
        }

        private IEnumerator ExposeAttack()
        {
            // Rise up and hold at chest height so friends can leap onto the weak-point crystal.
            yield return LerpLocal(rootLocal + new Vector3(0f, segments * segmentLength * 1.1f, 0f),
                                   Quaternion.Euler(0f, 0f, 0f), telegraphDuration);
            if (weakPoint != null) weakPoint.SetExposed(true);
            IsStunned = true;
            yield return new WaitForSeconds(stunDuration * 1.3f);
            IsStunned = false;
            if (weakPoint != null) weakPoint.SetExposed(false);
        }

        private IEnumerator Retreat()
        {
            HideTelegraph();
            yield return LerpLocal(rootLocal - new Vector3(0f, segments * segmentLength * 1.2f, 0f),
                                   Quaternion.identity, retreatDuration);
        }

        private IEnumerator LerpLocal(Vector3 targetLocal, Quaternion targetRot, float duration)
        {
            Vector3 startLocal = transform.localPosition;
            Quaternion startRot = transform.localRotation;
            float t = 0f;
            while (t < duration)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / duration);
                transform.localPosition = Vector3.Lerp(startLocal, targetLocal, k);
                transform.localRotation = Quaternion.Slerp(startRot, targetRot, k);
                t += Time.deltaTime;
                yield return null;
            }
            transform.localPosition = targetLocal;
            transform.localRotation = targetRot;
        }

        private void ShowTelegraph(Vector3 worldCentre, float radius)
        {
            if (telegraphGo == null) return;
            telegraphGo.SetParent(null, worldPositionStays: true);
            telegraphGo.position = worldCentre + Vector3.up * 0.05f;
            telegraphGo.localScale = new Vector3(radius * 2f, 0.03f, radius * 2f);
            telegraphGo.gameObject.SetActive(true);
            MiningFeedback.Play(MiningSound.Siren, worldCentre, 0.7f);
        }

        private void HideTelegraph()
        {
            if (telegraphGo == null) return;
            telegraphGo.gameObject.SetActive(false);
        }

        // ---------------------------------------------------------- player damage (self-applied)

        private void DealSlamDamage(Vector3 centre)
        {
            var local = PlayerHealth.Local;
            if (local == null) return;
            var head = local.GetComponent<GorillaLocomotion.Player>()?.headCollider;
            Vector3 p = head != null ? head.transform.position : local.transform.position;
            if (Vector3.Distance(p, centre) <= slamRadius)
                local.TakeDamage(slamDamage);
        }

        private void DealSweepDamage(Vector3 position)
        {
            if (Time.time < currentDamageSuppressUntil) return;
            var local = PlayerHealth.Local;
            if (local == null) return;
            var head = local.GetComponent<GorillaLocomotion.Player>()?.headCollider;
            Vector3 p = head != null ? head.transform.position : local.transform.position;
            if (Vector3.Distance(p, position) <= sweepThickness)
            {
                local.TakeDamage(sweepDamage);
                currentDamageSuppressUntil = Time.time + 0.4f; // prevent per-frame stacking during a sweep
            }
        }

        /// <summary>Boss uses this to force-disable weak-points on phase transitions / death.</summary>
        public void ForceReset()
        {
            if (attackRoutine != null) { StopCoroutine(attackRoutine); attackRoutine = null; }
            IsAttacking = false;
            IsStunned = false;
            if (weakPoint != null) weakPoint.SetExposed(false);
            HideTelegraph();
            RetreatImmediate();
        }
    }
}
