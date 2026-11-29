namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// Glowing purple 4-pointed star weak spot that sits flush on a mining node's surface (OreNode or EventCrystalNode).
    /// The star is two crossed, elongated faceted diamonds inside a glowing purple ring, with a gentle pulse.
    /// Every time the node is hit the star slides to a new random point on the surface. A PickaxeMiner strike inside
    /// <see cref="HitRadius"/> is a critical hit: <see cref="CritMultiplier"/>x damage, a rising crit chime (higher
    /// with each crit in a row), a strong haptic pulse and a burst of purple stars and sparks.
    /// The star is local to each player (not networked); only the damage it adds goes through the normal hit path.
    /// </summary>
    public class WeakSpotTarget : MonoBehaviour
    {
        [Header("Look")]
        [Tooltip("Material for the star (vertex-coloured, e.g. URP Particles/Unlit).")]
        [SerializeField] private Material starMaterial;
        [Tooltip("Additive material for the outer glow ring and the star burst particles.")]
        [SerializeField] private Material glowMaterial;
        [Tooltip("Soft additive material for the spark particles.")]
        [SerializeField] private Material sparkMaterial;
        [Tooltip("Star radius in metres (tip to centre).")]
        [SerializeField] private float starRadius = 0.09f;
        [SerializeField] private float pulseAmount = 0.08f;
        [SerializeField] private float pulseSpeed = 1.3f;
        [SerializeField] private float ringSpinSpeed = 35f;

        [Header("Gameplay")]
        [Tooltip("A strike this close (m) to the star's centre is a critical hit.")]
        [SerializeField] private float hitRadius = 0.13f;
        [SerializeField] private float critMultiplier = 2.5f;
        [Tooltip("Seconds the star takes to slide to its new spot after a hit.")]
        [SerializeField] private float moveSeconds = 0.22f;
        [Tooltip("Lowest allowed surface direction (y of the unit direction from the centre) - keeps the star off the underside.")]
        [SerializeField, Range(-1f, 1f)] private float minUpward = -0.15f;

        private const float SurfaceOffset = 0.006f;
        private const float ComboWindow = 2.5f;

        private static Mesh starMesh, ringMesh;
        private static ParticleSystem starBurst, sparkBurst;
        private static int combo;
        private static float lastCritTime = float.NegativeInfinity;

        private Collider[] colliders;
        private Transform star, ring;
        private Vector3 localCenter, localPoint, localNormal;
        private Vector3 fromDir, toDir, fromPoint, fromNormal, toPoint, toNormal;
        private float moveT = 1f, lastNotify = float.NegativeInfinity, popT = 1f;
        private bool placed;

        public float HitRadius => hitRadius;
        public float CritMultiplier => critMultiplier;
        public bool IsVisible => star != null && star.gameObject.activeSelf;
        public bool IsMoving => moveT < 1f;
        public Vector3 WorldPosition => star != null ? star.position : transform.position;
        /// <summary>Crits landed by the local player this session (for tests / stats).</summary>
        public static int TotalCrits { get; private set; }

        private void Awake()
        {
            colliders = GetComponentsInChildren<Collider>(true);
            BuildVisual();
        }

        private void OnDestroy()
        {
            if (star != null) Destroy(star.gameObject);
        }

        // ---------------- public API ----------------

        /// <summary>Damage for a pickaxe strike: multiplied when the strike lands on the weak spot.</summary>
        public int CritDamage(int baseDamage) => Mathf.Max(baseDamage + 1, Mathf.CeilToInt(baseDamage * critMultiplier));

        /// <summary>True if a strike at <paramref name="hitPoint"/> (pickaxe head at <paramref name="headPosition"/>) hits the weak spot.</summary>
        public bool IsCritHit(Vector3 hitPoint, Vector3 headPosition)
        {
            if (!IsVisible || !placed || IsMoving) return false;
            var p = star.position;
            float d = Mathf.Min(Vector3.Distance(hitPoint, p), Vector3.Distance(headPosition, p));
            return d <= hitRadius;
        }

        /// <summary>Called by the node whenever it takes a hit: the star slides to a new random surface point.</summary>
        public void NotifyHit()
        {
            if (Time.time - lastNotify < 0.1f) return; // the event crystal can report the same hit twice (local + network)
            lastNotify = Time.time;
            if (!placed || !AnyColliderEnabled()) { placed = false; return; }
            var oldDir = DirOf(localPoint);
            if (!FindSurfacePoint(out var dir, out toPoint, out toNormal, avoid: oldDir)) return;
            fromPoint = localPoint; fromNormal = localNormal; fromDir = oldDir; toDir = dir;
            moveT = 0f;
        }

        /// <summary>Crit feedback: rising chime (escalating combo), strong haptic, star + spark burst, "CRIT" popup.</summary>
        public void PlayCritEffects(Vector3 position, bool rightHand)
        {
            TotalCrits++;
            combo = Time.time - lastCritTime <= ComboWindow ? Mathf.Min(combo + 1, 6) : 0;
            lastCritTime = Time.time;

            float pitch = Mathf.Pow(2f, combo * 2f / 12f); // up a whole tone per crit in a row
            MiningFeedback.Play(MiningSound.Crit, position, 0.95f, pitch);
            MiningFeedback.Haptic(rightHand, 1f, 0.2f);

            var normal = star != null ? star.forward : Vector3.up;
            EnsureBursts();
            EmitBurst(starBurst, position, normal, 14);
            EmitBurst(sparkBurst, position, normal, 28);
            FloatingPopup.Show("CRIT x" + critMultiplier.ToString("0.#") + (combo > 0 ? "  COMBO " + (combo + 1) : ""),
                position + normal * 0.12f + Vector3.up * 0.06f, new Color(0.8f, 0.45f, 1f), 0.06f, 1.1f);
            popT = 0f;
        }

        // ---------------- per frame ----------------

        private void LateUpdate()
        {
            bool visible = isActiveAndEnabled && AnyColliderEnabled();
            if (star.gameObject.activeSelf != visible) star.gameObject.SetActive(visible);
            if (!visible) { placed = false; moveT = 1f; return; }

            if (!placed)
            {
                if (!FindSurfacePoint(out _, out localPoint, out localNormal, avoid: Vector3.zero)) return;
                placed = true; moveT = 1f; popT = 0f;
            }

            float dip = 1f;
            if (moveT < 1f)
            {
                moveT = Mathf.Min(1f, moveT + Time.deltaTime / Mathf.Max(0.01f, moveSeconds));
                float k = Mathf.SmoothStep(0f, 1f, moveT);
                var dir = Vector3.Slerp(fromDir, toDir, k).normalized;
                if (RaySurface(dir, out var p, out var n)) { localPoint = p; localNormal = n; }
                else { localPoint = Vector3.Lerp(fromPoint, toPoint, k); localNormal = Vector3.Slerp(fromNormal, toNormal, k).normalized; }
                if (moveT >= 1f) { localPoint = toPoint; localNormal = toNormal; }
                dip = 1f - 0.45f * Mathf.Sin(moveT * Mathf.PI);
            }

            var worldNormal = transform.TransformDirection(localNormal).normalized;
            var up = Mathf.Abs(Vector3.Dot(worldNormal, transform.up)) > 0.95f ? transform.forward : transform.up;
            star.SetPositionAndRotation(transform.TransformPoint(localPoint) + worldNormal * SurfaceOffset, Quaternion.LookRotation(worldNormal, up));

            if (popT < 1f) popT = Mathf.Min(1f, popT + Time.deltaTime / 0.3f);
            float pop = 1f + 0.5f * Mathf.Sin(popT * Mathf.PI) * (1f - popT);
            float pulse = 1f + pulseAmount * Mathf.Sin(Time.time * pulseSpeed * Mathf.PI * 2f);
            star.localScale = Vector3.one * (starRadius * pulse * dip * pop);
            ring.localRotation = Quaternion.Euler(0f, 0f, Time.time * ringSpinSpeed);
            ring.localScale = Vector3.one * (1f + 0.5f * (pulse - 1f));
        }

        // ---------------- surface sampling ----------------

        private bool AnyColliderEnabled()
        {
            foreach (var c in colliders) if (c != null && c.enabled && c.gameObject.activeInHierarchy) return true;
            return false;
        }

        private Vector3 DirOf(Vector3 local) => (local - localCenter).sqrMagnitude > 1e-6f ? (local - localCenter).normalized : Vector3.up;

        /// <summary>Picks a random outward-facing, unobstructed surface point (node-local space).</summary>
        private bool FindSurfacePoint(out Vector3 dir, out Vector3 point, out Vector3 normal, Vector3 avoid)
        {
            RecalcCenter();
            dir = Vector3.up; point = Vector3.zero; normal = Vector3.up;
            bool haveFallback = false;
            Vector3 fbDir = dir, fbPoint = point, fbNormal = normal;
            for (int attempt = 0; attempt < 16; attempt++)
            {
                var d = Random.onUnitSphere;
                var worldD = transform.TransformDirection(d);
                if (worldD.y < minUpward) { worldD.y = -worldD.y; d = transform.InverseTransformDirection(worldD); }
                d.Normalize();
                if (avoid != Vector3.zero && Vector3.Dot(d, avoid) > 0.8f) continue; // make it actually move
                if (!RaySurface(d, out var p, out var n)) continue;
                if (!haveFallback) { haveFallback = true; fbDir = d; fbPoint = p; fbNormal = n; }
                if (IsObstructed(p, n)) continue;
                dir = d; point = p; normal = n;
                return true;
            }
            if (haveFallback) { dir = fbDir; point = fbPoint; normal = fbNormal; }
            return haveFallback;
        }

        private void RecalcCenter()
        {
            bool any = false;
            var b = new Bounds();
            foreach (var c in colliders)
            {
                if (c == null || !c.enabled) continue;
                if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
            }
            localCenter = any ? transform.InverseTransformPoint(b.center) : Vector3.zero;
        }

        /// <summary>Casts from outside the node back toward its centre and returns the first hit on the node's own colliders.</summary>
        private bool RaySurface(Vector3 localDir, out Vector3 localHit, out Vector3 localHitNormal)
        {
            localHit = Vector3.zero; localHitNormal = Vector3.up;
            var center = transform.TransformPoint(localCenter);
            var dir = transform.TransformDirection(localDir).normalized;
            float reach = 0.5f;
            foreach (var c in colliders) if (c != null && c.enabled) reach = Mathf.Max(reach, c.bounds.extents.magnitude * 2.5f);
            var ray = new Ray(center + dir * reach, -dir);
            float best = float.PositiveInfinity;
            RaycastHit bestHit = default;
            foreach (var c in colliders)
            {
                if (c == null || !c.enabled) continue;
                if (c.Raycast(ray, out var hit, reach * 1.1f) && hit.distance < best) { best = hit.distance; bestHit = hit; }
            }
            if (float.IsPositiveInfinity(best)) return false;
            localHit = transform.InverseTransformPoint(bestHit.point);
            localHitNormal = transform.InverseTransformDirection(bestHit.normal).normalized;
            return true;
        }

        /// <summary>True if cave geometry sits right in front of the surface point (star buried in a wall/floor).</summary>
        private bool IsObstructed(Vector3 localP, Vector3 localN)
        {
            var p = transform.TransformPoint(localP);
            var n = transform.TransformDirection(localN).normalized;
            var hits = Physics.RaycastAll(p + n * 0.01f, n, 0.25f, ~0, QueryTriggerInteraction.Ignore);
            var player = GorillaLocomotion.Player.Instance;
            foreach (var h in hits)
            {
                if (System.Array.IndexOf(colliders, h.collider) >= 0) continue;
                if (player != null && h.collider.transform.IsChildOf(player.transform.root)) continue;
                return true;
            }
            return false;
        }

        // ---------------- visuals ----------------

        private void BuildVisual()
        {
            EnsureMeshes();
            star = new GameObject("Weak Spot Star - " + name).transform;
            var starMr = Add(star.gameObject, starMesh, starMaterial);
            starMr.sortingOrder = 1;
            ring = new GameObject("Glow Ring").transform;
            ring.SetParent(star, false);
            ring.localPosition = new Vector3(0f, 0f, -0.05f);
            Add(ring.gameObject, ringMesh, glowMaterial);
            star.gameObject.SetActive(false);
        }

        private static MeshRenderer Add(GameObject go, Mesh mesh, Material mat)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            return mr;
        }

        private static void EnsureMeshes()
        {
            if (starMesh == null) starMesh = BuildStarMesh();
            if (ringMesh == null) ringMesh = BuildRingMesh();
        }

        /// <summary>Two crossed, elongated faceted diamonds (unit radius, facing +Z) = a 4-pointed star.</summary>
        private static Mesh BuildStarMesh()
        {
            var core = new Color(1f, 0.88f, 1f);
            var tip = new Color(0.55f, 0.12f, 1f);
            var verts = new System.Collections.Generic.List<Vector3>();
            var cols = new System.Collections.Generic.List<Color>();
            var tris = new System.Collections.Generic.List<int>();

            void Diamond(float angle, float length, float width, float height)
            {
                var rot = Quaternion.Euler(0f, 0f, angle);
                Vector3[] rim = { rot * new Vector3(0f, length, 0f), rot * new Vector3(width, 0f, 0f), rot * new Vector3(0f, -length, 0f), rot * new Vector3(-width, 0f, 0f) };
                var apex = new Vector3(0f, 0f, height);
                for (int i = 0; i < 4; i++)
                {
                    // flat-coloured facets: each facet gets its own verts so the rim/apex gradient reads as cut gem faces
                    int b = verts.Count;
                    verts.Add(apex); cols.Add(core);
                    verts.Add(rim[i]); cols.Add(i % 2 == 0 ? tip : Color.Lerp(tip, core, 0.35f));
                    verts.Add(rim[(i + 1) % 4]); cols.Add((i + 1) % 2 == 0 ? tip : Color.Lerp(tip, core, 0.35f));
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                }
            }

            // Horizontal first, vertical (higher apex) last, so the vertical one draws on top even on a blended material.
            Diamond(90f, 1f, 0.26f, 0.2f);
            Diamond(0f, 1f, 0.26f, 0.22f);

            var mesh = new Mesh { name = "Weak Spot Star" };
            mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Flat glowing ring (unit = star radius): soft inner haze, bright band, outer glow fading to nothing.</summary>
        private static Mesh BuildRingMesh()
        {
            const int segments = 48;
            float[] radii = { 0.55f, 0.95f, 1.05f, 1.12f, 1.5f };
            var purple = new Color(0.62f, 0.2f, 1f);
            float[] alphas = { 0f, 0.35f, 1f, 0.8f, 0f };
            var verts = new Vector3[segments * radii.Length];
            var cols = new Color[verts.Length];
            for (int s = 0; s < segments; s++)
            {
                float a = s / (float)segments * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                for (int r = 0; r < radii.Length; r++)
                {
                    verts[s * radii.Length + r] = d * radii[r];
                    var c = r == 2 ? Color.Lerp(purple, Color.white, 0.35f) : purple;
                    c.a = alphas[r];
                    cols[s * radii.Length + r] = c;
                }
            }
            var tris = new System.Collections.Generic.List<int>();
            for (int s = 0; s < segments; s++)
            {
                int n = (s + 1) % segments;
                for (int r = 0; r < radii.Length - 1; r++)
                {
                    int a0 = s * radii.Length + r, a1 = a0 + 1, b0 = n * radii.Length + r, b1 = b0 + 1;
                    tris.Add(a0); tris.Add(b0); tris.Add(a1);
                    tris.Add(a1); tris.Add(b0); tris.Add(b1);
                }
            }
            var mesh = new Mesh { name = "Weak Spot Ring", vertices = verts, colors = cols };
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        // ---------------- shared crit particles ----------------

        private void EnsureBursts()
        {
            if (starBurst == null) starBurst = CreateBurst("Weak Spot Star Burst", glowMaterial, true);
            if (sparkBurst == null) sparkBurst = CreateBurst("Weak Spot Spark Burst", sparkMaterial != null ? sparkMaterial : glowMaterial, false);
        }

        private static ParticleSystem CreateBurst(string label, Material material, bool stars)
        {
            var go = new GameObject(label);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false; main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            main.startLifetime = stars ? new ParticleSystem.MinMaxCurve(0.45f, 0.8f) : new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
            main.startSpeed = stars ? new ParticleSystem.MinMaxCurve(0.8f, 2f) : new ParticleSystem.MinMaxCurve(2f, 4.5f);
            main.startSize = stars ? new ParticleSystem.MinMaxCurve(0.025f, 0.05f) : new ParticleSystem.MinMaxCurve(0.012f, 0.025f);
            main.startRotation3D = stars;
            if (stars) { var spin = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f); main.startRotationX = spin; main.startRotationY = spin; main.startRotationZ = spin; }
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.65f, 0.25f, 1f), new Color(0.95f, 0.75f, 1f));
            main.gravityModifier = stars ? 0.3f : 0.6f;

            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;

            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.6f, 0.2f, 1f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.1f));
            if (stars)
            {
                var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
            }

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (stars)
            {
                EnsureMeshes();
                r.renderMode = ParticleSystemRenderMode.Mesh;
                r.mesh = starMesh;
                r.alignment = ParticleSystemRenderSpace.Local;
            }
            else
            {
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.06f;
                r.lengthScale = 1.5f;
            }
            return ps;
        }

        private static void EmitBurst(ParticleSystem ps, Vector3 position, Vector3 normal, int count)
        {
            if (ps == null) return;
            var main = ps.main;
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                var dir = (normal + Random.insideUnitSphere * 0.9f).normalized;
                p.position = position + dir * 0.01f;
                p.velocity = dir * Random.Range(main.startSpeed.constantMin, main.startSpeed.constantMax);
                ps.Emit(p, 1);
            }
        }
    }
}
