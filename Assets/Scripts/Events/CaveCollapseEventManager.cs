namespace GarMonkz.Events
{
    using System.Collections;
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using UnityEngine;

    public enum CollapseScale { Localized, FullCave }

    /// <summary>
    /// Periodically triggers Cave-In events in marked <see cref="CollapseZone"/> volumes.
    ///
    ///  - Localized Cave-In  — picks one weighted zone, telegraphs for 6-8 s, then rains
    ///                          boulders + dust for the collapse window, then spawns bonus
    ///                          high-tier ore chunks after it settles.
    ///  - Full-Cave Collapse — rare (hours apart); every <see cref="CollapseZone"/> collapses
    ///                          at once with a mine-wide siren, screen rumble, and dust.
    ///
    /// Runs client-side (local timers). Hooks into the existing <see cref="EventAnnouncer"/> used
    /// by <see cref="CaveEventManager"/> so announcements share the same floating banner UI.
    /// </summary>
    public class CaveCollapseEventManager : MonoBehaviour
    {
        public static CaveCollapseEventManager Instance { get; private set; }

        [Header("Shared UI")]
        [Tooltip("Optional; falls back to CaveEventManager.Instance.announcer at runtime if wired.")]
        [SerializeField] private EventAnnouncer announcer;

        [Header("Localized Cave-In")]
        [Tooltip("Seconds between Localized collapse spawns (first fires at startup + jitter).")]
        [SerializeField] private float localIntervalSeconds = 300f;
        [SerializeField] private float localIntervalJitter = 60f;
        [SerializeField, Range(6f, 10f)] private float telegraphSeconds = 7f;
        [SerializeField] private float collapseDurationSeconds = 5f;
        [SerializeField] private float settleSeconds = 3f;
        [Tooltip("Number of falling boulders spawned over the collapse duration (per zone).")]
        [SerializeField] private int bouldersPerZone = 10;
        [Tooltip("Number of bonus exposed chunks after the dust settles (per zone).")]
        [SerializeField] private int bonusChunksPerZone = 3;

        [Header("Full-Cave Collapse")]
        [Tooltip("Seconds between Full-Cave collapses (rare! Default: ~1 hour).")]
        [SerializeField] private float fullIntervalSeconds = 3600f;
        [SerializeField] private float fullIntervalJitter = 600f;
        [Tooltip("Multiplier on boulders during a Full-Cave collapse.")]
        [SerializeField] private float fullBoulderMultiplier = 1.4f;

        [Header("Prefabs")]
        [Tooltip("Optional boulder prefab — if null, a sphere placeholder is spawned at runtime.")]
        [SerializeField] private FallingBoulder boulderPrefab;

        [Tooltip("Reward ore chunks spawned after the dust settles (high-tier recommended).")]
        [SerializeField] private OreChunk[] bonusChunkPrefabs;

        [Header("Telegraph FX")]
        [Tooltip("Dust + pebble particle prefab shown inside every zone during the telegraph.")]
        [SerializeField] private ParticleSystem dustParticlePrefab;

        [Tooltip("Flashing warning light prefab shown at each zone during the telegraph.")]
        [SerializeField] private Light warningLightPrefab;

        [SerializeField] private Color warningLightColor = new Color(1f, 0.25f, 0.1f);
        [SerializeField] private float warningLightIntensity = 3.5f;
        [SerializeField] private float warningLightFlashHz = 2.6f;

        [Header("Startup")]
        [Tooltip("Seconds of grace period at startup before the first collapse timer begins.")]
        [SerializeField] private float startupGraceSeconds = 60f;

        [Header("Haptics")]
        [SerializeField, Range(0f, 1f)] private float telegraphHaptic = 0.35f;
        [SerializeField, Range(0f, 1f)] private float collapseHaptic = 0.85f;

        private float nextLocalAt;
        private float nextFullAt;
        private bool localActive, fullActive;
        private readonly List<GameObject> transientFX = new List<GameObject>();

        // ---- Unity lifecycle ----

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            CleanupFX();
        }

        private void Start()
        {
            ScheduleNextLocal(startupGraceSeconds);
            ScheduleNextFull(startupGraceSeconds * 4f);
            if (announcer == null && CaveEventManager.Instance != null)
            {
                // Reflect the shared announcer at runtime; CaveEventManager's is private so
                // we fall back to FindFirstObjectByType.
                announcer = FindFirstObjectByType<EventAnnouncer>();
            }
        }

        private void Update()
        {
            if (!localActive && !fullActive && CollapseZone.All.Count > 0)
            {
                if (Time.time >= nextFullAt) StartCoroutine(RunFullCollapse());
                else if (Time.time >= nextLocalAt) StartCoroutine(RunLocalCollapse());
            }
        }

        // ---- scheduling ----

        private void ScheduleNextLocal(float baseDelay)
        {
            nextLocalAt = Time.time + baseDelay + Random.Range(0f, localIntervalJitter);
        }

        private void ScheduleNextFull(float baseDelay)
        {
            nextFullAt = Time.time + Mathf.Max(baseDelay, fullIntervalSeconds)
                       + Random.Range(0f, fullIntervalJitter);
        }

        [ContextMenu("Trigger Localized Collapse Now")]
        public void ForceLocalCollapse()
        {
            if (!localActive && !fullActive) StartCoroutine(RunLocalCollapse());
        }

        [ContextMenu("Trigger Full-Cave Collapse Now")]
        public void ForceFullCollapse()
        {
            if (!localActive && !fullActive) StartCoroutine(RunFullCollapse());
        }

        // ---- localised collapse ----

        private IEnumerator RunLocalCollapse()
        {
            localActive = true;
            var zone = PickWeightedZone();
            if (zone == null) { localActive = false; ScheduleNextLocal(localIntervalSeconds); yield break; }

            Announce("⚠ CAVE-IN WARNING ⚠\n<size=55%>" + zone.ZoneName + " is about to collapse — find an alcove!</size>",
                new Color(1f, 0.4f, 0.1f), telegraphSeconds);
            PlayTelegraph(new[] { zone });
            yield return new WaitForSeconds(telegraphSeconds);

            yield return StartCoroutine(Collapse(new[] { zone }, bouldersPerZone, collapseDurationSeconds));

            yield return new WaitForSeconds(settleSeconds);
            SpawnBonusChunks(new[] { zone }, bonusChunksPerZone);
            Announce("The dust settles...\n<size=55%>Bonus ore exposed in " + zone.ZoneName + "!</size>",
                new Color(0.8f, 0.9f, 0.4f), 4f);

            CleanupFX();
            localActive = false;
            ScheduleNextLocal(localIntervalSeconds);
        }

        // ---- full-cave collapse ----

        private IEnumerator RunFullCollapse()
        {
            fullActive = true;
            var zones = new List<CollapseZone>(CollapseZone.All);
            if (zones.Count == 0) { fullActive = false; ScheduleNextFull(fullIntervalSeconds); yield break; }

            Announce("☠ FULL-CAVE COLLAPSE ☠\n<size=55%>The whole mine is caving in — RUN!</size>",
                new Color(1f, 0.15f, 0.15f), telegraphSeconds + 1f);
            PlayTelegraph(zones);
            MiningFeedback.Play(MiningSound.Siren, HeadPosition(), 1f);
            MiningFeedback.HapticBoth(telegraphHaptic + 0.2f, 1.5f);
            yield return new WaitForSeconds(telegraphSeconds + 1f);

            int boulders = Mathf.CeilToInt(bouldersPerZone * fullBoulderMultiplier);
            yield return StartCoroutine(Collapse(zones, boulders, collapseDurationSeconds + 2f));

            yield return new WaitForSeconds(settleSeconds);
            SpawnBonusChunks(zones, bonusChunksPerZone + 2);
            Announce("THE MINE HOLDS...\n<size=55%>Bonus ore exposed across every pocket!</size>",
                new Color(1f, 0.85f, 0.2f), 6f);

            CleanupFX();
            fullActive = false;
            ScheduleNextFull(fullIntervalSeconds);
            ScheduleNextLocal(localIntervalSeconds);
        }

        // ---- collapse core (shared) ----

        private IEnumerator Collapse(IList<CollapseZone> zones, int bouldersPerZone, float duration)
        {
            MiningFeedback.Play(MiningSound.Rumble, HeadPosition(), 1f);
            MiningFeedback.HapticBoth(collapseHaptic, 0.4f);

            var rng = new System.Random();
            float endAt = Time.time + duration;
            float nextBoulderAt = Time.time;
            int spawned = 0;
            int total = bouldersPerZone * zones.Count;

            while (Time.time < endAt && spawned < total)
            {
                if (Time.time >= nextBoulderAt)
                {
                    foreach (var z in zones)
                    {
                        if (spawned >= total) break;
                        SpawnBoulder(z, rng);
                        spawned++;
                    }
                    nextBoulderAt = Time.time + Mathf.Max(0.08f, duration / total * zones.Count * 0.9f);
                }
                yield return null;
            }

            MiningFeedback.Play(MiningSound.Crack, HeadPosition(), 0.7f);
        }

        private void SpawnBoulder(CollapseZone zone, System.Random rng)
        {
            var ceiling = zone.RandomCeilingPoint(rng);
            FallingBoulder b = boulderPrefab != null
                ? FallingBoulder.Spawn(boulderPrefab, ceiling, zone.transform)
                : FallingBoulder.SpawnPlaceholder(ceiling, zone.transform);
            if (b != null) transientFX.Add(b.gameObject);
        }

        private void SpawnBonusChunks(IList<CollapseZone> zones, int perZone)
        {
            if (bonusChunkPrefabs == null || bonusChunkPrefabs.Length == 0) return;
            var rng = new System.Random();
            foreach (var zone in zones)
            {
                for (int i = 0; i < perZone; i++)
                {
                    var prefab = bonusChunkPrefabs[rng.Next(bonusChunkPrefabs.Length)];
                    if (prefab == null) continue;
                    var pos = zone.RandomFloorPoint(rng) + Vector3.up * 0.25f;
                    var chunk = Instantiate(prefab, pos, Random.rotation);
                    var body = chunk.GetComponent<Rigidbody>();
                    if (body != null) body.linearVelocity = (Vector3.up + Random.insideUnitSphere * 0.6f).normalized * 1.2f;
                }
            }
        }

        // ---- telegraph FX ----

        private void PlayTelegraph(IList<CollapseZone> zones)
        {
            MiningFeedback.Play(MiningSound.Rumble, HeadPosition(), 0.7f);
            MiningFeedback.Play(MiningSound.Siren, HeadPosition(), 0.6f);
            MiningFeedback.HapticBoth(telegraphHaptic, 0.5f);

            foreach (var z in zones)
            {
                if (dustParticlePrefab != null)
                {
                    var ps = Instantiate(dustParticlePrefab, z.WorldBounds.center + Vector3.up * z.WorldBounds.extents.y * 0.6f, Quaternion.identity);
                    ps.transform.SetParent(z.transform, true);
                    ps.Play(true);
                    transientFX.Add(ps.gameObject);
                }
                if (warningLightPrefab != null)
                {
                    var light = Instantiate(warningLightPrefab, z.WorldBounds.center + Vector3.up * z.WorldBounds.extents.y * 0.8f, Quaternion.identity);
                    light.color = warningLightColor;
                    light.intensity = warningLightIntensity;
                    light.transform.SetParent(z.transform, true);
                    var flasher = light.gameObject.AddComponent<WarningLightFlasher>();
                    flasher.Init(warningLightFlashHz, warningLightIntensity);
                    transientFX.Add(light.gameObject);
                }
            }
        }

        private void CleanupFX()
        {
            foreach (var go in transientFX) if (go != null) Destroy(go);
            transientFX.Clear();
        }

        // ---- helpers ----

        private static CollapseZone PickWeightedZone()
        {
            var zones = CollapseZone.All;
            if (zones.Count == 0) return null;
            float total = 0f;
            foreach (var z in zones) total += Mathf.Max(0.01f, z.SelectionWeight);
            float roll = Random.value * total;
            float acc = 0f;
            foreach (var z in zones)
            {
                acc += Mathf.Max(0.01f, z.SelectionWeight);
                if (roll <= acc) return z;
            }
            return zones[zones.Count - 1];
        }

        private void Announce(string msg, Color c, float seconds)
        {
            if (announcer != null) announcer.Show(msg, c, seconds);
        }

        private static Vector3 HeadPosition()
        {
            var p = GorillaLocomotion.Player.Instance;
            return p != null ? p.headCollider.transform.position : Vector3.zero;
        }
    }

    /// <summary>Flashes a light at <paramref name="hz"/> cycles per second while alive.</summary>
    public class WarningLightFlasher : MonoBehaviour
    {
        private Light light;
        private float hz = 2.5f;
        private float baseIntensity = 3f;

        public void Init(float frequency, float baseI) { hz = frequency; baseIntensity = baseI; }

        private void Awake() { light = GetComponent<Light>(); }

        private void Update()
        {
            if (light == null) return;
            float t = Mathf.Abs(Mathf.Sin(Time.time * hz * Mathf.PI));
            light.intensity = baseIntensity * (0.25f + 0.75f * t);
        }
    }
}
