namespace GarMonkz.Shop
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using GarMonkz.Survival;
    using UnityEngine;

    /// <summary>
    /// Throwable Crystal Lantern (Tech Shop consumable). Grab it from the chute and toss it - down a dark shaft, across a
    /// chasm - and when it hits rock it sticks there and flares to a bright coloured light, then briefly makes nearby
    /// hazards and ore nodes glow through the rock. It stays lit for <see cref="litSeconds"/> after the first throw
    /// (flickering at the end), then crumbles. It can be grabbed again and re-thrown while lit. At most
    /// <see cref="maxLit"/> lanterns burn at once: the oldest fades out early.
    /// </summary>
    public class CrystalLantern : HandGrabbable
    {
        [SerializeField] private Light glow;
        [SerializeField] private Renderer[] crystalRenderers;
        [SerializeField] private Color[] palette =
        {
            new Color(0.3f, 0.95f, 1f), new Color(1f, 0.7f, 0.25f), new Color(0.75f, 0.35f, 1f), new Color(0.35f, 1f, 0.45f),
        };

        [Header("Light")]
        [SerializeField] private float idleRange = 1.4f, idleIntensity = 0.6f;
        [SerializeField] private float heldRange = 3f, heldIntensity = 1.2f;
        [SerializeField] private float stuckRange = 9f, stuckIntensity = 2.4f;
        [SerializeField] private float litSeconds = 240f;
        [SerializeField] private int maxLit = 8;

        [Header("Reveal")]
        [SerializeField] private float revealRadius = 9f;
        [SerializeField] private float revealSeconds = 6f;
        [Tooltip("See-through-rock highlight material (the Hazard Scanner's GlowShell).")]
        [SerializeField] private Material highlightMaterial;

        private static readonly List<CrystalLantern> lit = new List<CrystalLantern>();
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private Color color;
        private bool thrown, stuck, crumbling;
        private float litUntil;
        private float flare;
        private MaterialPropertyBlock block;

        public bool IsThrown => thrown;
        public bool IsStuck => stuck;
        public Color GlowColor => color;
        public float LightRange => glow != null ? glow.range : 0f;
        public int Reveals { get; private set; }
        public static int LitCount => lit.Count;

        protected override void Awake()
        {
            base.Awake();
            block = new MaterialPropertyBlock();
            color = palette.Length > 0 ? palette[Random.Range(0, palette.Length)] : Color.cyan;
            if (glow != null) { glow.color = color; glow.shadows = LightShadows.None; }
            ApplyColor(1f);
        }

        private void OnDestroy() => lit.Remove(this);

        protected override void OnGrabbed(GorillaHand hand)
        {
            stuck = false;
            MiningFeedback.Play(MiningSound.Click, transform.position, 0.4f, 1.4f);
            hand.Pulse(0.2f, 0.04f);
        }

        protected override void OnReleased()
        {
            if (thrown) return;
            thrown = true;
            litUntil = Time.time + litSeconds;
            lit.Add(this);
            while (lit.Count > maxLit) { var oldest = lit[0]; lit.RemoveAt(0); if (oldest != null) oldest.FadeOutSoon(); }
        }

        private void FadeOutSoon() => litUntil = Mathf.Min(litUntil, Time.time + 3f);

        private void OnCollisionEnter(Collision c)
        {
            if (!thrown || IsHeld || stuck || crumbling) return;
            var other = c.collider;
            if (other.isTrigger || other.attachedRigidbody != null && !other.attachedRigidbody.isKinematic) return; // only sticks to static rock
            if (other.gameObject.layer != 0) return;                                                               // walkable / climbable rock only
            if (LocalPlayerUtil.IsLocalPlayer(other)) return;
            var contact = c.GetContact(0);
            Stick(contact.point, contact.normal);
        }

        private void Stick(Vector3 point, Vector3 normal)
        {
            stuck = true;
            body.isKinematic = true;
            transform.SetPositionAndRotation(point + normal * 0.05f, Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            flare = 1f;
            MiningFeedback.Play(MiningSound.Clunk, point, 0.6f, 1.5f);
            MiningFeedback.Play(MiningSound.Chime, point, 0.55f, 1.2f);
            CaveGlowFX.Burst(point + normal * 0.08f, color, 18, 0f);
            Reveal();
        }

        /// <summary>Makes nearby hazards and ore nodes glow through rock for a few seconds, in the lantern's colour.</summary>
        private void Reveal()
        {
            if (highlightMaterial == null) return;
            var origin = transform.position;
            var c = color * 1.8f;
            var renderers = new List<Renderer>();
            void Mark(Component target)
            {
                float d = Vector3.Distance(origin, target.transform.position);
                if (d > revealRadius) return;
                renderers.Clear();
                foreach (var r in target.GetComponentsInChildren<MeshRenderer>()) renderers.Add(r);
                if (renderers.Count == 0) return;
                HighlightGlow.Highlight(renderers, highlightMaterial, c, revealSeconds, d / 25f);
                Reveals++;
            }
            foreach (var h in FindObjectsByType<FallingDripstone>(FindObjectsSortMode.None)) Mark(h);
            foreach (var h in FindObjectsByType<PeriodicHazard>(FindObjectsSortMode.None)) Mark(h);
            foreach (var n in FindObjectsByType<OreNode>(FindObjectsSortMode.None)) if (!n.IsBroken) Mark(n);
        }

        private void Update()
        {
            flare = Mathf.MoveTowards(flare, 0f, Time.deltaTime * 0.8f);
            float life = 1f;
            if (thrown)
            {
                float left = litUntil - Time.time;
                if (left < 10f) life = Mathf.Clamp01(left / 10f) * (0.75f + 0.25f * Mathf.PerlinNoise(Time.time * 12f, 0f)); // dying flicker
                if (left <= 0f && !crumbling) { Crumble(); return; }
            }

            if (glow != null)
            {
                float range = stuck ? stuckRange : IsHeld || thrown ? heldRange : idleRange;
                float intensity = stuck ? stuckIntensity : IsHeld || thrown ? heldIntensity : idleIntensity;
                glow.range = Mathf.Lerp(glow.range, range * (1f + flare * 0.4f), Time.deltaTime * 6f);
                glow.intensity = intensity * life * (1f + flare * 1.5f);
                glow.enabled = life > 0.02f;
            }
            ApplyColor(life * (1f + flare));
        }

        private void ApplyColor(float strength)
        {
            if (crystalRenderers == null) return;
            foreach (var r in crystalRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor(BaseColorId, Color.Lerp(color, Color.white, 0.25f));
                block.SetColor(EmissionId, color * (0.4f + 2.2f * strength));
                r.SetPropertyBlock(block);
            }
        }

        private void Crumble()
        {
            crumbling = true;
            lit.Remove(this);
            CaveGlowFX.Burst(transform.position, color * 0.6f, 14, 0f);
            MiningFeedback.Play(MiningSound.Crack, transform.position, 0.4f, 1.3f);
            Stow();
        }
    }
}
