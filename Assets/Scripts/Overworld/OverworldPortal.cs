namespace GarMonkz.Overworld
{
    using GarMonkz.Mining;
    using GarMonkz.Survival;
    using UnityEngine;

    /// <summary>
    /// Stone-and-crystal portal archway. An active portal teleports the local Gorilla rig to <see cref="destination"/>
    /// (with a colour flash, whoosh and haptics) when any part of the rig touches its trigger. A locked portal only
    /// buzzes, throws sparks and shows a "sealed" banner. Also spins the swirl layers, bobs the floating sign and plays
    /// a generated looping hum, so no audio assets are needed.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class OverworldPortal : MonoBehaviour
    {
        [SerializeField] private bool locked;
        [SerializeField] private Transform destination;
        [SerializeField] private string destinationName = "THE MINES";
        [SerializeField] private Color flashColor = new Color(0.3f, 0.95f, 1f);

        [Header("Visuals")]
        [SerializeField] private Transform[] swirlLayers;
        [SerializeField] private float swirlSpeed = 90f;
        [SerializeField] private Transform floatingSign;
        [SerializeField] private float signBobHeight = 0.08f;
        [SerializeField] private ParticleSystem lockedSparks;
        [SerializeField] private AudioSource humSource;

        // shared so arriving through one portal never instantly re-triggers the portal at the other end
        private static float globalCooldownUntil;
        private static AudioClip humClip;
        private static EventAnnouncerRef announcer;

        private float nextBuzz;
        private Vector3 signRest;

        public bool Locked => locked;
        public Transform Destination => destination;

        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        private void Awake()
        {
            if (floatingSign != null) signRest = floatingSign.localPosition;
            if (humSource != null && !locked)
            {
                if (humClip == null) humClip = MakeHum();
                humSource.clip = humClip;
                humSource.loop = true;
                if (!humSource.isPlaying) humSource.Play();
            }
        }

        private void Update()
        {
            if (swirlLayers != null)
            {
                for (int i = 0; i < swirlLayers.Length; i++)
                {
                    if (swirlLayers[i] == null) continue;
                    float dir = (i % 2 == 0) ? 1f : -1.35f;
                    swirlLayers[i].Rotate(0f, swirlSpeed * dir * Time.deltaTime, 0f, Space.Self);
                }
            }

            if (floatingSign != null)
                floatingSign.localPosition = signRest + Vector3.up * (Mathf.Sin(Time.time * 1.6f + transform.position.x) * signBobHeight);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!LocalPlayerUtil.IsLocalPlayer(other)) return;
            if (locked) { Buzz(other.ClosestPoint(transform.position)); return; }
            Teleport();
        }

        private void Buzz(Vector3 at)
        {
            if (Time.time < nextBuzz) return;
            nextBuzz = Time.time + 0.6f;
            if (lockedSparks != null) { lockedSparks.transform.position = at; lockedSparks.Play(true); }
            MiningFeedback.Play(MiningSound.Deny, at, 0.85f);
            MiningFeedback.Play(MiningSound.Crack, at, 0.45f, 1.6f);
            MiningFeedback.HapticBoth(0.7f, 0.12f);
            announcer.Show("??? - This portal is sealed\n<size=65%>A world yet to be discovered</size>", new Color(0.75f, 0.45f, 1f), 2.5f);
        }

        public void Teleport()
        {
            if (locked || destination == null || Time.time < globalCooldownUntil) return;
            if (CaveZipline.ActiveRide != null) return;
            var health = PlayerHealth.Local;
            if (health == null || health.IsDead) return;

            globalCooldownUntil = Time.time + 1.5f;
            foreach (var hand in new[] { GorillaLocomotion.Player.Instance.leftHandFollower, GorillaLocomotion.Player.Instance.rightHandFollower })
            {
                var h = hand != null ? hand.GetComponent<GorillaHand>() : null;
                if (h != null) h.ReleaseHeld();
            }

            health.TeleportTo(destination.position);
            var flash = DamageFlashRef.Get();
            if (flash != null) flash.Flash(flashColor, 1f, 0.9f);
            MiningFeedback.Play(MiningSound.Whoosh, destination.position, 0.85f);
            MiningFeedback.Play(MiningSound.Chime, destination.position, 0.5f);
            MiningFeedback.HapticBoth(0.6f, 0.25f);
            announcer.Show(destinationName, flashColor, 2.5f);
        }

        /// <summary>Low layered hum with a slow wobble (seamless 2 s loop).</summary>
        private static AudioClip MakeHum()
        {
            const int rate = 22050; const float len = 2f;
            int n = (int)(rate * len);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float wob = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 1f * t);
                data[i] = wob * (0.32f * Mathf.Sin(2f * Mathf.PI * 110f * t)
                               + 0.18f * Mathf.Sin(2f * Mathf.PI * 165f * t)
                               + 0.08f * Mathf.Sin(2f * Mathf.PI * 220.5f * t));
            }
            var clip = AudioClip.Create("Portal Hum", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }

    /// <summary>Lazy lookups shared by the overworld scripts.</summary>
    internal static class DamageFlashRef
    {
        private static DamageFlash cached;
        public static DamageFlash Get()
        {
            if (cached == null) cached = Object.FindFirstObjectByType<DamageFlash>();
            return cached;
        }
    }

    internal struct EventAnnouncerRef
    {
        private static GarMonkz.Events.EventAnnouncer cached;
        public void Show(string msg, Color c, float seconds)
        {
            if (cached == null) cached = Object.FindFirstObjectByType<GarMonkz.Events.EventAnnouncer>();
            if (cached != null) cached.Show(msg, c, seconds);
        }
    }
}
