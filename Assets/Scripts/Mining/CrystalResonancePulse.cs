namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using GarMonkz.Events;
    using UnityEngine;

    /// <summary>
    /// Cave Echo / Crystal Resonance pulse. Lives on the resonance button strapped to the left wrist: tap it with the
    /// right fingertip - or slam the pickaxe head into bare cave rock (see PickaxeMiner) - to send out an expanding
    /// glowing wireframe sonar sphere. Every valuable crystal node the wave passes lights up (through walls) for a
    /// few seconds, and an echoing crystal chime rings out from the pulse origin. 6-second cooldown; the button's
    /// ring shows charge (dim red while recharging, bright cyan when ready).
    /// </summary>
    public class CrystalResonancePulse : MonoBehaviour
    {
        [Header("Look")]
        [Tooltip("GlowShell material with a grid (lat/long wireframe), ZTest LEqual, Cull Off.")]
        [SerializeField] private Material waveMaterial;
        [Tooltip("GlowShell material with ZTest Always (crystal highlights show through rock).")]
        [SerializeField] private Material highlightMaterial;
        [SerializeField] private Color waveColor = new Color(0.45f, 0.85f, 1f);
        [SerializeField] private Renderer readyRing;

        [Header("Pulse")]
        [SerializeField] private float cooldown = 6f;
        [SerializeField] private float radius = 24f;
        [SerializeField] private float waveSpeed = 15f;
        [SerializeField] private float highlightSeconds = 3.5f;
        [Tooltip("Crystals worth at least this much (raw sell price) light up. Plain ore doesn't.")]
        [SerializeField] private int minValue = 15;

        public static CrystalResonancePulse Instance { get; private set; }

        private Mesh sphereMesh;
        private Transform ownHand;
        private float lastPulse = float.NegativeInfinity;
        private readonly List<(Vector3 origin, float start)> waves = new List<(Vector3, float)>();
        private MaterialPropertyBlock block;
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        public bool IsReady => Time.time - lastPulse >= cooldown;
        public float Charge01 => Mathf.Clamp01((Time.time - lastPulse) / cooldown);
        public int Pulses { get; private set; }
        public int LastHighlighted { get; private set; }

        private void Awake()
        {
            Instance = this;
            block = new MaterialPropertyBlock();
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphereMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
            var player = FindFirstObjectByType<GorillaLocomotion.Player>();
            ownHand = player != null ? player.leftHandFollower : null;
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        // Wrist button: the OTHER hand's fingertip taps it.
        private void OnTriggerEnter(Collider other)
        {
            var tip = other.GetComponent<GarMonkz.Shop.PokeTip>();
            if (tip == null || tip.Hand == null || (ownHand != null && tip.Hand.transform == ownHand)) return;
            if (TryPulse(transform.position)) tip.Pulse(0.4f, 0.08f);
            else { tip.Pulse(0.1f, 0.04f); MiningFeedback.Play(MiningSound.Deny, transform.position, 0.3f); }
        }

        /// <summary>Called by PickaxeMiner when the pickaxe is slammed into bare rock.</summary>
        public static void TrySlam(Vector3 point, bool rightHand)
        {
            if (Instance != null && Instance.TryPulse(point)) MiningFeedback.Haptic(rightHand, 0.9f, 0.15f);
        }

        /// <summary>Sends a pulse from a point if off cooldown. Returns true if it fired.</summary>
        public bool TryPulse(Vector3 origin)
        {
            if (!IsReady) return false;
            lastPulse = Time.time;
            Pulses++;
            waves.Add((origin, Time.time));
            MiningFeedback.Play(MiningSound.Echo, origin, 1f);
            MiningFeedback.HapticBoth(0.35f, 0.12f);
            LastHighlighted = HighlightCrystals(origin);
            return true;
        }

        private int HighlightCrystals(Vector3 origin)
        {
            int n = 0;
            var econ = PlayerEconomyManager.Instance;
            foreach (var node in FindObjectsByType<OreNode>(FindObjectsSortMode.None))
            {
                if (node.IsBroken) continue;
                var type = node.DropType;
                int value = econ != null ? econ.PriceOf(type) : (int)type * 20;
                if (value < minValue) continue;
                float d = Vector3.Distance(origin, node.transform.position);
                if (d > radius) continue;
                HighlightGlow.Highlight(node.GetComponentsInChildren<Renderer>(), highlightMaterial, CrystalColor(type) * 1.6f, highlightSeconds, d / waveSpeed);
                n++;
            }
            foreach (var ev in FindObjectsByType<EventCrystalNode>(FindObjectsSortMode.None))
            {
                if (!ev.IsVisible) continue;
                float d = Vector3.Distance(origin, ev.transform.position);
                if (d > radius * 1.5f) continue; // event crystals ring out further
                HighlightGlow.Highlight(ev.GetComponentsInChildren<Renderer>(), highlightMaterial, new Color(1f, 0.85f, 0.4f) * 1.6f, highlightSeconds, d / waveSpeed);
                n++;
            }
            return n;
        }

        public static Color CrystalColor(ChunkType t)
        {
            switch (ChunkInfo.Raw(t))
            {
                case ChunkType.GlowingCrystal: return new Color(0.3f, 0.9f, 1f);
                case ChunkType.Emerald: return new Color(0.2f, 1f, 0.45f);
                case ChunkType.RubyMagmaCore: return new Color(1f, 0.25f, 0.2f);
                case ChunkType.VoidObsidian: return new Color(0.7f, 0.25f, 1f);
                case ChunkType.PrismaticStarCore: return new Color(1f, 0.95f, 0.8f);
                case ChunkType.GoldenShard: return new Color(1f, 0.8f, 0.3f);
                case ChunkType.RiftCore: return new Color(0.75f, 0.45f, 1f);
                default: return new Color(0.8f, 0.8f, 0.8f);
            }
        }

        private void Update()
        {
            // Expanding wireframe sonar spheres.
            for (int i = waves.Count - 1; i >= 0; i--)
            {
                var (origin, start) = waves[i];
                float r = (Time.time - start) * waveSpeed;
                if (r > radius) { waves.RemoveAt(i); continue; }
                float fade = 1f - r / radius;
                var c = waveColor; c.a = fade * fade * 1.3f;
                block.SetColor(ColorId, c);
                if (waveMaterial != null && sphereMesh != null)
                    Graphics.DrawMesh(sphereMesh, Matrix4x4.TRS(origin, Quaternion.Euler(0f, r * 4f, 0f), Vector3.one * (r * 2f)), waveMaterial, 0, null, 0, block, false, false, false);
            }

            // Ready ring on the wrist button. Reuses `block` (allocated once in Awake) so this
            // path allocates zero per frame — the previous version new'd a MaterialPropertyBlock
            // every frame and produced a slow GC trickle in the deep caves.
            if (readyRing != null)
            {
                var col = IsReady ? waveColor * (1.6f + 0.4f * Mathf.Sin(Time.time * 4f)) : Color.Lerp(new Color(0.35f, 0.05f, 0.05f), waveColor * 0.5f, Charge01);
                readyRing.GetPropertyBlock(block);
                block.SetColor(EmissionId, col);
                block.SetColor(BaseColorId, col);
                readyRing.SetPropertyBlock(block);
            }
        }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    }
}
