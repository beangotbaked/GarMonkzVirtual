namespace GarMonkz.Wildlife
{
    using GarMonkz.Overworld;
    using GarMonkz.Shop;
    using UnityEngine;

    /// <summary>
    /// Layered, fully procedural soundscape that follows the local player:
    /// - Overworld Sky-Pillar: soft breeze, distant ocean waves below the pillar, occasional calm bird calls around you,
    ///   and drifting golden pollen motes in the sunlight (the Cosmetics Outpost gets the breeze + birds, no ocean).
    /// - Caves, deeper = darker + cooler: a hollow room tone that drops in pitch and gets more muffled with depth;
    ///   Zone 1 water drips, Zones 2-3 crystalline wind hum, Zone 4 volcanic rumble + crackles, Zones 5-6 void
    ///   resonance + whispers. The Hub / Workshop stay quiet.
    /// Every layer smoothly cross-fades to its target when you change zone. One-shots play as 3D sounds at random
    /// spots around you (so the cave reverb zones colour them too).
    /// </summary>
    public class ProceduralAmbienceManager : MonoBehaviour
    {
        public enum Place { None, Overworld, Outpost, Hub, Zone1, Zone2, Zone3, Zone4, Zone5, Zone6 }

        [SerializeField, Range(0f, 1f)] private float masterVolume = 0.8f;
        [SerializeField] private float fadeSeconds = 2.5f;
        [SerializeField] private ParticleSystem pollen;

        private AudioSource wind, ocean, caveTone, crystal, rumble, voidDrone;
        private AudioLowPassFilter caveFilter;
        private AudioSource[] shots;
        private int nextShot;
        private float nextBird, nextDrip, nextCrackle, nextWhisper;
        private AudioClip[] chirps, drips, crackles, whispers;
        private OverworldAtmosphere atm;

        public Place Current { get; private set; }
        /// <summary>Overall ambience level (the Music / Ambience slider).</summary>
        public float MasterVolume { get => masterVolume; set => masterVolume = Mathf.Clamp01(value); }
        public float Volume(string layer)
        {
            switch (layer)
            {
                case "wind": return wind.volume; case "ocean": return ocean.volume; case "cave": return caveTone.volume;
                case "crystal": return crystal.volume; case "rumble": return rumble.volume; case "void": return voidDrone.volume;
            }
            return 0f;
        }
        public int OneShotsPlayed { get; private set; }
        public string LastOneShot { get; private set; } = "";

        private void Awake()
        {
            wind = Bed("Wind Bed", ProceduralSounds.Wind());
            ocean = Bed("Ocean Bed", ProceduralSounds.Ocean());
            caveTone = Bed("Cave Tone Bed", ProceduralSounds.CaveTone());
            caveFilter = caveTone.gameObject.AddComponent<AudioLowPassFilter>(); caveFilter.cutoffFrequency = 5000f;
            crystal = Bed("Crystal Hum Bed", ProceduralSounds.CrystalHum());
            rumble = Bed("Volcanic Rumble Bed", ProceduralSounds.Rumble());
            voidDrone = Bed("Void Resonance Bed", ProceduralSounds.VoidDrone());
            shots = new AudioSource[8];
            for (int i = 0; i < shots.Length; i++)
            {
                var g = new GameObject("One-Shot " + i); g.transform.SetParent(transform, false);
                var a = g.AddComponent<AudioSource>(); a.playOnAwake = false; a.spatialBlend = 1f; a.rolloffMode = AudioRolloffMode.Linear;
                a.minDistance = 2f; a.maxDistance = 32f; a.dopplerLevel = 0f; a.bypassReverbZones = false; shots[i] = a;
            }
            chirps = new AudioClip[6]; for (int i = 0; i < chirps.Length; i++) chirps[i] = ProceduralSounds.Chirp(i);
            drips = new AudioClip[5]; for (int i = 0; i < drips.Length; i++) drips[i] = ProceduralSounds.Drip(i);
            crackles = new AudioClip[4]; for (int i = 0; i < crackles.Length; i++) crackles[i] = ProceduralSounds.Crackle(i);
            whispers = new AudioClip[4]; for (int i = 0; i < whispers.Length; i++) whispers[i] = ProceduralSounds.Whisper(i);
        }

        private AudioSource Bed(string name, AudioClip clip)
        {
            var g = new GameObject(name); g.transform.SetParent(transform, false);
            var a = g.AddComponent<AudioSource>(); a.clip = clip; a.loop = true; a.volume = 0f; a.spatialBlend = 0f;
            a.playOnAwake = false; a.bypassReverbZones = false; a.priority = 64;
            a.time = Random.Range(0f, clip.length * 0.9f); a.Play();
            return a;
        }

        public Place Locate()
        {
            var p = GorillaLocomotion.Player.Instance; if (p == null) return Place.None;
            var head = p.headCollider.transform.position;
            if (atm == null) atm = FindFirstObjectByType<OverworldAtmosphere>();
            if (atm != null && atm.InOverworld) return head.x > 0f ? Place.Outpost : Place.Overworld;
            var hl = HeadlampController.Instance;
            if (hl == null || hl.CurrentZoneIndex < 0) return Place.None;
            var n = hl.CurrentZoneName;
            if (n.StartsWith("Zone ") && n.Length > 5 && char.IsDigit(n[5])) return (Place)((int)Place.Zone1 + (n[5] - '1'));
            return Place.Hub;
        }

        private void Update()
        {
            var was = Current;
            Current = Locate();
            if (Current != was)
            { // new place: its one-shots start within a couple of seconds
                float n0 = Time.time;
                nextBird = n0 + Random.Range(0.5f, 2.5f); nextDrip = n0 + Random.Range(0.3f, 1.5f);
                nextCrackle = n0 + Random.Range(0.3f, 1.2f); nextWhisper = n0 + Random.Range(1.5f, 4f);
            }
            float depth = Current >= Place.Zone1 ? (Current - Place.Zone1) / 5f : 0f; // 0 (Zone 1) .. 1 (Zone 6)
            bool cave = Current >= Place.Zone1;
            float k = Time.deltaTime / Mathf.Max(0.1f, fadeSeconds);
            Fade(wind, Current == Place.Overworld ? 0.32f : Current == Place.Outpost ? 0.28f : 0f, k);
            Fade(ocean, Current == Place.Overworld ? 0.3f : 0f, k);
            Fade(caveTone, cave ? Mathf.Lerp(0.12f, 0.24f, depth) : Current == Place.Hub ? 0.03f : 0f, k);
            Fade(crystal, Current == Place.Zone2 ? 0.16f : Current == Place.Zone3 ? 0.24f : 0f, k);
            Fade(rumble, Current == Place.Zone4 ? 0.42f : Current == Place.Zone6 ? 0.12f : Current == Place.Zone5 ? 0.05f : 0f, k);
            Fade(voidDrone, Current == Place.Zone5 ? 0.3f : Current == Place.Zone6 ? 0.42f : 0f, k);
            // deeper = lower + more muffled ("cooler") room tone
            caveTone.pitch = Mathf.MoveTowards(caveTone.pitch, cave ? Mathf.Lerp(1f, 0.68f, depth) : 1f, Time.deltaTime * 0.2f);
            caveFilter.cutoffFrequency = Mathf.MoveTowards(caveFilter.cutoffFrequency, cave ? Mathf.Lerp(4200f, 1100f, depth) : 5000f, Time.deltaTime * 1500f);

            float now = Time.time;
            switch (Current)
            {
                case Place.Overworld: case Place.Outpost:
                    if (now > nextBird) { nextBird = now + Random.Range(3.5f, 9f); Shot(chirps[Random.Range(0, chirps.Length)], Random.Range(8f, 22f), Random.Range(2f, 9f), 0.32f, Random.Range(0.9f, 1.15f), "bird"); }
                    break;
                case Place.Zone1:
                    if (now > nextDrip) { nextDrip = now + Random.Range(1.2f, 3.5f); Shot(drips[Random.Range(0, drips.Length)], Random.Range(3f, 12f), Random.Range(-1f, 4f), 0.45f, Random.Range(0.85f, 1.15f), "drip"); }
                    break;
                case Place.Zone2: case Place.Zone3:
                    if (now > nextDrip) { nextDrip = now + Random.Range(3.5f, 8f); Shot(drips[Random.Range(0, drips.Length)], Random.Range(4f, 14f), Random.Range(0f, 6f), 0.3f, Random.Range(0.7f, 0.95f), "drip"); }
                    break;
                case Place.Zone4:
                    if (now > nextCrackle) { nextCrackle = now + Random.Range(0.8f, 2.6f); Shot(crackles[Random.Range(0, crackles.Length)], Random.Range(3f, 14f), Random.Range(-4f, 1f), 0.5f, Random.Range(0.8f, 1.2f), "crackle"); }
                    break;
                case Place.Zone5: case Place.Zone6:
                    if (now > nextWhisper) { nextWhisper = now + Random.Range(Current == Place.Zone6 ? 6f : 8f, Current == Place.Zone6 ? 12f : 16f); Shot(whispers[Random.Range(0, whispers.Length)], Random.Range(5f, 15f), Random.Range(-2f, 5f), 0.28f, Random.Range(0.7f, 0.95f), "whisper"); }
                    if (now > nextDrip) { nextDrip = now + Random.Range(5f, 10f); Shot(drips[Random.Range(0, drips.Length)], Random.Range(6f, 16f), Random.Range(0f, 8f), 0.22f, Random.Range(0.55f, 0.7f), "drip"); }
                    break;
            }

            if (pollen != null)
            {
                bool outdoors = Current == Place.Overworld || Current == Place.Outpost;
                var em = pollen.emission; em.enabled = outdoors;
                var p = GorillaLocomotion.Player.Instance;
                if (outdoors && p != null) pollen.transform.position = p.headCollider.transform.position;
            }
        }

        private void Fade(AudioSource a, float target, float k) => a.volume = Mathf.MoveTowards(a.volume, target * masterVolume, k * Mathf.Max(0.05f, Mathf.Abs(target * masterVolume - a.volume) + 0.05f) * 2f);

        private void Shot(AudioClip clip, float dist, float up, float volume, float pitch, string kind)
        {
            var p = GorillaLocomotion.Player.Instance; if (p == null) return;
            var a = shots[nextShot]; nextShot = (nextShot + 1) % shots.Length;
            var dir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
            a.transform.position = p.headCollider.transform.position + dir * dist + Vector3.up * up;
            a.pitch = pitch; a.volume = volume * masterVolume; a.clip = clip; a.Play();
            OneShotsPlayed++; LastOneShot = kind;
        }
    }
}
