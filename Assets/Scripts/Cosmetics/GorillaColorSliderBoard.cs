namespace GarMonkz.Cosmetics
{
    using GarMonkz.Mining;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// A physical 3-track RGB vertical slider board placed at the Cosmetics Outpost. Each track has a grabbable
    /// handle the player pushes up/down with a VR hand; the colour assembles live and is committed to
    /// <see cref="CosmeticsSave"/> (and therefore to Photon Fusion via
    /// <see cref="GarMonkz.Networking.NetworkGorillaAppearance"/>) when the hand releases.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class GorillaColorSliderBoard : MonoBehaviour
    {
        // ---- tunables -------------------------------------------------------
        private const float TrackHeight   = 0.60f;
        private const float TrackSpacing  = 0.18f;
        private const float KnobRadius    = 0.045f;
        private const float KnobHalfH    = 0.025f;
        private const float CommitDelay   = 0.12f; // s after last move before committing

        // ---- runtime state --------------------------------------------------
        private RgbSliderKnob[] knobs;   // R=0 G=1 B=2
        private Renderer previewOrb;
        private TMP_Text[] labels;       // "R 128" etc.
        private TMP_Text rgbReadout;     // "RGB 128 64 200"
        private AudioSource sfxSource;
        private float[] channelValues;
        private float commitCountdown;
        private bool dirty;

        // ---- bootstrap ------------------------------------------------------
        private void Awake()
        {
            sfxSource     = GetComponent<AudioSource>();
            channelValues = new float[3];
            var saved = CosmeticsSave.FurColor;
            channelValues[0] = saved.r;
            channelValues[1] = saved.g;
            channelValues[2] = saved.b;

            BuildBoard();
            SyncKnobsFromValues();
        }

        private void OnDestroy()
        {
            CosmeticsSave.Changed -= OnExternalChange;
        }

        // ---- build ----------------------------------------------------------
        private void BuildBoard()
        {
            // Backing plate (cosmetic, no collider needed)
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = "BackPlate";
            Destroy(plate.GetComponent<Collider>());
            plate.transform.SetParent(transform, false);
            plate.transform.localScale    = new Vector3(TrackSpacing * 3f + 0.08f, TrackHeight + 0.14f, 0.015f);
            plate.transform.localPosition = new Vector3(0f, TrackHeight * 0.5f - 0.02f, 0.008f);
            SetRendererColor(plate.GetComponent<Renderer>(), new Color(0.08f, 0.09f, 0.11f));

            var trackColors = new Color[] { new Color(0.9f, 0.2f, 0.2f), new Color(0.2f, 0.9f, 0.2f), new Color(0.2f, 0.5f, 1f) };
            var channelNames = new string[] { "R", "G", "B" };

            knobs  = new RgbSliderKnob[3];
            labels = new TMP_Text[3];

            for (int ch = 0; ch < 3; ch++)
            {
                float xOffset = (ch - 1) * TrackSpacing;

                // Track rail
                var track = GameObject.CreatePrimitive(PrimitiveType.Cube);
                track.name = "Track_" + channelNames[ch];
                Destroy(track.GetComponent<Collider>());
                track.transform.SetParent(transform, false);
                track.transform.localScale    = new Vector3(0.012f, TrackHeight, 0.012f);
                track.transform.localPosition = new Vector3(xOffset, TrackHeight * 0.5f, 0f);
                SetRendererColor(track.GetComponent<Renderer>(), trackColors[ch] * 0.6f);

                // Knob handle
                var knobGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                knobGo.name = "Knob_" + channelNames[ch];
                Destroy(knobGo.GetComponent<Collider>());
                knobGo.transform.SetParent(transform, false);
                knobGo.transform.localScale = new Vector3(KnobRadius * 2f, KnobHalfH * 2f, KnobRadius * 2f);

                // Trigger collider on a child so physics doesn't fight the visual
                var triggerGo = new GameObject("KnobTrigger_" + channelNames[ch]);
                triggerGo.transform.SetParent(knobGo.transform, false);
                var bc = triggerGo.AddComponent<BoxCollider>();
                bc.size      = new Vector3(1.6f, 1.6f, 2.4f);
                bc.isTrigger = true;

                SetRendererColor(knobGo.GetComponent<Renderer>(), trackColors[ch]);

                var knob = triggerGo.AddComponent<RgbSliderKnob>();
                knob.Init(this, ch, knobGo.transform, xOffset);
                knobs[ch] = knob;

                // Label below the track
                var labelGo = new GameObject("Label_" + channelNames[ch]);
                labelGo.transform.SetParent(transform, false);
                labelGo.transform.localPosition = new Vector3(xOffset, -0.05f, -0.001f);
                labelGo.transform.localRotation = Quaternion.identity;
                labelGo.transform.localScale    = Vector3.one * 0.004f;
                var tmp = labelGo.AddComponent<TextMeshPro>();
                tmp.alignment       = TextAlignmentOptions.Center;
                tmp.fontSize        = 6f;
                tmp.color           = trackColors[ch];
                tmp.text            = channelNames[ch] + " 0";
                labels[ch]          = tmp;
            }

            // Preview orb
            var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "PreviewOrb";
            Destroy(orb.GetComponent<Collider>());
            orb.transform.SetParent(transform, false);
            orb.transform.localScale    = Vector3.one * 0.09f;
            orb.transform.localPosition = new Vector3(0f, TrackHeight + 0.11f, 0f);
            previewOrb = orb.GetComponent<Renderer>();

            // Label above orb
            var orbLabel = new GameObject("OrbLabel");
            orbLabel.transform.SetParent(transform, false);
            orbLabel.transform.localPosition = new Vector3(0f, TrackHeight + 0.21f, 0f);
            orbLabel.transform.localScale    = Vector3.one * 0.004f;
            var orbTmp = orbLabel.AddComponent<TextMeshPro>();
            orbTmp.alignment = TextAlignmentOptions.Center;
            orbTmp.fontSize  = 7f;
            orbTmp.color     = Color.white;
            orbTmp.text      = "FUR COLOUR";

            // Live RGB readout below the orb (0..255 integers).
            var readoutGo = new GameObject("RgbReadout");
            readoutGo.transform.SetParent(transform, false);
            readoutGo.transform.localPosition = new Vector3(0f, TrackHeight + 0.045f, -0.001f);
            readoutGo.transform.localScale    = Vector3.one * 0.004f;
            rgbReadout = readoutGo.AddComponent<TextMeshPro>();
            rgbReadout.alignment = TextAlignmentOptions.Center;
            rgbReadout.fontSize  = 5f;
            rgbReadout.color     = new Color(0.85f, 0.88f, 0.95f);
            rgbReadout.text      = "RGB 0 0 0";

            CosmeticsSave.Changed += OnExternalChange;
            UpdatePreview();
            UpdateLabels();
        }

        // ---- knob feedback --------------------------------------------------
        internal void OnKnobMoved(int channel, float normalised01)
        {
            channelValues[channel] = normalised01;
            dirty = true;
            commitCountdown = CommitDelay;
            UpdateLabels();
            UpdatePreview();
        }

        private void UpdateLabels()
        {
            string[] names = { "R", "G", "B" };
            int r = Mathf.RoundToInt(Mathf.Clamp01(channelValues[0]) * 255f);
            int g = Mathf.RoundToInt(Mathf.Clamp01(channelValues[1]) * 255f);
            int b = Mathf.RoundToInt(Mathf.Clamp01(channelValues[2]) * 255f);
            int[] ints = { r, g, b };
            for (int ch = 0; ch < 3; ch++)
                if (labels[ch] != null) labels[ch].text = names[ch] + " " + ints[ch];
            if (rgbReadout != null) rgbReadout.text = "RGB " + r + "  " + g + "  " + b;
        }

        internal void OnKnobReleased(int channel)
        {
            commitCountdown = 0f; // commit immediately on release
            dirty = true;
        }

        // ---- update ---------------------------------------------------------
        private void Update()
        {
            if (!dirty) return;
            commitCountdown -= Time.deltaTime;
            if (commitCountdown <= 0f)
            {
                CommitColor();
                dirty = false;
            }
        }

        // ---- helpers --------------------------------------------------------
        private void UpdatePreview()
        {
            var c = CurrentColor();
            if (previewOrb == null) return;
            var mpb = new MaterialPropertyBlock();
            previewOrb.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", c);
            mpb.SetColor("_EmissionColor", c * 0.6f);
            previewOrb.SetPropertyBlock(mpb);
        }

        private void CommitColor()
        {
            CosmeticsSave.SetFurRgb(CurrentColor());
            if (sfxSource != null)
            {
                var clip = GarMonkz.Mining.MiningFeedback.GetClip(GarMonkz.Mining.MiningSound.Click);
                if (clip != null) sfxSource.PlayOneShot(clip, 0.4f);
            }
        }

        private Color CurrentColor() => new Color(channelValues[0], channelValues[1], channelValues[2]);

        private void SyncKnobsFromValues()
        {
            for (int ch = 0; ch < 3; ch++) knobs[ch]?.SetNormalized(channelValues[ch]);
        }

        private void OnExternalChange()
        {
            if (dirty) return; // ignore echo from our own commit
            var c = CosmeticsSave.FurColor;
            channelValues[0] = c.r; channelValues[1] = c.g; channelValues[2] = c.b;
            SyncKnobsFromValues();
            UpdatePreview();
            UpdateLabels();
        }

        private static void SetRendererColor(Renderer r, Color c)
        {
            if (r == null) return;
            var mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", c);
            r.SetPropertyBlock(mpb);
        }

        // ---- inner class ----------------------------------------------------
        /// <summary>Attached to the trigger-collider child of each knob handle. Tracks the first gorilla hand that
        /// enters and maps its local-Y to [0,1] along the track.</summary>
        private class RgbSliderKnob : MonoBehaviour
        {
            private GorillaColorSliderBoard board;
            private int channel;
            private Transform knobVisual;
            private float trackXOffset;
            private float normalised;

            private Transform activeHand;
            private float handEntryBoardY;
            private float handEntryNorm;

            internal void Init(GorillaColorSliderBoard b, int ch, Transform visual, float xOffset)
            {
                board = b; channel = ch; knobVisual = visual; trackXOffset = xOffset;
            }

            internal void SetNormalized(float v)
            {
                normalised = Mathf.Clamp01(v);
                ApplyVisual();
            }

            private void OnTriggerEnter(Collider other)
            {
                if (activeHand != null) return;
                var hand = other.GetComponentInParent<GorillaHand>();
                if (hand == null) return;
                activeHand      = hand.transform;
                handEntryBoardY = board.transform.InverseTransformPoint(activeHand.position).y;
                handEntryNorm   = normalised;
            }

            private void OnTriggerExit(Collider other)
            {
                if (activeHand == null) return;
                if (other.GetComponentInParent<GorillaHand>()?.transform == activeHand)
                {
                    board.OnKnobReleased(channel);
                    activeHand = null;
                }
            }

            private void Update()
            {
                if (activeHand == null) return;
                float currentBoardY = board.transform.InverseTransformPoint(activeHand.position).y;
                float delta = (currentBoardY - handEntryBoardY) / TrackHeight;
                float newNorm = Mathf.Clamp01(handEntryNorm + delta);
                if (Mathf.Abs(newNorm - normalised) > 0.004f)
                {
                    normalised = newNorm;
                    ApplyVisual();
                    board.OnKnobMoved(channel, normalised);
                }
            }

            private void ApplyVisual()
            {
                if (knobVisual == null) return;
                float worldY = Mathf.Lerp(0f, TrackHeight, normalised);
                var lp = knobVisual.localPosition;
                lp.x = trackXOffset;
                lp.y = worldY;
                lp.z = 0f;
                knobVisual.localPosition = lp;
            }
        }
    }
}
