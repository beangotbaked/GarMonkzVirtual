namespace GarMonkz.Shop
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using GarMonkz.Survival;
    using UnityEngine;
    using UnityEngine.InputSystem;

    /// <summary>
    /// Throwable mining dynamite. Grabbing a stick keeps it SAFE — the fuse stays unlit indefinitely. To ignite it,
    /// the carrying player must pull the <b>trigger</b> button on whichever hand (left or right) is holding it; that
    /// kicks off the spark VFX, the sizzling fuse audio and the countdown. When the countdown runs out it explodes:
    /// big fire/shockwave burst, controller haptics + a short screen flash for nearby players, heavy mining damage
    /// to every OreNode in range (they drop their chunks) and a push on loose objects. It doesn't damage tier
    /// barriers (those still need the right pickaxe) or the player.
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

        [Header("Ignition")]
        [Tooltip("Analog threshold on the held hand's trigger axis that counts as 'pressed'.")]
        [SerializeField, Range(0.05f, 0.95f)] private float triggerPressThreshold = 0.6f;

        private readonly Collider[] overlap = new Collider[64];
        private bool exploded;

        // Input: one action per hand, only enabled while this stick is held in that hand, so a trigger pull on an
        // empty hand never lights anything and tabbing out of focus never leaves an action running.
        private InputAction leftTrigger;
        private InputAction rightTrigger;

        public bool IsLit { get; private set; }
        public float FuseRemaining { get; private set; }
        public float Radius => radius;
        public int MiningDamage => miningDamage;

        /// <summary>Test / scripting hook: overrides the trigger axis value on the held hand (null = real controller).</summary>
        public static float? SimTriggerOverride;

        /// <summary>Raised with the number of OreNodes hit, just before the dynamite is destroyed.</summary>
        public static event System.Action<Dynamite, int> Exploded;

        public override bool CanGrab => base.CanGrab && !exploded;

        protected override void Awake()
        {
            base.Awake();
            leftTrigger = new InputAction("Dynamite Left Trigger", InputActionType.Value, expectedControlType: "Axis");
            leftTrigger.AddBinding("<XRController>{LeftHand}/trigger");
            rightTrigger = new InputAction("Dynamite Right Trigger", InputActionType.Value, expectedControlType: "Axis");
            rightTrigger.AddBinding("<XRController>{RightHand}/trigger");
        }

        private void OnDestroy()
        {
            leftTrigger?.Dispose();
            rightTrigger?.Dispose();
        }

        private void OnDisable()
        {
            leftTrigger?.Disable();
            rightTrigger?.Disable();
        }

        /// <summary>Grabbing a stick never lights the fuse on its own — the player must press the trigger first.</summary>
        protected override void OnGrabbed(GorillaHand hand)
        {
            // Only enable the action that matches the hand actually holding the stick, so pulling the OTHER hand's
            // trigger (say, to fire a different tool) can never accidentally ignite this one.
            if (hand == null) return;
            if (hand.IsRightHand) { rightTrigger?.Enable(); leftTrigger?.Disable(); }
            else                   { leftTrigger?.Enable();  rightTrigger?.Disable(); }
        }

        protected override void OnReleased()
        {
            // Dropping / throwing an unlit stick disarms the trigger listeners; a lit stick keeps burning in flight.
            leftTrigger?.Disable();
            rightTrigger?.Disable();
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
            // Short haptic kick on the holding hand so the player feels the fuse catch.
            if (Holder != null) Holder.Pulse(0.5f, 0.08f);
        }

        /// <summary>Reads the trigger axis on the hand currently holding the stick (0 when nobody's holding it).</summary>
        private float HeldHandTrigger()
        {
            if (SimTriggerOverride.HasValue) return SimTriggerOverride.Value;
            if (Holder == null) return 0f;
            var action = Holder.IsRightHand ? rightTrigger : leftTrigger;
            if (action == null || !action.enabled) return 0f;
            return action.ReadValue<float>();
        }

        private void Update()
        {
            // Trigger-to-ignite only when the stick is actually in a player's hand; released dynamite can't be lit
            // by a stray trigger pull in mid-air.
            if (!IsLit && !exploded && Holder != null)
            {
                if (HeldHandTrigger() >= triggerPressThreshold) LightFuse();
            }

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
