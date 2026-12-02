namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using GarMonkz.Shop;
    using GarMonkz.Wildlife;
    using UnityEngine;

    /// <summary>
    /// Applies progressive zone reverb/echo to the AudioListener and spawns subtle 3D crystal hums
    /// near high-tier ore nodes. Attach to any persistent scene GameObject; it locates the
    /// AudioListener at runtime and adds AudioReverbFilter + AudioEchoFilter to it.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class CaveAudioController : MonoBehaviour
    {
        public static CaveAudioController Instance { get; private set; }

        [SerializeField] private float blendSpeed = 1.5f;

        [Header("Crystal proximity hum")]
        [SerializeField] private float humFadeInDistance  = 3f;
        [SerializeField] private float humFadeOutDistance = 12f;
        [SerializeField] private float humBaseVolume      = 0.18f;

        // ---- zone profiles ----

        private struct ZoneProfile
        {
            public float reverbDecay;    // AudioReverbFilter.reverbDecay (0 = off)
            public float reverbWet;      // AudioReverbFilter.room (-10000..0 dB; map 0..1 → -6000..0)
            public float echoDryMix;     // AudioEchoFilter.dryMix
            public float echoWetMix;     // AudioEchoFilter.wetMix
            public float echoDelay;      // AudioEchoFilter.delay (ms)
        }

        private static readonly ZoneProfile[] Profiles =
        {
            // Surface / Outpost — silent
            new ZoneProfile { reverbDecay = 0f, reverbWet = 0f, echoDryMix = 1f, echoWetMix = 0f, echoDelay = 100f },
            // Zone 1 — minimal whisper
            new ZoneProfile { reverbDecay = 0.4f, reverbWet = 0.08f, echoDryMix = 0.95f, echoWetMix = 0.05f, echoDelay = 100f },
            // Zone 2 — light cavern
            new ZoneProfile { reverbDecay = 0.7f, reverbWet = 0.18f, echoDryMix = 0.90f, echoWetMix = 0.12f, echoDelay = 130f },
            // Zone 3 — tunnel echo
            new ZoneProfile { reverbDecay = 1.0f, reverbWet = 0.30f, echoDryMix = 0.85f, echoWetMix = 0.22f, echoDelay = 160f },
            // Zone 4 — deep resonant
            new ZoneProfile { reverbDecay = 1.6f, reverbWet = 0.45f, echoDryMix = 0.80f, echoWetMix = 0.34f, echoDelay = 200f },
            // Zone 5 — heavy cavernous
            new ZoneProfile { reverbDecay = 2.4f, reverbWet = 0.60f, echoDryMix = 0.72f, echoWetMix = 0.48f, echoDelay = 250f },
            // Zone 6 — maximum abyssal
            new ZoneProfile { reverbDecay = 3.5f, reverbWet = 0.78f, echoDryMix = 0.60f, echoWetMix = 0.65f, echoDelay = 320f },
        };

        // ---- runtime state ----

        private AudioReverbFilter reverbFilter;
        private AudioEchoFilter   echoFilter;

        // current blended values
        private float curDecay, curWet, curDryMix, curWetMix, curDelay;

        private ProceduralAmbienceManager ambience;
        private Transform listenerTransform;

        [Header("Quest VR polish")]
        [Tooltip("Interval between crystal-hum distance rechecks. 0 = every frame (0.15s is inaudible on Quest and removes a per-frame loop over every high-tier node).")]
        [SerializeField, Min(0f)] private float humUpdateInterval = 0.15f;
        private float nextHumUpdateTime;

        // crystal hum sources: (node, AudioSource)
        private readonly List<(OreNode node, AudioSource src)> humSources = new List<(OreNode, AudioSource)>();

        // ---- Unity lifecycle ----

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        private void Start()
        {
            var listener = FindFirstObjectByType<AudioListener>();
            if (listener == null)
            {
                Debug.LogWarning("[CaveAudioController] No AudioListener found; cave reverb disabled.");
                enabled = false;
                return;
            }

            listenerTransform = listener.transform;

            reverbFilter = listener.GetComponent<AudioReverbFilter>();
            if (reverbFilter == null) reverbFilter = listener.gameObject.AddComponent<AudioReverbFilter>();
            reverbFilter.reverbPreset = AudioReverbPreset.User;
            reverbFilter.reverbLevel  = -10000f; // silent until a zone is entered

            echoFilter = listener.GetComponent<AudioEchoFilter>();
            if (echoFilter == null) echoFilter = listener.gameObject.AddComponent<AudioEchoFilter>();

            ambience = FindFirstObjectByType<ProceduralAmbienceManager>();

            // apply surface profile immediately
            ApplyImmediate(Profiles[0]);
            RegisterHighTierNodes();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            var target = TargetProfile();
            BlendToward(target);

            // Hum volume rechecks are inaudibly throttled so the per-frame cost in the deep caves
            // (where dozens of crystal nodes each own an AudioSource) collapses to a single pass
            // ~7x/sec instead of 72–90x/sec on Quest.
            if (humUpdateInterval <= 0f || Time.time >= nextHumUpdateTime)
            {
                nextHumUpdateTime = Time.time + humUpdateInterval;
                UpdateHums();
            }
        }

        // ---- zone detection ----

        private ZoneProfile TargetProfile()
        {
            // prefer ProceduralAmbienceManager.Current if available
            if (ambience != null)
            {
                var place = ambience.Current;
                switch (place)
                {
                    case ProceduralAmbienceManager.Place.Zone1: return Profiles[1];
                    case ProceduralAmbienceManager.Place.Zone2: return Profiles[2];
                    case ProceduralAmbienceManager.Place.Zone3: return Profiles[3];
                    case ProceduralAmbienceManager.Place.Zone4: return Profiles[4];
                    case ProceduralAmbienceManager.Place.Zone5: return Profiles[5];
                    case ProceduralAmbienceManager.Place.Zone6: return Profiles[6];
                    default:                                     return Profiles[0];
                }
            }

            // fallback: use HeadlampController zone index
            if (HeadlampController.Instance != null)
            {
                int idx = HeadlampController.Instance.CurrentZoneIndex + 1; // -1→0 (surface), 0→1 (z1) …
                return Profiles[Mathf.Clamp(idx, 0, Profiles.Length - 1)];
            }

            return Profiles[0];
        }

        // ---- blend ----

        private void BlendToward(ZoneProfile t)
        {
            float dt = Time.deltaTime * blendSpeed;
            curDecay  = Mathf.MoveTowards(curDecay,  t.reverbDecay, dt * 2f);
            curWet    = Mathf.MoveTowards(curWet,    t.reverbWet,   dt);
            curDryMix = Mathf.MoveTowards(curDryMix, t.echoDryMix,  dt);
            curWetMix = Mathf.MoveTowards(curWetMix, t.echoWetMix,  dt);
            curDelay  = Mathf.MoveTowards(curDelay,  t.echoDelay,   dt * 60f);

            if (reverbFilter != null)
            {
                reverbFilter.decayTime  = Mathf.Max(0.1f, curDecay);
                // map 0..1 wet to -6000..0 dB (Unity's reverbLevel range is -10000..2000)
                reverbFilter.reverbLevel = curWet < 0.001f ? -10000f : Mathf.Lerp(-6000f, 0f, curWet);
            }

            if (echoFilter != null)
            {
                echoFilter.dryMix  = curDryMix;
                echoFilter.wetMix  = curWetMix;
                echoFilter.delay   = curDelay;
            }
        }

        private void ApplyImmediate(ZoneProfile p)
        {
            curDecay = p.reverbDecay; curWet = p.reverbWet;
            curDryMix = p.echoDryMix; curWetMix = p.echoWetMix; curDelay = p.echoDelay;
            BlendToward(p);
        }

        // ---- crystal hum ----

        private void RegisterHighTierNodes()
        {
            foreach (var node in FindObjectsByType<OreNode>(FindObjectsSortMode.None))
            {
                if (node.DropType == ChunkType.VoidObsidian || node.DropType == ChunkType.PrismaticStarCore)
                {
                    var go  = new GameObject("CrystalHum_" + node.name);
                    go.transform.SetParent(node.transform, false);
                    var src = go.AddComponent<AudioSource>();
                    src.clip        = ProceduralSounds.CrystalHum();
                    src.loop        = true;
                    src.spatialBlend = 1f;
                    src.minDistance  = 0.5f;
                    src.maxDistance  = humFadeOutDistance;
                    src.rolloffMode  = AudioRolloffMode.Linear;
                    src.volume       = 0f;
                    src.dopplerLevel = 0f;
                    src.Play();
                    humSources.Add((node, src));
                }
            }
        }

        private void UpdateHums()
        {
            var listener = listenerTransform;
            if (listener == null) return;

            // Scale the move rate by the throttle interval so a slower cadence still fades at the
            // same rate (1.5 volume units per second).
            float stepDelta = Mathf.Max(Time.deltaTime, humUpdateInterval);
            float stepRate  = 1.5f * stepDelta;

            for (int i = humSources.Count - 1; i >= 0; i--)
            {
                var (node, src) = humSources[i];
                if (node == null || src == null) { humSources.RemoveAt(i); continue; }

                float dist = Vector3.Distance(listener.position, src.transform.position);
                float t    = 1f - Mathf.InverseLerp(humFadeInDistance, humFadeOutDistance, dist);
                float targetVol = node.IsBroken ? 0f : humBaseVolume * t;
                src.volume = Mathf.MoveTowards(src.volume, targetVol, stepRate);
            }
        }
    }
}
