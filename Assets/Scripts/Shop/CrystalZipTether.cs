namespace GarMonkz.Shop
{
    using GarMonkz.Mining;
    using GarMonkz.Networking;
    using UnityEngine;
    using UnityEngine.InputSystem;

    /// <summary>
    /// The craftable late-game Crystal Zip-Tether gauntlet. Equips to a Gorilla hand like a pickaxe
    /// (<see cref="IStickyGrabbable"/>): grip to pick up, grip again to drop. While held it mounts to
    /// the player's wrist and projects a subtle targeting reticle laser at valid tether surfaces.
    /// Pulling the controller trigger fires a glowing crystal energy beam toward the aimed point;
    /// while the trigger is held down the Gorilla Tag rigidbody is smoothly pulled toward the
    /// anchor. Releasing the trigger lets go — Gorilla Tag momentum is preserved, so the player
    /// swings/zips naturally across chasms and vertical shafts.
    ///
    /// Energy recharges continuously; firing drains it. When it hits zero the gauntlet dims until
    /// recharged, so the tool can't be abused to break level boundaries. A networked companion
    /// (<see cref="NetworkedGrappleBeam"/>) replicates the beam so other players in the Fusion
    /// session see teammates' grapples in real time.
    /// </summary>
    public class CrystalZipTether : GearItem, IStickyGrabbable
    {
        [Header("Economy")]
        [SerializeField, Min(1)] private int level = 1;

        [Header("Range & pull")]
        [Tooltip("Maximum tether distance (metres).")]
        [SerializeField] private float maxRange = 28f;
        [Tooltip("Base acceleration applied to the player while reeling in (m/s^2).")]
        [SerializeField] private float basePullAccel = 36f;
        [Tooltip("Minimum tether length the pull respects (keeps you from jamming into the anchor).")]
        [SerializeField] private float stopDistance = 1.6f;
        [Tooltip("Max rigidbody velocity the pull can push up to. Momentum beyond this is left alone.")]
        [SerializeField] private float maxPullSpeed = 14f;
        [Tooltip("Extra multiplicative pull boost when the anchor is a GrappleAnchorCrystal (overridden by the crystal).")]
        [SerializeField] private float defaultAnchorBoost = 1.0f;

        [Header("Energy / cooldown")]
        [Tooltip("Energy drained per second while the beam is active.")]
        [SerializeField] private float drainPerSecond = 1.1f;
        [Tooltip("Energy restored per second while idle.")]
        [SerializeField] private float rechargePerSecond = 0.55f;
        [Tooltip("Energy bank — 1 = full. Firing can continue until it reaches 0.")]
        [SerializeField, Range(0.05f, 2f)] private float maxEnergy = 1.4f;
        [Tooltip("Minimum energy required to START a new grapple.")]
        [SerializeField, Range(0f, 1f)] private float fireMinEnergy = 0.2f;
        [Tooltip("Flat cooldown after releasing a grapple before another can fire.")]
        [SerializeField] private float cooldownAfterShot = 0.35f;

        [Header("Feel")]
        [SerializeField] private Vector3 heldRotationOffset = new Vector3(0f, 0f, 0f);
        [Tooltip("Layer mask of surfaces the tether can latch onto.")]
        [SerializeField] private LayerMask latchMask = ~0;

        [Header("Visual")]
        [SerializeField] private Material gauntletCrystalMaterial;
        [SerializeField] private Material gauntletMetalMaterial;
        [SerializeField] private Material beamMaterial;
        [SerializeField] private Color beamColor = new Color(0.55f, 0.95f, 1f);
        [SerializeField] private Color reticleColor = new Color(0.35f, 1f, 0.75f);
        [SerializeField] private float beamStartWidth = 0.08f;
        [SerializeField] private float beamEndWidth = 0.03f;

        // ------------ runtime
        private Transform launcherMount;
        private LineRenderer reticleLine;
        private LineRenderer beamLine;
        private Renderer coreCrystalRenderer;
        private Light coreGlow;

        private InputAction triggerAction;
        private bool triggerDown;
        private float triggerValue;
        private float energy;
        private float cooldownUntil;

        private bool firing;
        private Vector3 anchorPoint;
        private GrappleAnchorCrystal lockedAnchor;
        private float activeAnchorBoost = 1f;

        private NetworkedGrappleBeam networkCompanion;

        public override int Level => level;
        public float EnergyNormalized => Mathf.Clamp01(energy / maxEnergy);
        public bool IsFiring => firing;
        public Vector3 AnchorPoint => anchorPoint;

        protected override void Awake()
        {
            base.Awake();
            BuildGauntletVisual();
            energy = maxEnergy;
            // A NetworkedGrappleBeam component (plus its NetworkObject sibling) gets attached to
            // the tether on a networked prefab build. When this component is present we feed it
            // the owner reference; when it's not (offline sanity run) the local beam line renderer
            // alone carries the visual and nothing else is needed.
            networkCompanion = GetComponent<NetworkedGrappleBeam>();
            if (networkCompanion == null)
            {
                var fcm = GarMonkz.Networking.FusionConnectionManager.Instance;
                if (fcm != null && fcm.NetworkedGrappleBeamPrefab != null)
                {
                    var spawned = fcm.TrySpawnPerInstanceProxy(fcm.NetworkedGrappleBeamPrefab, this,
                        no => { var g = no.GetComponent<NetworkedGrappleBeam>(); if (g != null) g.BindOwner(this); });
                    if (spawned != null) networkCompanion = spawned.GetComponent<NetworkedGrappleBeam>();
                }
            }
            if (networkCompanion != null) networkCompanion.BindOwner(this);
        }

        protected override void OnGrabbed(GorillaHand hand)
        {
            BindTriggerAction(hand.IsRightHand);
            MiningFeedback.Play(MiningSound.Clunk, transform.position, 0.45f);
            hand.Pulse(0.3f, 0.06f);
            SetGauntletLit(true);
        }

        protected override void OnReleased()
        {
            ReleaseGrapple();
            UnbindTriggerAction();
            SetGauntletLit(false);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            ReleaseGrapple();
            UnbindTriggerAction();
        }

        private void LateUpdate()
        {
            if (IsHeld) SnapToHand();
        }

        private void SnapToHand()
        {
            transform.position = Holder.HoldPoint.position;
            var c = Holder.Controller;
            if (c != null) transform.rotation = c.rotation * Quaternion.Euler(heldRotationOffset);
        }

        private void Update()
        {
            // Energy regen when not actively firing.
            if (!firing && energy < maxEnergy)
                energy = Mathf.Min(maxEnergy, energy + rechargePerSecond * Time.deltaTime);

            if (!IsHeld) { ShowReticle(false); ShowBeam(false); return; }

            triggerValue = triggerAction != null ? triggerAction.ReadValue<float>() : 0f;
            bool triggerPressed = triggerValue >= 0.5f;

            UpdateReticle(out var hit, out var hitPoint, out var hitAnchor, triggerPressed);

            if (triggerPressed)
            {
                if (!triggerDown)
                {
                    triggerDown = true;
                    TryFire(hit, hitPoint, hitAnchor);
                }
            }
            else if (triggerDown)
            {
                triggerDown = false;
                ReleaseGrapple();
            }

            if (firing) DrainWhileFiring();
            UpdateBeamVisual();
        }

        private void FixedUpdate()
        {
            if (!firing) return;
            ApplyPullForce();
        }

        // ---------------------------------------------------------- reticle

        private void UpdateReticle(out bool hit, out Vector3 point, out GrappleAnchorCrystal anchor, bool triggerPressed)
        {
            hit = false;
            point = Vector3.zero;
            anchor = null;

            if (reticleLine == null || launcherMount == null) return;

            // Suppress reticle while firing (the beam takes its place) or on cooldown.
            if (firing || Time.time < cooldownUntil || energy < fireMinEnergy)
            {
                ShowReticle(false);
                return;
            }

            var origin = launcherMount.position;
            var dir = launcherMount.forward;
            if (Physics.Raycast(origin, dir, out var hitInfo, maxRange, latchMask, QueryTriggerInteraction.Ignore))
            {
                hit = true;
                point = hitInfo.point;
                anchor = hitInfo.collider.GetComponentInParent<GrappleAnchorCrystal>();
                if (anchor != null) anchor.NotifyAimedAt();
                reticleLine.SetPosition(0, origin);
                reticleLine.SetPosition(1, point);
                reticleLine.startColor = reticleLine.endColor = anchor != null
                    ? new Color(reticleColor.r, reticleColor.g, reticleColor.b, 0.9f)
                    : new Color(reticleColor.r, reticleColor.g, reticleColor.b, 0.35f);
                ShowReticle(true);
            }
            else
            {
                ShowReticle(false);
            }
        }

        private void ShowReticle(bool on)
        {
            if (reticleLine != null && reticleLine.enabled != on) reticleLine.enabled = on;
        }

        // ---------------------------------------------------------- firing

        private void TryFire(bool rayHit, Vector3 hitPoint, GrappleAnchorCrystal anchor)
        {
            if (!rayHit) return;
            if (Time.time < cooldownUntil) return;
            if (energy < fireMinEnergy) return;

            firing = true;
            anchorPoint = hitPoint;
            lockedAnchor = anchor;
            activeAnchorBoost = anchor != null ? anchor.PullBoost : defaultAnchorBoost;

            MiningFeedback.Play(MiningSound.Zip, launcherMount != null ? launcherMount.position : transform.position, 0.9f);
            if (Holder != null) Holder.Pulse(0.8f, 0.14f);

            if (networkCompanion != null) networkCompanion.OnLocalFire(hitPoint);
        }

        private void DrainWhileFiring()
        {
            energy = Mathf.Max(0f, energy - drainPerSecond * Time.deltaTime);
            if (energy <= 0f)
            {
                ReleaseGrapple();
                if (Holder != null) Holder.Pulse(0.9f, 0.14f);
                MiningFeedback.Play(MiningSound.Click, transform.position, 0.7f);
            }
        }

        private void ReleaseGrapple()
        {
            if (!firing) return;
            firing = false;
            cooldownUntil = Time.time + cooldownAfterShot;
            if (lockedAnchor != null)
            {
                cooldownUntil -= lockedAnchor.CooldownRefund;
                lockedAnchor = null;
            }
            activeAnchorBoost = 1f;
            if (Holder != null) Holder.Pulse(0.3f, 0.04f);
            if (networkCompanion != null) networkCompanion.OnLocalRelease();
        }

        private void ApplyPullForce()
        {
            var player = GorillaLocomotion.Player.Instance;
            if (player == null) return;
            var rb = player.GetComponent<Rigidbody>();
            if (rb == null) return;

            Vector3 origin = player.bodyCollider != null ? player.bodyCollider.transform.position : player.transform.position;
            Vector3 toAnchor = anchorPoint - origin;
            float distance = toAnchor.magnitude;
            if (distance <= stopDistance)
            {
                // Hold near the anchor: shed only the pull-direction component, keep lateral momentum.
                Vector3 vel = rb.linearVelocity;
                Vector3 tetherDir = toAnchor.normalized;
                float along = Vector3.Dot(vel, tetherDir);
                if (along > 0f) rb.linearVelocity = vel - tetherDir * along;
                return;
            }

            Vector3 pullDir = toAnchor / distance;
            float accel = basePullAccel * activeAnchorBoost;

            // Clamp the velocity ALONG the tether direction; lateral motion (swinging) is untouched, so
            // natural Gorilla Tag momentum is preserved and the player carries over when they release.
            Vector3 currentVel = rb.linearVelocity;
            float alongSpeed = Vector3.Dot(currentVel, pullDir);
            if (alongSpeed < maxPullSpeed)
            {
                float add = Mathf.Min(accel * Time.fixedDeltaTime, maxPullSpeed - alongSpeed);
                rb.linearVelocity = currentVel + pullDir * add;
            }
        }

        // ---------------------------------------------------------- visuals

        private void BuildGauntletVisual()
        {
            // Palm gauntlet plate.
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = "GauntletPlate";
            plate.transform.SetParent(transform, worldPositionStays: false);
            plate.transform.localPosition = new Vector3(0f, 0f, -0.04f);
            plate.transform.localScale = new Vector3(0.11f, 0.03f, 0.12f);
            ApplyMaterial(plate, gauntletMetalMaterial);
            IgnoreSelfCollisions(plate);

            // Forearm cuff.
            var cuff = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cuff.name = "ForearmCuff";
            cuff.transform.SetParent(transform, worldPositionStays: false);
            cuff.transform.localPosition = new Vector3(0f, -0.11f, 0f);
            cuff.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            cuff.transform.localScale = new Vector3(0.11f, 0.11f, 0.12f);
            ApplyMaterial(cuff, gauntletMetalMaterial);
            IgnoreSelfCollisions(cuff);

            // Launcher barrel over the wrist.
            var launcherGo = new GameObject("LauncherMount");
            launcherGo.transform.SetParent(transform, worldPositionStays: false);
            launcherGo.transform.localPosition = new Vector3(0f, 0.02f, 0.14f);
            launcherMount = launcherGo.transform;

            var barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            barrel.name = "LauncherBarrel";
            barrel.transform.SetParent(launcherMount, worldPositionStays: false);
            barrel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            barrel.transform.localScale = new Vector3(0.06f, 0.07f, 0.06f);
            ApplyMaterial(barrel, gauntletMetalMaterial);
            IgnoreSelfCollisions(barrel);

            // Crystal power core recessed into the plate.
            var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "CrystalCore";
            core.transform.SetParent(launcherMount, worldPositionStays: false);
            core.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            core.transform.localScale = Vector3.one * 0.05f;
            ApplyMaterial(core, gauntletCrystalMaterial);
            coreCrystalRenderer = core.GetComponent<Renderer>();
            IgnoreSelfCollisions(core);

            var coreLightGo = new GameObject("CrystalCoreLight");
            coreLightGo.transform.SetParent(launcherMount, false);
            coreLightGo.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            coreGlow = coreLightGo.AddComponent<Light>();
            coreGlow.type = LightType.Point;
            coreGlow.color = beamColor;
            coreGlow.intensity = 0f;
            coreGlow.range = 2.5f;
            coreGlow.shadows = LightShadows.None;

            // Reticle laser (LineRenderer).
            var reticleGo = new GameObject("ReticleLaser");
            reticleGo.transform.SetParent(launcherMount, false);
            reticleLine = reticleGo.AddComponent<LineRenderer>();
            reticleLine.useWorldSpace = true;
            reticleLine.positionCount = 2;
            reticleLine.startWidth = 0.012f;
            reticleLine.endWidth = 0.004f;
            reticleLine.material = beamMaterial != null ? beamMaterial : CreateFallbackBeamMaterial();
            reticleLine.startColor = reticleLine.endColor = reticleColor;
            reticleLine.enabled = false;
            reticleLine.textureMode = LineTextureMode.Stretch;
            reticleLine.alignment = LineAlignment.View;

            // Main crystal beam (brighter, thicker LineRenderer).
            var beamGo = new GameObject("CrystalBeam");
            beamGo.transform.SetParent(launcherMount, false);
            beamLine = beamGo.AddComponent<LineRenderer>();
            beamLine.useWorldSpace = true;
            beamLine.positionCount = 2;
            beamLine.startWidth = beamStartWidth;
            beamLine.endWidth = beamEndWidth;
            beamLine.material = beamMaterial != null ? beamMaterial : CreateFallbackBeamMaterial();
            beamLine.startColor = beamLine.endColor = beamColor;
            beamLine.enabled = false;
            beamLine.textureMode = LineTextureMode.Stretch;
            beamLine.alignment = LineAlignment.View;
        }

        private static Material CreateFallbackBeamMaterial()
        {
            // Unlit colored material built at runtime so the tether still renders when no beam material is assigned.
            var shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Standard");
            return new Material(shader);
        }

        private void ApplyMaterial(GameObject go, Material mat)
        {
            if (mat == null) return;
            var r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }

        private void IgnoreSelfCollisions(GameObject go)
        {
            // Visual pieces shouldn't collide with the hand or each other.
            var c = go.GetComponent<Collider>();
            if (c != null) c.enabled = false;
        }

        private void SetGauntletLit(bool on)
        {
            if (coreGlow != null) coreGlow.intensity = on ? 1.6f : 0f;
            if (coreCrystalRenderer != null && coreCrystalRenderer.material != null &&
                coreCrystalRenderer.material.HasProperty("_EmissionColor"))
                coreCrystalRenderer.material.SetColor("_EmissionColor", on ? beamColor * 2f : Color.black);
        }

        private void UpdateBeamVisual()
        {
            if (beamLine == null || launcherMount == null) return;
            if (!firing) { ShowBeam(false); return; }

            // Beam origin at the gauntlet, tip at the anchor.
            beamLine.SetPosition(0, launcherMount.position);
            beamLine.SetPosition(1, anchorPoint);

            // Color pulses slightly brighter the less energy remains (feels urgent as it drains).
            float urgency = 1f - EnergyNormalized;
            var c = Color.Lerp(beamColor, Color.white, urgency * 0.6f);
            beamLine.startColor = beamLine.endColor = c;
            ShowBeam(true);
        }

        private void ShowBeam(bool on)
        {
            if (beamLine != null && beamLine.enabled != on) beamLine.enabled = on;
        }

        // ---------------------------------------------------------- input binding

        private void BindTriggerAction(bool rightHand)
        {
            UnbindTriggerAction();
            string hand = rightHand ? "RightHand" : "LeftHand";
            triggerAction = new InputAction(hand + " Trigger", InputActionType.Value, expectedControlType: "Axis");
            triggerAction.AddBinding("<XRController>{" + hand + "}/trigger");
            triggerAction.AddBinding("<XRController>{" + hand + "}/triggerPressed");
            triggerAction.Enable();
        }

        private void UnbindTriggerAction()
        {
            if (triggerAction != null)
            {
                triggerAction.Disable();
                triggerAction.Dispose();
                triggerAction = null;
            }
            triggerDown = false;
        }

        // ---------------------------------------------------------- networked echo (remote view)

        /// <summary>Called by <see cref="NetworkedGrappleBeam"/> on remote clients to draw a beam they don't own.</summary>
        public void ApplyRemoteBeam(bool show, Vector3 origin, Vector3 end)
        {
            if (beamLine == null) return;
            if (!show) { ShowBeam(false); return; }
            beamLine.SetPosition(0, origin);
            beamLine.SetPosition(1, end);
            beamLine.startColor = beamLine.endColor = beamColor;
            ShowBeam(true);
        }
    }
}
