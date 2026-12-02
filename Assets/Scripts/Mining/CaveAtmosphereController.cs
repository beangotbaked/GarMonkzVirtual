namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using UnityEngine;
    using UnityEngine.Rendering;

    /// <summary>
    /// Place on a BoxCollider (isTrigger = true) at a zone's entrance to notify CaveAtmosphereController
    /// when the local player's physics body enters or leaves.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class CaveAtmosphereTrigger : MonoBehaviour
    {
        // 1-6 are the original cave zones; 7-10 are the Kraken Caves zones:
        //   7 = Sunken Trench Entry          (clear, bioluminescent — 0% darkness)
        //   8 = Bioluminescent Leviathan Cav (clear, bioluminescent — 0% darkness)
        //   9 = Shattered Coral & Bone Chasm (pitch-black fog — 45% darkness)
        //  10 = Abyssal Trench / Kraken's Maw (pitch-black fog — 80% darkness)
        [SerializeField, Range(1, 10)] private int zoneNumber = 1;

        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        private void OnTriggerEnter(Collider other)
        {
            if (!IsLocalBody(other)) return;
            CaveAtmosphereController.Instance?.OnZoneEnter(zoneNumber);
        }

        private void OnTriggerExit(Collider other)
        {
            if (!IsLocalBody(other)) return;
            CaveAtmosphereController.Instance?.OnZoneExit(zoneNumber);
        }

        // Only the player's body rigidbody (GorillaLocomotion.Player), not hands or backpack,
        // so each zone trigger sees exactly one Enter and one Exit per zone crossing.
        private static bool IsLocalBody(Collider c) =>
            c.attachedRigidbody != null &&
            c.attachedRigidbody.GetComponent<GorillaLocomotion.Player>() != null;
    }

    /// <summary>
    /// Drives progressive pitch-black fog and ambient dimming across cave Zones 1-10.
    ///
    ///   Zone 1 &amp; 2  –  0% darkness  (normal lit caverns, faint ambient haze)
    ///   Zone 3      – 30% ambient dim  + noticeable black fog (long-range visibility cut)
    ///   Zone 4      – 50% ambient dim  + tight black fog (far walls disappear)
    ///   Zone 5      – 70% ambient dim  + thick fog (short unlit sightlines)
    ///   Zone 6      – 80% ambient dim  + dense claustrophobic fog (barely beyond arm's reach unlit)
    ///
    /// Kraken Caves — entering any Kraken zone CLEARS Zone 6's pitch-black fog:
    ///   Zone 7 (Sunken Trench Entry)      –  0% darkness, cool bioluminescent ambient, light teal haze.
    ///   Zone 8 (Leviathan Cavern)         –  0% darkness, brighter bioluminescent ambient, clear sightlines.
    ///   Zone 9 (Shattered Coral/Bone)     – 45% ambient dim + pitch-black fog returns (medium density).
    ///   Zone 10 (Abyssal Trench / Maw)    – 80% ambient dim + densest pitch-black fog of the game.
    ///
    /// Setup
    ///   1. Add CaveAtmosphereController to any persistent scene GameObject (once).
    ///   2. Place a BoxCollider (isTrigger = true) + CaveAtmosphereTrigger at each zone entrance.
    ///      Set zoneNumber on each trigger (1-6). Overlapping triggers are fine – deepest zone wins.
    ///   3. Tune the ZoneProfiles array in the Inspector if needed; defaults match the spec above.
    ///
    /// Execution order
    ///   Runs at LateUpdate order 500, after HeadlampController and CaveEventManager (default Update order 0)
    ///   but before OverworldAtmosphere (LateUpdate order 1000). OverworldAtmosphere therefore cleanly
    ///   wins while the player is above ground, restoring sky fog and Day/Night lighting.
    ///   During an active Prismatic Rift event, CaveAtmosphereController skips its direct RenderSettings
    ///   write and instead exposes ZoneAmbient / ZoneFogColor / ZoneFogDensity so CaveEventManager can
    ///   blend the rift tint on top of the correct zone darkness.
    ///
    /// Fog piercing (lights)
    ///   Headlamp SpotLight, Crystal Lantern point lights, and CrystalGlowLight point lights are all
    ///   real-time Unity lights. They illuminate nearby geometry regardless of fog density — objects
    ///   inside their illumination cone or range appear lit against the black fog. No extra C# is needed.
    ///   FogMode.ExponentialSquared is applied per-fragment in the shader and is fully compatible with
    ///   Meta Quest single-pass stereo instancing (#pragma multi_compile_fog in Standard/URP shaders).
    ///   All lantern and crystal lights already use LightShadows.None, which is correct for Quest.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public class CaveAtmosphereController : MonoBehaviour
    {
        [System.Serializable]
        public class ZoneProfile
        {
            [Tooltip("Cave zone number (1-10) this profile applies to. 7-10 are Kraken Caves zones.")]
            [Range(1, 10)] public int zoneNumber = 3;
            [Tooltip("How much to dim ambient light relative to the surface baseline. 0=none, 0.8=80% darker.")]
            [Range(0f, 1f)] public float ambientDimPenalty = 0.30f;
            [Tooltip("ExponentialSquared fog density. 0=clear, ~0.025=noticeable, ~0.08=dense.")]
            [Min(0f)] public float fogDensity = 0.025f;
        }

        public static CaveAtmosphereController Instance { get; private set; }

        [Header("Surface / Hub baseline  (Zones 0–2)")]
        [Tooltip("Ambient light colour in the lit Hub and shallow cavern zones.")]
        [SerializeField] private Color surfaceAmbient = new Color(0.22f, 0.17f, 0.13f);
        [Tooltip("Fog colour in the lit Hub / Zone 1-2 caverns. Near-black gives a natural cave feel.")]
        [SerializeField] private Color surfaceFogColor = new Color(0.04f, 0.03f, 0.02f);
        [Tooltip("Baseline fog density in Zones 0-2 (a faint depth haze only).")]
        [SerializeField] private float surfaceFogDensity = 0.004f;

        [Header("Zone profiles  (Zones 3–10, inspector-tunable)")]
        [SerializeField] private ZoneProfile[] profiles =
        {
            new ZoneProfile { zoneNumber = 3,  ambientDimPenalty = 0.30f, fogDensity = 0.025f },
            new ZoneProfile { zoneNumber = 4,  ambientDimPenalty = 0.50f, fogDensity = 0.045f },
            new ZoneProfile { zoneNumber = 5,  ambientDimPenalty = 0.70f, fogDensity = 0.065f },
            new ZoneProfile { zoneNumber = 6,  ambientDimPenalty = 0.80f, fogDensity = 0.080f },
            // Kraken Zones 7-8: NO pitch-black fog. Clear bioluminescent visibility overrides Zone 6 darkness.
            new ZoneProfile { zoneNumber = 7,  ambientDimPenalty = 0.00f, fogDensity = 0.006f },
            new ZoneProfile { zoneNumber = 8,  ambientDimPenalty = 0.00f, fogDensity = 0.004f },
            // Kraken Zones 9-10: pitch-black fog returns and deepens toward the Kraken's Maw.
            new ZoneProfile { zoneNumber = 9,  ambientDimPenalty = 0.45f, fogDensity = 0.050f },
            new ZoneProfile { zoneNumber = 10, ambientDimPenalty = 0.80f, fogDensity = 0.095f },
        };

        [Header("Kraken bioluminescent ambient  (Zones 7-8)")]
        [Tooltip("Cool deep-sea ambient colour used in the clear-visibility Kraken zones (7 & 8). " +
                 "Overrides the Zone 1-2 warm ambient so the caverns read as bioluminescent.")]
        [SerializeField] private Color krakenBioAmbient = new Color(0.18f, 0.32f, 0.42f);
        [Tooltip("Fog colour in the clear Kraken zones. A deep teal gives atmospheric depth without darkness.")]
        [SerializeField] private Color krakenBioFogColor = new Color(0.04f, 0.10f, 0.14f);

        [Header("Blend")]
        [Tooltip("How fast the atmosphere transitions when the player crosses a zone boundary (units/sec).")]
        [SerializeField, Min(0.05f)] private float blendSpeed = 1.2f;

        // Public properties so CaveEventManager can use these as the base for its rift-tint blend.
        public Color ZoneAmbient   { get; private set; }
        public Color ZoneFogColor  { get; private set; }
        public float ZoneFogDensity { get; private set; }

        private readonly HashSet<int> occupied = new HashSet<int>();
        private int currentZone;        // 0 = surface/hub, 1-6 = cave zone
        private Color fromAmbient, fromFog;
        private float fromDensity, blend = 1f;

        // Cached RenderSettings mirror — avoids re-writing identical values (and the ambient-probe
        // SphericalHarmonics allocation) every frame once a zone has fully settled.
        private Color lastWrittenAmbient = new Color(-1f, 0f, 0f);
        private Color lastWrittenFog = new Color(-1f, 0f, 0f);
        private float lastWrittenDensity = -1f;
        private SphericalHarmonicsL2 reusableSh;

        private void Awake()
        {
            Instance = this;
            ZoneAmbient    = surfaceAmbient;
            ZoneFogColor   = surfaceFogColor;
            ZoneFogDensity = surfaceFogDensity;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // Called by CaveAtmosphereTrigger on the local player's body entering a zone volume.
        internal void OnZoneEnter(int zone)
        {
            occupied.Add(zone);
            RefreshZone();
        }

        // Called by CaveAtmosphereTrigger on the local player's body leaving a zone volume.
        internal void OnZoneExit(int zone)
        {
            occupied.Remove(zone);
            RefreshZone();
        }

        private void RefreshZone()
        {
            int deepest = 0;
            foreach (int z in occupied) if (z > deepest) deepest = z;
            if (deepest == currentZone) return;
            fromAmbient  = ZoneAmbient;
            fromFog      = ZoneFogColor;
            fromDensity  = ZoneFogDensity;
            blend        = 0f;
            currentZone  = deepest;
        }

        private void LateUpdate()
        {
            // Always keep the blended values current — CaveEventManager reads them as rift-blend base.
            if (blend < 1f)
            {
                blend = Mathf.Min(1f, blend + Time.deltaTime * blendSpeed);
                float k = Mathf.SmoothStep(0f, 1f, blend);
                GetTargetProfile(currentZone, out Color tAmb, out Color tFog, out float tDen);
                ZoneAmbient    = Color.Lerp(fromAmbient, tAmb, k);
                ZoneFogColor   = Color.Lerp(fromFog,     tFog, k);
                ZoneFogDensity = Mathf.Lerp(fromDensity, tDen, k);
            }

            // Skip the direct RenderSettings write when:
            //   • The player is in the Overworld (OverworldAtmosphere at order 1000 handles that).
            //   • A Prismatic Rift event is running (CaveEventManager writes the blended result itself,
            //     using our ZoneAmbient/etc as the base so zone darkness shows through the rift tint).
            if (GarMonkz.Overworld.OverworldAtmosphere.Instance != null &&
                GarMonkz.Overworld.OverworldAtmosphere.Instance.InOverworld)
                return;

            if (GarMonkz.Events.CaveEventManager.Instance != null &&
                GarMonkz.Events.CaveEventManager.Instance.IsRiftActive)
                return;

            // Write the zone atmosphere. OverworldAtmosphere (order 1000) will override when above ground.
            // Skip the writes (and the ambient-probe SphericalHarmonics allocation) once the zone has
            // settled and nothing has changed — this is the hot path on Quest in the lit Hub.
            bool fogChanged = ZoneFogColor != lastWrittenFog || !Mathf.Approximately(ZoneFogDensity, lastWrittenDensity);
            bool ambChanged = ZoneAmbient != lastWrittenAmbient;
            if (fogChanged || ambChanged)
            {
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                if (ambChanged) { WriteAmbient(ZoneAmbient); lastWrittenAmbient = ZoneAmbient; }
                if (fogChanged)
                {
                    RenderSettings.fogColor = ZoneFogColor;
                    RenderSettings.fogDensity = ZoneFogDensity;
                    lastWrittenFog = ZoneFogColor;
                    lastWrittenDensity = ZoneFogDensity;
                }
            }
        }

        private void GetTargetProfile(int zone, out Color ambient, out Color fog, out float density)
        {
            // Zones 0-2: lit Hub / shallow caverns — no darkness penalty.
            if (zone <= 2)
            {
                ambient = surfaceAmbient;
                fog     = surfaceFogColor;
                density = surfaceFogDensity;
                return;
            }
            // Kraken Zones 7-8: CLEAR bioluminescent visibility — NO pitch-black fog.
            // Teal-coloured deep-sea haze (not black) at a low density so players can actually
            // see and admire the massive, detailed caverns that sit behind the Zone 6 Kraken Door.
            if (zone == 7 || zone == 8)
            {
                foreach (var p in profiles)
                {
                    if (p.zoneNumber == zone)
                    {
                        ambient = krakenBioAmbient;
                        fog     = krakenBioFogColor;
                        density = p.fogDensity;
                        return;
                    }
                }
                ambient = krakenBioAmbient;
                fog     = krakenBioFogColor;
                density = 0.005f;
                return;
            }
            // Zones 3-6 and Kraken Zones 9-10: pitch-black fog returns and deepens with ambient dim.
            foreach (var p in profiles)
            {
                if (p.zoneNumber == zone)
                {
                    ambient = surfaceAmbient * (1f - p.ambientDimPenalty);
                    fog     = Color.black;
                    density = p.fogDensity;
                    return;
                }
            }
            // Unmapped deeper zone: fall back to max darkness (Kraken Zone 10 values).
            ambient = surfaceAmbient * 0.20f;
            fog     = Color.black;
            density = 0.095f;
        }

        private void WriteAmbient(Color c)
        {
            RenderSettings.ambientMode  = AmbientMode.Flat;
            RenderSettings.ambientLight = c;
            // Update the ambient probe so PBR materials sample the correct indirect light. We reuse
            // a single SphericalHarmonicsL2 field (Clear + AddAmbientLight) so the per-frame write
            // allocates nothing — important for Quest GC headroom.
            reusableSh.Clear();
            reusableSh.AddAmbientLight(c);
            RenderSettings.ambientProbe = reusableSh;
        }
    }
}
