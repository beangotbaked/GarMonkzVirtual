namespace GarMonkz.Wildlife
{
    using System;
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using GarMonkz.Shop;
    using UnityEngine;
    using Random = UnityEngine.Random;

    /// <summary>
    /// Interactive cave wildlife for Zones 2-6.
    /// GLOWING CRYSTAL BATS hang in clusters from low ceilings and overhangs. Come close (or swing your arms nearby)
    /// and the whole cluster flutters off with wing-flap sounds, squeaks and glowing trails, circles for a few seconds,
    /// then flies back and roosts again.
    /// GOLDEN GEODE BEETLES occasionally appear near you and scuttle across the bumpy rock (walls and floors, with a
    /// golden glow trail). Grab one with your hand or smack it with the pickaxe before it burrows back into the rock and
    /// it bursts into bonus Money and gems with a celebratory chime.
    /// </summary>
    public class CaveCritters : MonoBehaviour
    {
        [Serializable] public class Roost { public Transform point; public int zone; public int count = 4; }

        [Header("Bats")]
        [SerializeField] private Roost[] roosts = Array.Empty<Roost>();
        [SerializeField] private Material[] batMaterials = new Material[7]; // by zone number
        [SerializeField] private Material trailMaterial;
        [SerializeField] private float flushDistance = 7f;
        [SerializeField] private float flushBelowRadius = 4.5f;
        [SerializeField] private float swingSpeed = 2.2f;
        [SerializeField] private float swingDistance = 8f;

        [Header("Golden Geode Beetles")]
        [SerializeField] private Material beetleMaterial;
        [SerializeField] private GameObject[] gemPrefabs = Array.Empty<GameObject>();
        [SerializeField] private int maxBeetles = 2;
        [SerializeField] private Vector2 spawnDelay = new Vector2(25f, 60f);
        [SerializeField] private float beetleLifetime = 35f;
        [SerializeField] private int baseReward = 60;
        [SerializeField] private int rewardPerZone = 20;

        public static CaveCritters Instance { get; private set; }
        public int ClusterCount => clusters.Count;
        public int BatCount { get; private set; }
        public int Flushes { get; private set; }
        public static float CooldownOf(Cluster c) => c.cooldown;
        public int BeetlesCaught { get; private set; }
        public int BeetlesBurrowed { get; private set; }
        public IReadOnlyList<GeodeBeetle> Beetles => beetles;

        private readonly List<Cluster> clusters = new List<Cluster>();
        private readonly List<GeodeBeetle> beetles = new List<GeodeBeetle>();
        private float nextBeetle;
        private Vector3 lastL, lastR;
        private static Mesh sphereMesh, wingMesh, legMesh;
        private AudioClip flutter; private AudioClip[] squeaks;
        private ProceduralAmbienceManager ambience;

        // ------------------------------------------------------------------ bats
        internal class Bat
        {
            public Transform root, wingL, wingR; public TrailRenderer trail;
            public Vector3 slot; public float yaw, phase, orbitR, orbitSpeed, orbitY, flapRate;
            public Vector3 orbitC, flyStart;
        }

        public class Cluster
        {
            public Roost roost; public Transform root; public AudioSource audio;
            internal List<Bat> bats = new List<Bat>();
            public int State; // 0 roosting, 1 flying, 2 returning
            public float timer, cooldown;
            public int Zone => roost.zone;
            public Vector3 Position => roost.point.position;
        }

        public IReadOnlyList<Cluster> Clusters => clusters;

        private void Awake()
        {
            Instance = this;
            BuildMeshes();
            flutter = ProceduralSounds.Flutter();
            squeaks = new[] { ProceduralSounds.Squeak(0), ProceduralSounds.Squeak(1), ProceduralSounds.Squeak(2) };
        }

        private void Start()
        {
            ambience = FindFirstObjectByType<ProceduralAmbienceManager>();
            foreach (var r in roosts) if (r != null && r.point != null) clusters.Add(MakeCluster(r));
            nextBeetle = Time.time + Random.Range(8f, 15f);
        }

        private static void BuildMeshes()
        {
            if (sphereMesh != null) return;
            var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); sphereMesh = g.GetComponent<MeshFilter>().sharedMesh; Destroy(g);
            g = GameObject.CreatePrimitive(PrimitiveType.Cube); legMesh = g.GetComponent<MeshFilter>().sharedMesh; Destroy(g);
            // scalloped bat wing (fan from the shoulder), double-sided; extends along +X
            var pts = new[] { new Vector3(0, 0, 0), new Vector3(0.15f, 0.025f, 0.03f), new Vector3(0.13f, 0f, -0.035f), new Vector3(0.1f, 0.01f, -0.025f), new Vector3(0.075f, 0f, -0.06f), new Vector3(0.045f, 0.005f, -0.045f), new Vector3(0.02f, 0f, -0.055f), new Vector3(0f, 0f, -0.03f) };
            var v = new List<Vector3>(); var t = new List<int>();
            for (int i = 1; i < pts.Length - 1; i++)
            {
                foreach (var flip in new[] { false, true })
                {
                    int b = v.Count; v.Add(pts[0]); v.Add(pts[i]); v.Add(pts[i + 1]);
                    if (flip) { t.Add(b); t.Add(b + 2); t.Add(b + 1); } else { t.Add(b); t.Add(b + 1); t.Add(b + 2); }
                }
            }
            wingMesh = new Mesh { name = "Bat Wing" }; wingMesh.SetVertices(v); wingMesh.SetTriangles(t, 0); wingMesh.RecalculateNormals(); wingMesh.RecalculateBounds();
        }

        private static Transform Part(string name, Transform parent, Mesh mesh, Material mat, Vector3 lp, Vector3 ls, Vector3 euler = default)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false);
            g.transform.localPosition = lp; g.transform.localScale = ls; g.transform.localEulerAngles = euler;
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return g.transform;
        }

        private Cluster MakeCluster(Roost r)
        {
            var c = new Cluster { roost = r, root = new GameObject("Bat Cluster (Zone " + r.zone + ")").transform };
            c.root.SetParent(transform, false); c.root.position = r.point.position;
            c.audio = c.root.gameObject.AddComponent<AudioSource>(); c.audio.spatialBlend = 1f; c.audio.rolloffMode = AudioRolloffMode.Linear; c.audio.minDistance = 2f; c.audio.maxDistance = 30f; c.audio.playOnAwake = false;
            var mat = batMaterials != null && r.zone < batMaterials.Length && batMaterials[r.zone] != null ? batMaterials[r.zone] : batMaterials[2];
            var glow = mat != null && mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor") : Color.cyan;
            for (int i = 0; i < r.count; i++)
            {
                var b = new Bat();
                b.root = new GameObject("Glowing Crystal Bat").transform; b.root.SetParent(c.root, false); b.root.localScale = Vector3.one * 1.4f;
                Part("Body", b.root, sphereMesh, mat, Vector3.zero, new Vector3(0.06f, 0.08f, 0.055f));
                Part("Head", b.root, sphereMesh, mat, new Vector3(0, 0.055f, 0.01f), Vector3.one * 0.045f);
                Part("Ear L", b.root, legMesh, mat, new Vector3(-0.012f, 0.08f, 0.005f), new Vector3(0.008f, 0.025f, 0.012f), new Vector3(0, 0, 15));
                Part("Ear R", b.root, legMesh, mat, new Vector3(0.012f, 0.08f, 0.005f), new Vector3(0.008f, 0.025f, 0.012f), new Vector3(0, 0, -15));
                b.wingR = Part("Wing R", b.root, wingMesh, mat, new Vector3(0.02f, 0.02f, 0), Vector3.one);
                b.wingL = Part("Wing L", b.root, wingMesh, mat, new Vector3(-0.02f, 0.02f, 0), new Vector3(-1, 1, 1));
                b.trail = b.root.gameObject.AddComponent<TrailRenderer>();
                b.trail.time = 0.5f; b.trail.startWidth = 0.05f; b.trail.endWidth = 0f; b.trail.minVertexDistance = 0.05f;
                b.trail.sharedMaterial = trailMaterial; b.trail.startColor = glow; b.trail.endColor = new Color(glow.r, glow.g, glow.b, 0f);
                b.trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; b.trail.emitting = false;
                float a = i / (float)r.count * Mathf.PI * 2f, rr = i == 0 ? 0f : Random.Range(0.12f, 0.35f);
                b.slot = new Vector3(Mathf.Cos(a) * rr, -0.09f - Random.Range(0f, 0.05f), Mathf.Sin(a) * rr);
                b.yaw = Random.Range(0f, 360f); b.phase = Random.Range(0f, 10f); b.flapRate = Random.Range(16f, 22f);
                b.root.localPosition = b.slot;
                c.bats.Add(b); BatCount++;
            }
            return c;
        }

        /// <summary>Startles a cluster into flight (also used by tests).</summary>
        public void Flush(Cluster c)
        {
            if (c.State != 0) return;
            c.State = 1; c.timer = Random.Range(5f, 8f); Flushes++;
            c.audio.pitch = Random.Range(0.9f, 1.15f); c.audio.PlayOneShot(flutter, 0.75f);
            c.audio.PlayOneShot(squeaks[Random.Range(0, squeaks.Length)], 0.35f);
            foreach (var b in c.bats)
            {
                b.orbitC = c.Position + new Vector3(Random.Range(-1.5f, 1.5f), -Random.Range(1.8f, 3.6f), Random.Range(-1.5f, 1.5f));
                b.orbitR = Random.Range(1.2f, 3.2f); b.orbitSpeed = Random.Range(1.6f, 2.6f) * (Random.value < 0.5f ? -1f : 1f);
                b.orbitY = Random.Range(0.3f, 0.9f); b.flyStart = b.root.position; b.phase = Random.Range(0f, 6.28f);
                b.trail.Clear(); b.trail.emitting = true;
            }
        }

        private void UpdateBats(Vector3 head, float handSpeed, Vector3 handPos)
        {
            float t = Time.time, dt = Time.deltaTime;
            foreach (var c in clusters)
            {
                var d = c.Position - head;
                if (d.sqrMagnitude > 60f * 60f)
                { // too far to see: don't animate, but never leave a cluster hanging mid-air
                    if (c.State != 0) Land(c);
                    continue;
                }
                if (c.State == 0)
                {
                    c.cooldown -= dt;
                    bool near = d.magnitude < flushDistance || (new Vector2(d.x, d.z).magnitude < flushBelowRadius && d.y > 0f);
                    var hd = c.Position - handPos; bool swing = handSpeed > swingSpeed && new Vector2(hd.x, hd.z).magnitude < swingDistance && hd.y > -2f; // waving your arms underneath (any ceiling height)
                    if (c.cooldown <= 0f && (near || swing)) Flush(c);
                    foreach (var b in c.bats)
                    {
                        // hanging upside down, wings folded, gentle sway + the odd wing stretch
                        b.root.localPosition = b.slot;
                        b.root.localRotation = Quaternion.Euler(180f + Mathf.Sin(t * 1.3f + b.phase) * 6f, b.yaw, Mathf.Sin(t * 0.9f + b.phase) * 5f);
                        float stretch = Mathf.Max(0f, Mathf.Sin(t * 0.37f + b.phase * 3f) - 0.96f) * 25f;
                        Fold(b, 78f - stretch * 60f);
                    }
                }
                else if (c.State == 1)
                {
                    c.timer -= dt;
                    foreach (var b in c.bats)
                    {
                        float a = t * b.orbitSpeed + b.phase;
                        var target = b.orbitC + new Vector3(Mathf.Cos(a) * b.orbitR, Mathf.Sin(t * 2.1f + b.phase) * b.orbitY, Mathf.Sin(a) * b.orbitR);
                        var prev = b.root.position;
                        b.root.position = Vector3.Lerp(prev, target, 1f - Mathf.Exp(-dt * 5f));
                        var vel = b.root.position - prev;
                        if (vel.sqrMagnitude > 1e-6f) b.root.rotation = Quaternion.LookRotation(vel.normalized, Vector3.up) * Quaternion.Euler(-80f, 0f, 0f);
                        Fold(b, Mathf.Sin(t * b.flapRate + b.phase) * 65f);
                    }
                    if (Random.value < dt * 0.6f) c.audio.PlayOneShot(squeaks[Random.Range(0, squeaks.Length)], 0.25f);
                    if (c.timer <= 0f) { c.State = 2; c.timer = 1.4f; foreach (var b in c.bats) b.flyStart = b.root.position; c.audio.PlayOneShot(flutter, 0.45f); }
                }
                else
                {
                    c.timer -= dt; float k = 1f - Mathf.Clamp01(c.timer / 1.4f); float e = k * k * (3f - 2f * k);
                    foreach (var b in c.bats)
                    {
                        var home = c.root.TransformPoint(b.slot);
                        var arc = Vector3.Lerp(b.flyStart, home, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 0.6f;
                        b.root.position = arc;
                        b.root.rotation = Quaternion.Slerp(b.root.rotation, Quaternion.Euler(180f, b.yaw, 0f), e);
                        Fold(b, Mathf.Lerp(Mathf.Sin(t * b.flapRate + b.phase) * 65f, 78f, e));
                    }
                    if (c.timer <= 0f) { c.State = 0; c.cooldown = 6f; foreach (var b in c.bats) b.trail.emitting = false; }
                }
            }
        }

        private static void Land(Cluster c)
        {
            c.State = 0; c.cooldown = 6f;
            foreach (var b in c.bats) { b.trail.emitting = false; b.trail.Clear(); b.root.localPosition = b.slot; b.root.localRotation = Quaternion.Euler(180f, b.yaw, 0f); Fold(b, 78f); }
        }

        private static void Fold(Bat b, float angle)
        {
            b.wingR.localRotation = Quaternion.Euler(0f, 0f, angle);
            b.wingL.localRotation = Quaternion.Euler(0f, 0f, -angle);
        }

        // ------------------------------------------------------------------ beetles
        private int CurrentZone()
        {
            var place = ambience != null ? ambience.Current : ProceduralAmbienceManager.Place.None;
            return place >= ProceduralAmbienceManager.Place.Zone1 ? place - ProceduralAmbienceManager.Place.Zone1 + 1 : 0;
        }

        /// <summary>Spawns a beetle on rock near the given point (returns null if no surface found).</summary>
        public GeodeBeetle SpawnBeetleNear(Vector3 from, int zone, float minDist = 2.5f, float maxDist = 14f)
        {
            for (int attempt = 0; attempt < 64; attempt++)
            {
                var dir = Random.onUnitSphere; dir.y = -Mathf.Abs(dir.y) * 0.8f - 0.15f; dir.Normalize();
                if (!Physics.Raycast(from, dir, out var hit, maxDist, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (hit.distance < minDist || !IsRock(hit.collider)) continue;
                var go = new GameObject("Golden Geode Beetle");
                go.transform.SetParent(transform, false);
                var b = go.AddComponent<GeodeBeetle>();
                b.Init(this, hit.point, hit.normal, zone, beetleMaterial, trailMaterial, sphereMesh, legMesh, beetleLifetime);
                beetles.Add(b);
                return b;
            }
            return null;
        }

        public static bool IsRock(Collider c)
        {
            if (c == null || c.isTrigger) return false;
            var n = c.name; var p = c.transform.parent != null ? c.transform.parent.name : "";
            return n.StartsWith("Skin ") || n.StartsWith("Floor") || n.StartsWith("Wall") || n.StartsWith("Ceiling") || p == "Rock Features" || n == "Rock" || n == "Boulder";
        }

        internal void Caught(GeodeBeetle b, Vector3 at, bool byPickaxe)
        {
            BeetlesCaught++;
            int reward = baseReward + rewardPerZone * Mathf.Max(0, b.Zone);
            var e = PlayerEconomyManager.Instance; if (e != null) e.AwardMoney(reward);
            var gold = new Color(1f, 0.82f, 0.25f);
            CaveGlowFX.Burst(at, gold, 70, 6f);
            MiningFeedback.Play(MiningSound.Chime, at, 0.9f, 1.25f);
            MiningFeedback.Play(MiningSound.Cash, at, 0.8f);
            MiningFeedback.Play(MiningSound.Shatter, at, 0.5f, 1.6f);
            MiningFeedback.HapticBoth(0.6f, 0.2f);
            FloatingPopup.Show("+$" + reward + "  Golden Geode Beetle!", at + Vector3.up * 0.25f, gold, 0.1f, 2f);
            int gems = 2 + (b.Zone >= 4 ? 1 : 0);
            for (int i = 0; i < gems && gemPrefabs.Length > 0; i++)
            {
                var prefab = gemPrefabs[Mathf.Min(gemPrefabs.Length - 1, i == 0 ? 0 : Random.Range(0, gemPrefabs.Length))];
                if (prefab == null) continue;
                var gem = Instantiate(prefab, at + Vector3.up * 0.15f + Random.insideUnitSphere * 0.08f, Random.rotation);
                var rb = gem.GetComponent<Rigidbody>(); if (rb != null) rb.linearVelocity = Vector3.up * 2.2f + Random.insideUnitSphere * 1.2f;
            }
            beetles.Remove(b);
        }

        internal void Burrowed(GeodeBeetle b) { BeetlesBurrowed++; beetles.Remove(b); }

        // ------------------------------------------------------------------ per frame
        private void Update()
        {
            var p = GorillaLocomotion.Player.Instance; if (p == null) return;
            var head = p.headCollider.transform.position;
            var l = p.leftHandFollower.position; var r = p.rightHandFollower.position;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            float sl = (l - lastL).magnitude / dt, sr = (r - lastR).magnitude / dt;
            lastL = l; lastR = r;
            if (sl > 20f) sl = 0f; if (sr > 20f) sr = 0f; // teleports
            UpdateBats(head, Mathf.Max(sl, sr), sl > sr ? l : r);

            int zone = CurrentZone();
            if (zone >= 2 && beetles.Count < maxBeetles && Time.time >= nextBeetle)
            {
                nextBeetle = Time.time + Random.Range(spawnDelay.x, spawnDelay.y);
                SpawnBeetleNear(head, zone);
            }
            for (int i = beetles.Count - 1; i >= 0; i--)
            {
                var b = beetles[i];
                if (b == null) { beetles.RemoveAt(i); continue; }
                if (!b.Burrowing && ((b.transform.position - l).magnitude < 0.17f || (b.transform.position - r).magnitude < 0.17f)) b.Catch(false);
            }
        }
    }

    /// <summary>One Golden Geode Beetle: crawls over rock surfaces (raycast-stuck to the bumpy skin), can be hit by
    /// the pickaxe (IMineable) or grabbed by a hand, and burrows away when its time runs out.</summary>
    public class GeodeBeetle : MonoBehaviour, IMineable
    {
        private CaveCritters owner;
        private Vector3 normal, fwd;
        private float life, speedTimer, speed, turn;
        private Transform body; private Transform[] legs;
        private Light glow; private TrailRenderer trail; private AudioSource audioSrc;
        private float burrowT = -1f;
        private Vector3 start;

        public int Zone { get; private set; }
        public bool Burrowing => burrowT >= 0f;
        public bool Caught { get; private set; }
        public float Travelled { get; private set; }
        public Vector3 SurfaceNormal => normal;

        internal void Init(CaveCritters o, Vector3 at, Vector3 n, int zone, Material mat, Material trailMat, Mesh sphere, Mesh cube, float lifetime)
        {
            owner = o; Zone = zone; normal = n.normalized; life = lifetime; start = at;
            fwd = Vector3.ProjectOnPlane(Random.onUnitSphere, normal).normalized;
            transform.position = at; transform.rotation = Quaternion.LookRotation(fwd, normal);
            body = new GameObject("Body").transform; body.SetParent(transform, false);
            Part(body, sphere, mat, new Vector3(0, 0.035f, -0.01f), new Vector3(0.1f, 0.055f, 0.14f));
            Part(body, sphere, mat, new Vector3(0, 0.03f, 0.07f), new Vector3(0.055f, 0.04f, 0.05f));
            Part(body, cube, mat, new Vector3(0, 0.06f, -0.01f), new Vector3(0.006f, 0.01f, 0.12f)); // wing-case seam ridge
            legs = new Transform[6];
            for (int i = 0; i < 6; i++)
            {
                float side = i < 3 ? -1f : 1f; float z = (i % 3 - 1) * 0.045f;
                legs[i] = Part(body, cube, mat, new Vector3(side * 0.06f, 0.015f, z), new Vector3(0.06f, 0.008f, 0.01f));
            }
            var col = gameObject.AddComponent<SphereCollider>(); col.isTrigger = true; col.radius = 0.11f; col.center = new Vector3(0, 0.04f, 0);
            var rb = gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
            gameObject.layer = 2; // Ignore Raycast: never a surface for the gorilla locomotion
            var lg = new GameObject("Glow"); lg.transform.SetParent(transform, false); lg.transform.localPosition = new Vector3(0, 0.12f, 0);
            glow = lg.AddComponent<Light>(); glow.type = LightType.Point; glow.color = new Color(1f, 0.78f, 0.3f); glow.range = 1.8f; glow.intensity = 1.4f; glow.shadows = LightShadows.None;
            trail = gameObject.AddComponent<TrailRenderer>(); trail.time = 1.3f; trail.startWidth = 0.05f; trail.endWidth = 0f; trail.minVertexDistance = 0.03f;
            trail.sharedMaterial = trailMat; trail.startColor = new Color(1f, 0.8f, 0.3f, 0.9f); trail.endColor = new Color(1f, 0.6f, 0.1f, 0f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            audioSrc = gameObject.AddComponent<AudioSource>(); audioSrc.spatialBlend = 1f; audioSrc.rolloffMode = AudioRolloffMode.Linear; audioSrc.minDistance = 0.5f; audioSrc.maxDistance = 9f;
            audioSrc.clip = ProceduralSounds.Skitter(); audioSrc.volume = 0.35f;
            NextBurst();
        }

        private static Transform Part(Transform parent, Mesh mesh, Material mat, Vector3 lp, Vector3 ls)
        {
            var g = new GameObject("Part"); g.transform.SetParent(parent, false); g.transform.localPosition = lp; g.transform.localScale = ls;
            g.AddComponent<MeshFilter>().sharedMesh = mesh; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return g.transform;
        }

        private void NextBurst()
        {
            bool move = speed <= 0.01f;
            speed = move ? Random.Range(0.35f, 0.6f) : 0f;
            speedTimer = move ? Random.Range(0.6f, 1.4f) : Random.Range(0.25f, 0.8f);
            turn = Random.Range(-140f, 140f);
            if (move && audioSrc != null) { audioSrc.pitch = Random.Range(0.9f, 1.3f); audioSrc.Play(); }
        }

        public bool ReceiveHit(int damage, int pickaxeTier, Vector3 hitPoint)
        {
            if (Burrowing || Caught) return false;
            Catch(true); return true;
        }

        public void Catch(bool byPickaxe)
        {
            if (Caught || Burrowing) return;
            Caught = true;
            owner.Caught(this, transform.position + normal * 0.05f, byPickaxe);
            Destroy(gameObject);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (Burrowing)
            {
                burrowT += dt / 0.7f;
                body.localScale = Vector3.one * Mathf.Max(0f, 1f - burrowT);
                body.localPosition = -Vector3.up * burrowT * 0.06f;
                glow.intensity = 1.4f * (1f - burrowT);
                if (burrowT >= 1f) { owner.Burrowed(this); Destroy(gameObject); }
                return;
            }
            life -= dt;
            if (life <= 0f)
            {
                burrowT = 0f; trail.emitting = false;
                MiningFeedback.Play(MiningSound.Crack, transform.position, 0.35f, 1.4f);
                CaveGlowFX.Burst(transform.position + normal * 0.03f, new Color(0.6f, 0.45f, 0.25f), 14, 0f);
                return;
            }
            speedTimer -= dt; if (speedTimer <= 0f) NextBurst();
            // scuttle: wander, stick to the surface, climb walls in front, wrap over edges
            fwd = Quaternion.AngleAxis(turn * dt * (speed > 0f ? 1f : 0f) + Mathf.Sin(Time.time * 7f) * 40f * dt, normal) * fwd;
            fwd = Vector3.ProjectOnPlane(fwd, normal).normalized;
            float step = speed * dt;
            if (step > 0f)
            {
                var pos = transform.position;
                if (Physics.Raycast(pos + normal * 0.04f, fwd, out var wall, step + 0.06f, ~0, QueryTriggerInteraction.Ignore) && CaveCritters.IsRock(wall.collider))
                { // climb onto the face in front
                    normal = wall.normal; pos = wall.point; fwd = Vector3.ProjectOnPlane(fwd, normal).normalized;
                    if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(Vector3.up, normal).normalized;
                }
                else
                {
                    var next = pos + fwd * step;
                    if (Physics.Raycast(next + normal * 0.25f, -normal, out var hit, 0.6f, ~0, QueryTriggerInteraction.Ignore) && CaveCritters.IsRock(hit.collider))
                    { pos = hit.point; normal = Vector3.Slerp(normal, hit.normal, 0.5f).normalized; }
                    else if (Physics.Raycast(next - normal * 0.05f, -fwd, out var edge, 0.3f, ~0, QueryTriggerInteraction.Ignore) && CaveCritters.IsRock(edge.collider))
                    { pos = edge.point; normal = edge.normal; } // wrapped over a convex edge
                    else { fwd = -fwd; turn = -turn; } // no rock ahead: turn back
                }
                Travelled += (pos - transform.position).magnitude;
                transform.position = pos;
            }
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(fwd, normal), 1f - Mathf.Exp(-dt * 12f));
            for (int i = 0; i < legs.Length; i++)
            {
                float ph = Time.time * 22f + (i % 2 == 0 ? 0f : Mathf.PI);
                legs[i].localRotation = Quaternion.Euler(0f, speed > 0f ? Mathf.Sin(ph) * 28f : 0f, (i < 3 ? 1f : -1f) * (18f + (speed > 0f ? Mathf.Cos(ph) * 10f : 0f)));
            }
            glow.intensity = 1.2f + Mathf.Sin(Time.time * 5f) * 0.25f;
        }
    }
}
