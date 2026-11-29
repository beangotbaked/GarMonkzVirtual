namespace GarMonkz.Shop
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using GarMonkz.Survival;
    using UnityEngine;

    /// <summary>
    /// Throwable mining dynamite. Grabbing it (or calling LightFuse, e.g. from the other hand) starts a sizzling fuse;
    /// when it runs out it explodes: big fire/shockwave burst, controller haptics + a short screen flash for nearby
    /// players, heavy mining damage to every OreNode in range (they drop their chunks) and a push on loose objects.
    /// It doesn't damage tier barriers (those still need the right pickaxe) or the player.
    /// </summary>
    public class Dynamite : HandGrabbable
    {
        [SerializeField] private float fuseSeconds = 3f;
        [SerializeField] private float radius = 3f;
        [SerializeField] private int miningDamage = 30;
        [SerializeField] private float pushForce = 6f;
        [SerializeField] private float hapticRange = 7f;

        [Header("Parts")]
        [SerializeField] private ExplosionEffect explosionPrefab;
        [SerializeField] private ParticleSystem fuseSparks;
        [SerializeField] private Light fuseLight;
        [SerializeField] private AudioSource fuseAudio;

        private readonly Collider[] overlap = new Collider[64];
        private bool exploded;

        public bool IsLit { get; private set; }
        public float FuseRemaining { get; private set; }
        public float Radius => radius;
        public int MiningDamage => miningDamage;

        /// <summary>Raised with the number of OreNodes hit, just before the dynamite is destroyed.</summary>
        public static event System.Action<Dynamite, int> Exploded;

        public override bool CanGrab => base.CanGrab && !exploded;

        protected override void OnGrabbed(GorillaHand hand) => LightFuse();

        // Touching a held stick with the *other* hand also lights it.
        private void OnTriggerEnter(Collider other)
        {
            var hand = other.GetComponentInParent<GorillaHand>();
            if (hand != null && IsHeld && hand != Holder) LightFuse();
        }

        public void LightFuse()
        {
            if (IsLit || exploded) return;
            IsLit = true;
            FuseRemaining = fuseSeconds;
            if (fuseSparks != null) fuseSparks.Play();
            if (fuseLight != null) fuseLight.enabled = true;
            if (fuseAudio != null)
            {
                fuseAudio.clip = MiningFeedback.GetClip(MiningSound.Sizzle);
                fuseAudio.loop = true;
                fuseAudio.Play();
            }
        }

        private void Update()
        {
            if (!IsLit || exploded) return;
            FuseRemaining -= Time.deltaTime;
            if (fuseLight != null) fuseLight.intensity = 1.2f + Random.Range(-0.5f, 0.5f) + (fuseSeconds - FuseRemaining);
            if (fuseAudio != null) fuseAudio.pitch = 1f + (1f - FuseRemaining / fuseSeconds) * 0.6f;
            if (FuseRemaining <= 0f) Explode();
        }

        public void Explode()
        {
            if (exploded) return;
            exploded = true;
            var center = transform.position;
            Detach();

            // Heavy mining damage to every ore node in range (each node once).
            var nodes = new HashSet<OreNode>();
            int n = Physics.OverlapSphereNonAlloc(center, radius, overlap, Physics.AllLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var node = overlap[i].GetComponentInParent<OreNode>();
                if (node != null) nodes.Add(node);
            }
            int hit = 0;
            foreach (var node in nodes) if (node.TakeHit(miningDamage)) hit++;

            // Shove loose chunks/items.
            for (int i = 0; i < n; i++)
            {
                var rb = overlap[i].attachedRigidbody;
                if (rb != null && !rb.isKinematic && rb != body && rb.GetComponent<GorillaLocomotion.Player>() == null)
                    rb.AddExplosionForce(pushForce, center, radius, 0.4f, ForceMode.Impulse);
            }

            if (explosionPrefab != null)
            {
                var fx = Instantiate(explosionPrefab, center, Quaternion.identity);
                fx.SetRadius(radius);
            }
            MiningFeedback.Play(MiningSound.Explosion, center, 1f);

            // Controller rumble + a brief warm screen flash (no camera shake: moving the VR camera causes motion sickness).
            var player = GorillaLocomotion.Player.Instance;
            if (player != null)
            {
                float d = Vector3.Distance(player.headCollider.transform.position, center);
                if (d < hapticRange)
                {
                    float k = 1f - d / hapticRange;
                    MiningFeedback.HapticBoth(Mathf.Lerp(0.3f, 1f, k), Mathf.Lerp(0.15f, 0.45f, k));
                    var flash = FindFirstObjectByType<DamageFlash>();
                    if (flash != null) flash.Flash(new Color(1f, 0.6f, 0.2f), 0.35f * k, 0.4f);
                }
            }

            Exploded?.Invoke(this, hit);
            Destroy(gameObject);
        }
    }
}
