namespace GarMonkz.Cosmetics
{
    using GarMonkz.Mining;
    using GarMonkz.Shop;
    using UnityEngine;
    using UnityEngine.InputSystem;

    /// <summary>
    /// Hold LEFT TRIGGER + Y to summon the private Room &amp; Settings panel. While both are held, a glowing ring wrapped
    /// around the left index fingertip charges up (~0.8 s) with a rising sci-fi tone and haptic ticks; releasing early
    /// cancels it. At 100% the panel opens in front of you. Everything here is local-only (LocalOnlyUI layer).
    /// </summary>
    public class QuickMenuGesture : MonoBehaviour
    {
        [SerializeField] private RoomSettingsPanel panel;
        [SerializeField] private Material ringMaterial;
        [SerializeField] private float chargeSeconds = 0.8f;
        [SerializeField] private float ringRadius = 0.034f;

        private InputAction leftTrigger, leftY;
        private LineRenderer ringBack, ringFill;
        private AudioSource tone;
        private float charge;
        private bool needRelease;
        private float nextTick;
        private Transform tipTransform;

        /// <summary>Test hooks: override the two buttons (null = real controller).</summary>
        public static bool? SimTrigger, SimY;

        public float Charge => charge;
        public bool RingVisible => ringFill != null && ringFill.enabled;
        public Vector3 RingCenter { get; private set; }
        public int Opens { get; private set; }

        private void Awake()
        {
            leftTrigger = new InputAction("Quick Menu Trigger", InputActionType.Value, expectedControlType: "Axis");
            leftTrigger.AddBinding("<XRController>{LeftHand}/trigger"); leftTrigger.Enable();
            leftY = new InputAction("Quick Menu Y", InputActionType.Button);
            leftY.AddBinding("<XRController>{LeftHand}/secondaryButton"); leftY.Enable();
            int layer = Mathf.Max(0, LayerMask.NameToLayer(RoomSettingsPanel.LayerName));
            ringBack = MakeRing("Charge Ring (track)", layer, 0.0025f);
            ringFill = MakeRing("Charge Ring (progress)", layer, 0.004f);
            tone = gameObject.AddComponent<AudioSource>(); tone.playOnAwake = false; tone.loop = true; tone.spatialBlend = 0f; tone.volume = 0f;
            tone.clip = MakeTone();
        }

        private void OnDestroy() { leftTrigger?.Dispose(); leftY?.Dispose(); }

        private LineRenderer MakeRing(string name, int layer, float width)
        {
            var g = new GameObject(name); g.layer = layer; g.transform.SetParent(transform, false);
            var lr = g.AddComponent<LineRenderer>(); lr.useWorldSpace = true; lr.loop = false; lr.widthMultiplier = width;
            lr.sharedMaterial = ringMaterial; lr.numCapVertices = 2; lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.enabled = false;
            return lr;
        }

        /// <summary>Bright sci-fi charge tone (pitched up while charging).</summary>
        private static AudioClip MakeTone()
        {
            const int rate = 22050; int n = rate; var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                d[i] = 0.5f * Mathf.Sin(2f * Mathf.PI * 440f * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * 880f * t + Mathf.Sin(t * 40f)) + 0.12f * Mathf.Sin(2f * Mathf.PI * 1320f * t);
            }
            var c = AudioClip.Create("Quick Menu Charge Tone", n, 1, rate, false); c.SetData(d, 0); return c;
        }

        private Vector3 TipPosition(GorillaLocomotion.Player p)
        {
            if (tipTransform == null)
                foreach (var t in FindObjectsByType<PokeTip>(FindObjectsSortMode.None)) if (t.Hand != null && !t.Hand.IsRightHand && !t.IsVirtual) { tipTransform = t.transform; break; }
            return tipTransform != null ? tipTransform.position : p.leftHandTransform.position;
        }

        private void Update()
        {
            var p = GorillaLocomotion.Player.Instance; if (p == null || panel == null) return;
            bool trig = SimTrigger ?? leftTrigger.ReadValue<float>() > 0.6f;
            bool y = SimY ?? leftY.IsPressed();
            bool both = trig && y;
            if (!both) needRelease = false;

            if (both && !needRelease)
            {
                charge = Mathf.Min(1f, charge + Time.deltaTime / chargeSeconds);
                if (!tone.isPlaying) tone.Play();
                tone.volume = Mathf.Lerp(0.05f, 0.22f, charge) * MiningFeedback.SfxVolume; tone.pitch = Mathf.Lerp(0.6f, 2.1f, charge * charge);
                if (Time.time >= nextTick) { nextTick = Time.time + 0.07f; MiningFeedback.Haptic(false, Mathf.Lerp(0.08f, 0.35f, charge), 0.03f); }
                if (charge >= 1f)
                {
                    needRelease = true; charge = 0f; Opens++;
                    tone.Stop();
                    MiningFeedback.Haptic(false, 0.7f, 0.12f);
                    MiningFeedback.Play(MiningSound.Upgrade, TipPosition(p), 0.45f);
                    panel.Open();
                }
            }
            else
            {
                charge = 0f; // releasing early cancels
                if (tone.isPlaying) tone.Stop();
            }

            bool show = charge > 0f;
            ringBack.enabled = ringFill.enabled = show;
            if (!show) return;
            // ring wrapped around the left index fingertip, facing the eyes
            var c = TipPosition(p); RingCenter = c;
            var toEye = (p.headCollider.transform.position - c).normalized;
            var a = Vector3.Cross(toEye, Vector3.up); if (a.sqrMagnitude < 1e-4f) a = Vector3.right; a.Normalize();
            var b = Vector3.Cross(toEye, a);
            const int seg = 48;
            ringBack.positionCount = seg + 1;
            int filled = Mathf.Max(2, Mathf.CeilToInt(seg * charge) + 1);
            ringFill.positionCount = filled;
            for (int i = 0; i <= seg; i++)
            {
                float ang = Mathf.PI * 0.5f - i / (float)seg * Mathf.PI * 2f; // clockwise from 12 o'clock
                var pt = c + (a * Mathf.Cos(ang) + b * Mathf.Sin(ang)) * ringRadius;
                ringBack.SetPosition(i, pt);
                if (i < filled) ringFill.SetPosition(i, c + (a * Mathf.Cos(ang) + b * Mathf.Sin(ang)) * ringRadius);
            }
            var glow = Color.Lerp(new Color(0.3f, 0.9f, 1f), Color.white, charge * 0.6f);
            ringBack.startColor = ringBack.endColor = new Color(0.3f, 0.9f, 1f, 0.22f);
            ringFill.startColor = ringFill.endColor = glow;
            ringFill.widthMultiplier = Mathf.Lerp(0.0035f, 0.006f, charge);
        }
    }
}
