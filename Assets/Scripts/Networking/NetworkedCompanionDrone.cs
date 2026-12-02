namespace GarMonkz.Networking
{
    using Fusion;
    using GarMonkz.Mining;
    using GarMonkz.Shop;
    using UnityEngine;

    /// <summary>
    /// Photon Fusion 2 (Shared Mode) networked proxy for a player's <see cref="CompanionDrone"/>.
    /// Every player spawns ONE of these at join with their own PlayerRef as input authority (the
    /// state-authority too in Shared Mode). The authority side publishes observable drone state
    /// every tick — position, rotation, active/state, stored count, skin tier, collector-beam flag
    /// and the preview chunk type being pulled in — and every remote client renders a smooth
    /// visual copy of that drone (interpolated transform, mirrored beam, mirrored carried chunk).
    ///
    /// The owning client does NOT render its remote visual (the local <see cref="CompanionDrone"/>
    /// singleton already draws the player's own drone). On remote clients the local AI is never
    /// enabled, so there are no duplicate or fighting drone instances flying around.
    ///
    /// When the owning client disconnects, Fusion despawns this NetworkObject in Shared Mode,
    /// which cleanly removes the remote visual on everyone else — no orphan drones.
    /// </summary>
    public class NetworkedCompanionDrone : NetworkBehaviour
    {
        [Header("Remote visual")]
        [Tooltip("Position lerp speed factor (higher = snappier, lower = smoother).")]
        [SerializeField] private float remoteLerpPos = 14f;
        [Tooltip("Rotation slerp speed factor.")]
        [SerializeField] private float remoteLerpRot = 12f;
        [Tooltip("Body radius for the procedural remote drone visual.")]
        [SerializeField] private float remoteBodyRadius = 0.22f;
        [Tooltip("Rotor radius for the procedural remote drone visual.")]
        [SerializeField] private float remoteRotorRadius = 0.18f;

        [Header("Materials / colors (optional)")]
        [SerializeField] private Color bodyColor = new Color(0.17f, 0.2f, 0.26f);
        [SerializeField] private Color rotorColor = new Color(0.75f, 0.78f, 0.82f);
        [SerializeField] private Color beamColor = new Color(0.4f, 1f, 0.75f);

        // -------- replicated state
        [Networked] public NetworkBool IsActive { get; set; }
        [Networked] public int StateIndex { get; set; }            // CompanionDrone.DroneState
        [Networked] public int SkinTier { get; set; }
        [Networked] public int StoredCount { get; set; }
        [Networked] public NetworkBool CollectorBeamActive { get; set; }
        [Networked] public int CarriedChunkType { get; set; }      // -1 none
        [Networked] public Vector3 NetPosition { get; set; }
        [Networked] public Quaternion NetRotation { get; set; }

        // -------- runtime
        private Transform remoteVisual;
        private Renderer bodyRenderer;
        private Renderer[] rotorRenderers;
        private Light statusLight;
        private LineRenderer beamLine;
        private Transform carriedPreview;
        private Renderer carriedRenderer;
        private Vector3 interpPosition;
        private Quaternion interpRotation = Quaternion.identity;

        public override void Spawned()
        {
            // Build the procedural remote visual either way; we hide it on the owning client below.
            BuildRemoteVisual();

            if (HasInputAuthority)
            {
                // The local client already draws its OWN CompanionDrone singleton — keep the
                // networked proxy invisible on the authority machine so nothing duplicates.
                SetRemoteVisualVisible(false);
            }
            else
            {
                SetRemoteVisualVisible(false); // stays hidden until the authority flips IsActive
            }

            interpPosition = transform.position;
            interpRotation = transform.rotation;
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            // The NetworkObject tear-down also tears down its children, but we destroy the visual
            // explicitly too in case Fusion keeps the NetworkObject alive between scene loads.
            if (remoteVisual != null) Destroy(remoteVisual.gameObject);
            remoteVisual = null;
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;
            var local = CompanionDrone.Instance;
            if (local == null)
            {
                IsActive = false;
                return;
            }

            IsActive = local.State != CompanionDrone.DroneState.Inactive;
            StateIndex = (int)local.State;
            SkinTier = local.SkinTier;
            StoredCount = local.StoredCount;
            CollectorBeamActive = local.CollectorBeamActive;
            CarriedChunkType = local.PreviewCarriedChunkType;
            NetPosition = local.transform.position;
            NetRotation = local.transform.rotation;
        }

        public override void Render()
        {
            if (HasInputAuthority)
            {
                // Still hidden on the owner — local CompanionDrone draws itself.
                return;
            }

            // Fade visibility with authoritative IsActive.
            SetRemoteVisualVisible(IsActive);
            if (!IsActive) return;

            // Smooth interpolation so other players see glide, bank and hover — no jitter / teleport.
            float dtPos = 1f - Mathf.Exp(-remoteLerpPos * Time.deltaTime);
            float dtRot = 1f - Mathf.Exp(-remoteLerpRot * Time.deltaTime);
            interpPosition = Vector3.Lerp(interpPosition, NetPosition, dtPos);
            interpRotation = Quaternion.Slerp(interpRotation, NetRotation, dtRot);
            if (remoteVisual != null)
            {
                remoteVisual.position = interpPosition;
                remoteVisual.rotation = interpRotation;
            }

            // Spin the rotors locally so they always look lively regardless of tick rate.
            if (rotorRenderers != null)
            {
                foreach (var r in rotorRenderers)
                    if (r != null) r.transform.Rotate(0f, 1440f * Time.deltaTime, 0f, Space.Self);
            }

            UpdateSkin();
            UpdateBeam();
            UpdateCarriedPreview();
        }

        // ---------------------------------------------------------- remote visual build

        private void BuildRemoteVisual()
        {
            if (remoteVisual != null) return;
            var root = new GameObject("NetDroneVisual").transform;
            root.SetParent(transform, worldPositionStays: false);
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            remoteVisual = root;

            // Core body — flattened sphere.
            var body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            body.name = "Body";
            body.transform.SetParent(root, worldPositionStays: false);
            body.transform.localScale = new Vector3(remoteBodyRadius * 2f, remoteBodyRadius * 1.2f, remoteBodyRadius * 2f);
            StripCollider(body);
            bodyRenderer = body.GetComponent<Renderer>();
            if (bodyRenderer != null && bodyRenderer.material != null) bodyRenderer.material.color = bodyColor;

            // Four rotor arms + spinners.
            rotorRenderers = new Renderer[4];
            for (int i = 0; i < 4; i++)
            {
                float a = (i / 4f) * Mathf.PI * 2f + Mathf.PI * 0.25f;
                var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
                arm.name = $"Arm{i}";
                arm.transform.SetParent(root, worldPositionStays: false);
                arm.transform.localPosition = new Vector3(Mathf.Cos(a) * remoteRotorRadius, 0f, Mathf.Sin(a) * remoteRotorRadius);
                arm.transform.localScale = new Vector3(remoteRotorRadius * 1.6f, 0.03f, 0.03f);
                arm.transform.localRotation = Quaternion.Euler(0f, -Mathf.Rad2Deg * a, 0f);
                StripCollider(arm);
                var armRend = arm.GetComponent<Renderer>();
                if (armRend != null && armRend.material != null) armRend.material.color = bodyColor;

                var rotor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                rotor.name = $"Rotor{i}";
                rotor.transform.SetParent(root, worldPositionStays: false);
                rotor.transform.localPosition = new Vector3(Mathf.Cos(a) * remoteRotorRadius * 1.6f, 0.02f, Mathf.Sin(a) * remoteRotorRadius * 1.6f);
                rotor.transform.localScale = new Vector3(remoteRotorRadius * 1.1f, 0.01f, 0.02f);
                StripCollider(rotor);
                rotorRenderers[i] = rotor.GetComponent<Renderer>();
                if (rotorRenderers[i] != null && rotorRenderers[i].material != null) rotorRenderers[i].material.color = rotorColor;
            }

            // Status under-light.
            var lightGo = new GameObject("StatusLight");
            lightGo.transform.SetParent(root, false);
            statusLight = lightGo.AddComponent<Light>();
            statusLight.type = LightType.Point;
            statusLight.color = beamColor;
            statusLight.intensity = 1.1f;
            statusLight.range = 4f;
            statusLight.shadows = LightShadows.None;

            // Collector beam — thin LineRenderer that points at the carried chunk preview.
            var beamGo = new GameObject("CollectorBeam");
            beamGo.transform.SetParent(root, false);
            beamLine = beamGo.AddComponent<LineRenderer>();
            beamLine.useWorldSpace = false;
            beamLine.positionCount = 2;
            beamLine.startWidth = 0.025f;
            beamLine.endWidth = 0.006f;
            beamLine.startColor = beamLine.endColor = beamColor;
            beamLine.material = new Material(Shader.Find("Unlit/Color") ?? Shader.Find("Standard"));
            beamLine.enabled = false;

            // Carried chunk preview sphere (mirrors what the local drone is shrinking).
            var carried = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            carried.name = "CarriedPreview";
            carried.transform.SetParent(root, worldPositionStays: false);
            carried.transform.localScale = Vector3.one * 0.07f;
            carried.transform.localPosition = new Vector3(0f, -0.14f, 0.12f);
            StripCollider(carried);
            carriedRenderer = carried.GetComponent<Renderer>();
            carriedPreview = carried.transform;
            carriedPreview.gameObject.SetActive(false);
        }

        private void StripCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
        }

        private void SetRemoteVisualVisible(bool on)
        {
            if (remoteVisual == null) return;
            if (remoteVisual.gameObject.activeSelf != on) remoteVisual.gameObject.SetActive(on);
        }

        // ---------------------------------------------------------- per-tick visual bindings

        private void UpdateSkin()
        {
            // Simple tier-tint — darker body + brighter rotor accent at higher tiers.
            if (bodyRenderer != null && bodyRenderer.material != null)
            {
                var t = Mathf.Clamp(SkinTier, 1, 7);
                var tint = Color.Lerp(bodyColor, new Color(0.08f, 0.1f, 0.18f), (t - 1) / 6f);
                bodyRenderer.material.color = tint;
            }

            if (rotorRenderers != null)
            {
                var accent = Color.Lerp(rotorColor, new Color(0.9f, 0.75f, 0.35f), (Mathf.Clamp(SkinTier, 1, 7) - 1) / 6f);
                foreach (var r in rotorRenderers)
                    if (r != null && r.material != null) r.material.color = accent;
            }
        }

        private void UpdateBeam()
        {
            if (beamLine == null) return;
            if (!CollectorBeamActive) { beamLine.enabled = false; return; }
            beamLine.SetPosition(0, Vector3.zero);
            beamLine.SetPosition(1, new Vector3(0f, -0.14f, 0.12f));
            beamLine.enabled = true;
        }

        private void UpdateCarriedPreview()
        {
            if (carriedPreview == null) return;
            bool show = CollectorBeamActive && CarriedChunkType >= 0;
            if (carriedPreview.gameObject.activeSelf != show) carriedPreview.gameObject.SetActive(show);
            if (!show) return;

            if (carriedRenderer != null && carriedRenderer.material != null)
            {
                var color = CaveGlowFX.ColorFor((ChunkType)CarriedChunkType);
                carriedRenderer.material.color = color;
                if (carriedRenderer.material.HasProperty("_EmissionColor"))
                    carriedRenderer.material.SetColor("_EmissionColor", color * 2.4f);
            }

            // Subtle pulse so it reads as "being drawn in".
            float k = 0.9f + 0.1f * Mathf.Sin(Time.time * 6f);
            carriedPreview.localScale = Vector3.one * 0.07f * k;
        }
    }
}
