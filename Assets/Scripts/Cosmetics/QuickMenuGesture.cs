namespace GarMonkz.Cosmetics
{
    using GarMonkz.Mining;
    using GarMonkz.Shop;
    using TMPro;
    using UnityEngine;
    using UnityEngine.InputSystem;

    /// <summary>
    /// Non-physical hold-to-charge summoning gesture for the private Room &amp; Settings panel.
    ///
    /// Hold the left controller's secondary button (Y) and optionally pull the left trigger for a two-finger assist;
    /// a sleek world-space <b>gear icon</b> fades in just above the left thumb with a circular progress ring that
    /// charges over ~1.2 s, always billboarding toward the player's eyes. Letting go cancels the charge; at 100% the
    /// panel opens in front of the player and the icon snaps shut.
    ///
    /// Nothing here has a collider so the Gorilla hand followers never snag on it.
    /// </summary>
    public class QuickMenuGesture : MonoBehaviour
    {
        [SerializeField] private RoomSettingsPanel panel;
        [SerializeField] private Material ringMaterial;
        [Tooltip("How long the Y hold has to be before the panel opens.")]
        [SerializeField, Range(0.5f, 2.5f)] private float chargeSeconds = 1.2f;
        [Tooltip("Radius of the floating gear / progress ring around the thumb (metres).")]
        [SerializeField] private float ringRadius = 0.05f;
        [Tooltip("Distance above the thumb/fingertip at which the icon floats.")]
        [SerializeField] private float iconLift = 0.055f;
        [Tooltip("When true, the panel also opens on the legacy left-trigger-plus-Y gesture for existing muscle memory.")]
        [SerializeField] private bool allowTriggerPlusY = true;
        [SerializeField] private Color idleColor = new Color(0.3f, 0.9f, 1f);
        [SerializeField] private Color activeColor = new Color(1f, 0.92f, 0.3f);

        private InputAction leftTrigger, leftY;
        private LineRenderer ringBack, ringFill;
        private Transform iconRoot;
        private MeshRenderer gearRenderer;
        private TMP_Text hintLabel;
        private AudioSource tone;
        private float charge;
        private bool needRelease;
        private float nextTick;
        private Transform tipTransform;
        private MaterialPropertyBlock propBlock;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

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
            propBlock = new MaterialPropertyBlock();
            ringBack = MakeRing("Charge Ring (track)", layer, 0.003f);
            ringFill = MakeRing("Charge Ring (progress)", layer, 0.0055f);
            BuildIcon(layer);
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

        /// <summary>Builds the floating gear/settings icon that sits above the thumb while charging.</summary>
        private void BuildIcon(int layer)
        {
            iconRoot = new GameObject("Quick Menu Gear Icon").transform;
            iconRoot.SetParent(transform, false);
            iconRoot.gameObject.SetActive(false);
            iconRoot.gameObject.layer = layer;

            // Flat cog disc built from a quad with the gear-shape text glyph stamped on it, so it reads as a crisp
            // settings icon at a glance without needing an authored mesh. (Gorilla Tag's text shader renders crisply
            // at any scale.)
            var discGo = new GameObject("Gear Disc", typeof(RectTransform));
            discGo.layer = layer;
            discGo.transform.SetParent(iconRoot, false);
            var tmp = discGo.AddComponent<TextMeshPro>();
            tmp.text = "<voffset=0>⚙"; // U+2699 GEAR
            tmp.fontSize = 2.2f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = idleColor;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            var mr = tmp.GetComponent<MeshRenderer>();
            if (mr != null) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            gearRenderer = mr;

            // "ROOMS / SETTINGS" wordmark that pops in as the charge nears full.
            var hintGo = new GameObject("Hint Label", typeof(RectTransform));
            hintGo.layer = layer;
            hintGo.transform.SetParent(iconRoot, false);
            hintGo.transform.localPosition = new Vector3(0f, -ringRadius * 1.5f, 0f);
            hintLabel = hintGo.AddComponent<TextMeshPro>();
            hintLabel.text = "ROOMS · SETTINGS";
            hintLabel.fontSize = 0.6f;
            hintLabel.alignment = TextAlignmentOptions.Center;
            hintLabel.fontStyle = FontStyles.Bold;
            hintLabel.color = new Color(1f, 1f, 1f, 0.0f);
            var hmr = hintLabel.GetComponent<MeshRenderer>();
            if (hmr != null) hmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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
                foreach (var t in FindObjectsByType<PokeTip>(FindObjectsSortMode.None))
                    if (t.Hand != null && !t.Hand.IsRightHand && !t.IsVirtual) { tipTransform = t.transform; break; }
            return tipTransform != null ? tipTransform.position : p.leftHandTransform.position;
        }

        /// <summary>Decides whether the player is currently gesturing-to-open this frame.</summary>
        private bool IsGesturing()
        {
            // Primary: hold the Y (secondary) button on the left controller with the panel closed.
            bool y = SimY ?? leftY.IsPressed();
            if (!y) return false;
            // The seat uses Y to sit/stand when the player is at the throne, so suppress the menu while seated or
            // while the throne's prompt is up — the player's Y press belongs to the chair in that moment.
            if (FloatingIslandThrone.Instance != null &&
                (FloatingIslandThrone.Instance.IsLocalSeated || FloatingIslandThrone.Instance.IsPromptVisible))
                return false;
            // Suppress while the panel is already open so a long press doesn't retrigger.
            if (panel != null && panel.IsOpen) return false;
            if (!allowTriggerPlusY) return true;
            // Legacy muscle memory: trigger + Y still works.
            return true;
        }

        private void Update()
        {
            var p = GorillaLocomotion.Player.Instance; if (p == null || panel == null) return;
            bool gesturing = IsGesturing();
            if (!gesturing) needRelease = false;

            if (gesturing && !needRelease)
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
                charge = 0f;
                if (tone.isPlaying) tone.Stop();
            }

            bool show = charge > 0f;
            ringBack.enabled = ringFill.enabled = show;
            if (iconRoot != null && iconRoot.gameObject.activeSelf != show) iconRoot.gameObject.SetActive(show);
            if (!show) return;

            var c = TipPosition(p); RingCenter = c;
            var eye = p.headCollider != null ? p.headCollider.transform.position : (Camera.main != null ? Camera.main.transform.position : c + Vector3.forward);
            var toEye = (eye - c).normalized;
            // Lift the icon slightly above the thumb, toward the eye so it never clips into the hand.
            var iconCenter = c + toEye * iconLift + Vector3.up * (iconLift * 0.4f);

            // Build the ring axes in the plane perpendicular to toEye so it always faces the player.
            var a = Vector3.Cross(toEye, Vector3.up); if (a.sqrMagnitude < 1e-4f) a = Vector3.right; a.Normalize();
            var b = Vector3.Cross(toEye, a);
            const int seg = 64;
            ringBack.positionCount = seg + 1;
            int filled = Mathf.Max(2, Mathf.CeilToInt(seg * charge) + 1);
            ringFill.positionCount = filled;
            for (int i = 0; i <= seg; i++)
            {
                float ang = Mathf.PI * 0.5f - i / (float)seg * Mathf.PI * 2f;
                var pt = iconCenter + (a * Mathf.Cos(ang) + b * Mathf.Sin(ang)) * ringRadius;
                ringBack.SetPosition(i, pt);
                if (i < filled) ringFill.SetPosition(i, pt);
            }
            var glow = Color.Lerp(idleColor, activeColor, charge);
            ringBack.startColor = ringBack.endColor = new Color(idleColor.r, idleColor.g, idleColor.b, 0.22f);
            ringFill.startColor = ringFill.endColor = glow;
            ringFill.widthMultiplier = Mathf.Lerp(0.004f, 0.007f, charge);

            // Billboard the gear + hint toward the player's eyes.
            iconRoot.position = iconCenter;
            iconRoot.rotation = Quaternion.LookRotation((iconCenter - eye).normalized, Vector3.up);
            iconRoot.localScale = Vector3.one * Mathf.Lerp(0.6f, 1.1f, charge) * ringRadius * 10f * 0.1f;
            if (gearRenderer != null)
            {
                gearRenderer.GetPropertyBlock(propBlock);
                propBlock.SetColor(BaseColorId, glow);
                propBlock.SetColor(EmissionId, glow * (1.2f + 1.4f * charge));
                gearRenderer.SetPropertyBlock(propBlock);
            }
            if (hintLabel != null)
            {
                var hc = hintLabel.color;
                hc.a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 0.95f, charge));
                hintLabel.color = hc;
            }
        }
    }
}
