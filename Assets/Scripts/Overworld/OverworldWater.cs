namespace GarMonkz.Overworld
{
    using System.Collections;
    using GarMonkz.Mining;
    using GarMonkz.Survival;
    using UnityEngine;

    /// <summary>
    /// Ocean trigger far below the Overworld Pillar. If the local player falls in, it plays a splash, fades the view
    /// to deep blue and puts them back on the pillar's plaza unharmed. Only covers the overworld region, so cave
    /// deaths keep using PlayerHealth's Hub respawn.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class OverworldWater : MonoBehaviour
    {
        [SerializeField] private Transform respawnPoint;
        [SerializeField] private float surfaceY = 30f;
        [Tooltip("Fallback: rescue if the body is below the surface but above this height (and inside the region).")]
        [SerializeField] private float regionBottomY = 15f;
        [SerializeField] private float regionRadius = 320f;
        [SerializeField] private ParticleSystem splash;
        [SerializeField] private float respawnDelay = 0.45f;
        [SerializeField] private Color fadeColor = new Color(0.04f, 0.18f, 0.32f);

        private static AudioClip splashClip;
        private bool rescuing;
        private EventAnnouncerRef announcer;

        public int Rescues { get; private set; }

        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        private void OnTriggerEnter(Collider other)
        {
            if (LocalPlayerUtil.IsLocalPlayer(other)) StartRescue(other.transform.position);
        }

        private void Update()
        {
            var p = GorillaLocomotion.Player.Instance;
            if (p == null || rescuing) return;
            var pos = p.transform.position;
            var flat = new Vector2(pos.x - transform.position.x, pos.z - transform.position.z);
            if (pos.y < surfaceY - 0.5f && pos.y > regionBottomY && flat.magnitude < regionRadius) StartRescue(pos);
        }

        private void StartRescue(Vector3 at)
        {
            if (rescuing || respawnPoint == null || PlayerHealth.Local == null || PlayerHealth.Local.IsDead) return;
            StartCoroutine(Rescue(at));
        }

        private IEnumerator Rescue(Vector3 at)
        {
            rescuing = true;
            Rescues++;
            var surface = new Vector3(at.x, surfaceY, at.z);
            if (splash != null) { splash.transform.position = surface; splash.Play(true); }
            if (splashClip == null) splashClip = MakeSplash();
            AudioSource.PlayClipAtPoint(splashClip, surface, 1f);
            MiningFeedback.HapticBoth(0.8f, 0.2f);
            var flash = DamageFlashRef.Get();
            if (flash != null) flash.Flash(fadeColor, 0.85f, respawnDelay + 0.3f);

            yield return new WaitForSeconds(respawnDelay);

            if (PlayerHealth.Local != null) PlayerHealth.Local.TeleportTo(respawnPoint.position);
            if (flash != null) flash.Flash(fadeColor, 1f, 1.1f);
            MiningFeedback.Play(MiningSound.Whoosh, respawnPoint.position, 0.6f);
            announcer.Show("Splash! Back to the top of the Pillar", new Color(0.45f, 0.85f, 1f), 2.5f);
            yield return new WaitForSeconds(0.5f);
            rescuing = false;
        }

        /// <summary>Short filtered-noise splash with a falling envelope.</summary>
        private static AudioClip MakeSplash()
        {
            const int rate = 22050; int n = (int)(rate * 0.9f);
            var data = new float[n];
            var rng = new System.Random(7);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float cutoff = Mathf.Lerp(0.55f, 0.08f, t);
                lp += (noise - lp) * cutoff;
                float env = Mathf.Min(1f, t * 40f) * Mathf.Pow(1f - t, 2.2f);
                data[i] = lp * env * 0.9f;
            }
            var clip = AudioClip.Create("Water Splash", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
