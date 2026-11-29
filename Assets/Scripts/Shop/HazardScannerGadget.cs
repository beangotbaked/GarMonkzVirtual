namespace GarMonkz.Shop
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using GarMonkz.Survival;
    using TMPro;
    using UnityEngine;
    using UnityEngine.InputSystem;

    /// <summary>
    /// Handheld Hazard Scanner (must be bought at the Tech Shop; only ever appears in the dispenser chute). While holding it, pull the index
    /// trigger of that hand - or tap its SCAN button with the other hand's fingertip - to sweep the area: it works out
    /// which cave zone you're in and makes every nearby trap (falling dripstones + where they land, magma pools,
    /// void spikes) glow through rock and darkness in that zone's signature colour.
    /// Battery: <see cref="maxCharges"/> scans, one charge back every <see cref="rechargeSeconds"/> s, plus a short
    /// cooldown between scans. The screen shows the zone, charges and how many hazards it found.
    /// </summary>
    public class HazardScannerGadget : HandGrabbable
    {
        public static readonly string[] ZoneThemes = { "Hub", "Amber Stone", "Cyan", "Purple", "Molten Orange", "Void Magenta", "Prismatic Gold" };
        public static readonly Color[] ZoneColors =
        {
            new Color(0.85f, 0.9f, 1f),     // outside the zones
            new Color(1f, 0.62f, 0.2f),     // Zone 1 - Amber / Stone
            new Color(0.15f, 0.9f, 1f),     // Zone 2 - Cyan
            new Color(0.72f, 0.3f, 1f),     // Zone 3 - Purple
            new Color(1f, 0.38f, 0.05f),    // Zone 4 - Molten Orange
            new Color(1f, 0.12f, 0.85f),    // Zone 5 - Void Magenta
            new Color(1f, 0.84f, 0.32f),    // Zone 6 - Prismatic Gold
        };

        [Header("Scan")]
        [SerializeField] private float radius = 30f;
        [SerializeField] private float highlightSeconds = 7f;
        [SerializeField] private float cooldown = 2.5f;
        [SerializeField] private int maxCharges = 3;
        [SerializeField] private float rechargeSeconds = 10f;
        [Tooltip("GlowShell material with ZTest Always (see-through-walls highlight).")]
        [SerializeField] private Material highlightMaterial;
        [Tooltip("Flat ring mesh marked on the floor under each falling dripstone.")]
        [SerializeField] private Mesh ringMesh;

        [Header("Parts")]
        [SerializeField] private TMP_Text screen;
        [SerializeField] private Renderer[] batteryCells;
        [SerializeField] private Renderer lens;
        [SerializeField] private Light lensLight;
        [SerializeField] private Collider scanButton;

        private InputAction leftTrigger, rightTrigger;
        private bool triggerWasDown;
        private float charge;            // in charges (0..maxCharges)
        private float lastScan = float.NegativeInfinity;
        private float flash;
        private int lastZone, lastFound;
        private MaterialPropertyBlock block;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public int Charges => Mathf.FloorToInt(charge + 0.0001f);
        public bool CanScan => Charges >= 1 && Time.time - lastScan >= cooldown;
        public int Scans { get; private set; }
        public int LastZone => lastZone;
        public int LastFound => lastFound;
        public Color LastColor => ZoneColors[Mathf.Clamp(lastZone, 0, ZoneColors.Length - 1)];

        protected override void Awake()
        {
            base.Awake();
            charge = maxCharges;
            block = new MaterialPropertyBlock();
            leftTrigger = MakeTrigger("LeftHand"); rightTrigger = MakeTrigger("RightHand");
        }

        private static InputAction MakeTrigger(string hand)
        {
            var a = new InputAction(hand + " Scanner Trigger", InputActionType.Value, expectedControlType: "Axis");
            a.AddBinding("<XRController>{" + hand + "}/trigger");
            a.Enable();
            return a;
        }

        private void OnDestroy() { leftTrigger?.Dispose(); rightTrigger?.Dispose(); }

        // Never given for free: a scanner only exists once bought at the Tech Shop and dropped out of the dispenser.
        private void Start()
        {
            if (GetComponent<DispensedItem>() == null) Destroy(gameObject);
        }

        protected override void OnGrabbed(GorillaHand hand)
        {
            MiningFeedback.Play(MiningSound.Click, transform.position, 0.5f);
            hand.Pulse(0.2f, 0.05f);
            triggerWasDown = true; // don't fire on the same squeeze that grabbed it
        }

        // The SCAN button on the gadget, tapped by the other hand's fingertip.
        private void OnTriggerEnter(Collider other)
        {
            if (scanButton == null || !IsHeld) return;
            var tip = other.GetComponent<PokeTip>();
            if (tip == null || tip.Hand == Holder) return;
            var closest = scanButton.ClosestPoint(tip.Position);
            if ((closest - tip.Position).sqrMagnitude > 0.0025f) return; // must actually touch the button, not the body
            if (!TryScan()) MiningFeedback.Play(MiningSound.Deny, transform.position, 0.4f);
            tip.Pulse(0.25f, 0.05f);
        }

        private void Update()
        {
            charge = Mathf.Min(maxCharges, charge + Time.deltaTime / rechargeSeconds);
            flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 1.5f);

            if (IsHeld)
            {
                var action = Holder.IsRightHand ? rightTrigger : leftTrigger;
                bool down = action != null && action.ReadValue<float>() > 0.6f;
                if (down && !triggerWasDown && !TryScan()) { MiningFeedback.Play(MiningSound.Deny, transform.position, 0.35f); Holder.Pulse(0.1f, 0.05f); }
                triggerWasDown = down;
            }
            else triggerWasDown = false;

            UpdateVisuals();
        }

        /// <summary>Sweeps for hazards around the gadget (uses a charge). Returns false when out of charge / cooling down.</summary>
        public bool TryScan()
        {
            if (!CanScan) return false;
            lastScan = Time.time;
            charge -= 1f;
            Scans++;
            flash = 1f;

            var origin = transform.position;
            var progress = PlayerProgress.Instance;
            var player = GorillaLocomotion.Player.Instance;
            var head = player != null ? player.headCollider.transform.position : origin;
            int zone = progress != null ? progress.ZoneAt(head) : 0;
            if (zone == 0 && progress != null) zone = progress.NearestZone(head); // tunnels / shaft: closest zone's theme
            lastZone = zone;
            var color = ZoneColors[zone] * 1.8f;

            int found = 0;
            var renderers = new List<Renderer>();
            foreach (var d in FindObjectsByType<FallingDripstone>(FindObjectsSortMode.None))
            {
                float dist = Vector3.Distance(origin, d.transform.position);
                if (dist > radius) continue;
                renderers.Clear();
                foreach (var r in d.GetComponentsInChildren<MeshRenderer>()) renderers.Add(r);
                HighlightGlow.Highlight(renderers, highlightMaterial, color, highlightSeconds, dist / 40f);
                MarkImpact(d.transform.position, color, dist / 40f);
                found++;
            }
            foreach (var h in FindObjectsByType<PeriodicHazard>(FindObjectsSortMode.None))
            {
                float dist = Vector3.Distance(origin, h.transform.position);
                if (dist > radius) continue;
                HighlightGlow.Highlight(h.GetComponentsInChildren<MeshRenderer>(), highlightMaterial, color, highlightSeconds, dist / 40f);
                found++;
            }
            lastFound = found;

            MiningFeedback.Play(MiningSound.Scan, origin, 0.8f);
            if (Holder != null) Holder.Pulse(0.45f, 0.12f);
            return true;
        }

        /// <summary>Glowing ring on the ground where a dripstone would land.</summary>
        private void MarkImpact(Vector3 from, Color color, float delay)
        {
            if (ringMesh == null) return;
            if (!Physics.Raycast(from + Vector3.down * 0.5f, Vector3.down, out var hit, 20f, ~0, QueryTriggerInteraction.Ignore)) return;
            var m = Matrix4x4.TRS(hit.point + Vector3.up * 0.03f, Quaternion.identity, new Vector3(1.6f, 1f, 1.6f));
            HighlightGlow.HighlightMesh(ringMesh, m, highlightMaterial, color, highlightSeconds, delay);
        }

        private void UpdateVisuals()
        {
            var zoneColor = LastColor;
            if (batteryCells != null)
                for (int i = 0; i < batteryCells.Length; i++)
                {
                    if (batteryCells[i] == null) continue;
                    float fill = Mathf.Clamp01(charge - i);
                    var c = fill >= 1f ? new Color(0.3f, 1f, 0.45f) : Color.Lerp(new Color(0.12f, 0.02f, 0.02f), new Color(1f, 0.55f, 0.1f), fill);
                    batteryCells[i].GetPropertyBlock(block);
                    block.SetColor(BaseColorId, c); block.SetColor(EmissionId, c * 1.5f);
                    batteryCells[i].SetPropertyBlock(block);
                }
            if (lens != null)
            {
                var c = Color.Lerp(zoneColor * 0.4f, zoneColor * 3f, flash);
                lens.GetPropertyBlock(block);
                block.SetColor(BaseColorId, zoneColor); block.SetColor(EmissionId, c);
                lens.SetPropertyBlock(block);
            }
            if (lensLight != null) { lensLight.color = zoneColor; lensLight.intensity = 0.3f + flash * 3f; }
            if (screen != null)
            {
                string zoneLine = lastZone > 0 ? "ZONE " + lastZone + " · " + ZoneThemes[lastZone].ToUpper() : "HAZARD SCANNER";
                string state = Charges < 1 ? "<color=#FF6A5A>RECHARGING</color>" : Time.time - lastScan < cooldown ? "<color=#FFC34D>COOLING</color>" : "<color=#7CFC00>READY</color>";
                screen.text = "<color=#" + ColorUtility.ToHtmlStringRGB(zoneColor) + ">" + zoneLine + "</color>\n" + state + (Scans > 0 ? "  ·  " + lastFound + " HAZARDS" : "  ·  PULL TRIGGER");
            }
        }
    }
}
