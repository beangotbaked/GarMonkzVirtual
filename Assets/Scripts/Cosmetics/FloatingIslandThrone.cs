namespace GarMonkz.Cosmetics
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using GarMonkz.Networking;
    using TMPro;
    using UnityEngine;
    using UnityEngine.InputSystem;

    /// <summary>
    /// A single stylized throne that sits on exactly one of the Cosmetic Outpost's extra floating islands and lets the
    /// local player seat themselves cleanly via a non-physical floating "Y" prompt (no poke colliders, no physical
    /// buttons, no snagging the Gorilla hands).
    ///
    /// Behaviour
    ///   - While the local player stands within <see cref="activationRadius"/> metres AND the throne is empty, a
    ///     non-physical world-space <b>Y</b> icon fades/scales in above the back of the chair and continuously
    ///     billboards toward the player's head.
    ///   - Pressing the left controller secondary button (XR <c>secondaryButton</c>) while in range seats the player:
    ///     the Gorilla rig locks to the seat anchor and locomotion physics is disabled.
    ///   - Pressing <b>Y</b> again while seated stands the player up next to the chair.
    ///   - Local seat state is mirrored onto the networked avatar through
    ///     <see cref="GarMonkz.Networking.NetworkGorillaAppearance.SeatedOnOutpostThrone"/>, so other clients can see
    ///     their peer is sitting and the throne ignores any additional claimants while someone is already in it.
    ///
    /// The throne itself has no triggers / no physical UI colliders. All visuals use primitives with their colliders
    /// stripped (except for a cosmetic base collider on the plinth, which lives on the walkable layer).
    /// </summary>
    public class FloatingIslandThrone : MonoBehaviour
    {
        /// <summary>Singleton so the bootstrap only ever creates one throne (per the task spec).</summary>
        public static FloatingIslandThrone Instance { get; private set; }

        [Header("Proximity + prompt")]
        [Tooltip("The local player must have their head within this many metres of the throne for the Y prompt to show.")]
        [SerializeField] private float activationRadius = 2.5f;
        [Tooltip("Height above the back of the chair at which the floating Y prompt sits.")]
        [SerializeField] private float promptHeight = 1.4f;
        [Tooltip("Fade / scale animation time.")]
        [SerializeField] private float promptFadeSeconds = 0.25f;

        [Header("Chair dimensions")]
        [SerializeField] private float chairScale = 1f;
        [Tooltip("Colour of the ornate throne frame.")]
        [SerializeField] private Color frameColor = new Color(0.78f, 0.58f, 0.22f);
        [SerializeField] private Color accentColor = new Color(0.95f, 0.85f, 0.35f);
        [SerializeField] private Color cushionColor = new Color(0.82f, 0.22f, 0.3f);
        [SerializeField] private Color promptColor = new Color(1f, 0.92f, 0.3f);

        [Header("Seating")]
        [Tooltip("Vertical offset from the seat anchor at which the player's head sits (floor-level rig moves so the headset ends up near this).")]
        [SerializeField] private float seatHeight = 0.9f;
        [Tooltip("How far in front of the chair the player is placed when they stand up.")]
        [SerializeField] private float standForwardOffset = 1.1f;

        // ------------------ runtime state
        private Transform seatAnchor;      // where the body goes when seated
        private Transform standAnchor;     // where to deposit the player on stand-up
        private Transform promptRoot;
        private TMP_Text promptLabel;
        private List<Renderer> promptRenderers = new List<Renderer>();
        private MaterialPropertyBlock block;
        private InputAction yButton;
        private bool yWasPressed;
        private bool isLocalSeated;
        private float promptAlpha;
        private Vector3 preSitRigPosition;
        private Quaternion preSitRigRotation;
        private bool preSitDisableMovement;
        private float lastButtonPress = float.NegativeInfinity;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        public bool IsLocalSeated => isLocalSeated;
        public bool IsPromptVisible => promptAlpha > 0.01f;

        // -------------------------------------------------------------------- lifecycle
        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            block = new MaterialPropertyBlock();

            yButton = new InputAction("Throne Y", InputActionType.Button);
            yButton.AddBinding("<XRController>{LeftHand}/secondaryButton");
            yButton.Enable();

            BuildChair();
            BuildPrompt();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            yButton?.Dispose();
            if (isLocalSeated) RestoreLocomotion();
        }

        private void Update()
        {
            var player = GorillaLocomotion.Player.Instance;
            if (player == null)
            {
                SetPromptAlpha(0f);
                return;
            }

            bool otherSeated = IsRemoteSeated();
            bool inRange = IsInRange(player);
            bool showPrompt = !isLocalSeated && !otherSeated && inRange;

            float target = showPrompt ? 1f : 0f;
            promptAlpha = Mathf.MoveTowards(promptAlpha, target, Time.deltaTime / Mathf.Max(0.01f, promptFadeSeconds));
            ApplyPromptVisuals(player);

            bool pressed = yButton.WasPressedThisFrame();
            // Debounce so a single press can't toggle sit then stand in the same frame.
            if (pressed && Time.time - lastButtonPress > 0.25f)
            {
                lastButtonPress = Time.time;
                if (isLocalSeated) StandUp(player);
                else if (showPrompt) SitDown(player);
            }

            // Keep the rig pinned to the seat anchor while seated.
            if (isLocalSeated) HoldSeatedPose(player);
            yWasPressed = pressed;
        }

        private bool IsInRange(GorillaLocomotion.Player player)
        {
            var head = player.headCollider != null ? player.headCollider.transform.position : player.transform.position;
            var flat = head - seatAnchor.position;
            flat.y *= 0.5f; // allow a bit of vertical lenience
            return flat.magnitude <= activationRadius;
        }

        /// <summary>True if any other networked player has claimed the throne.</summary>
        public bool IsRemoteSeated()
        {
            var all = Object.FindObjectsByType<NetworkGorillaAppearance>(FindObjectsSortMode.None);
            foreach (var a in all)
            {
                if (a == null || a.Object == null) continue;
                if (a.HasStateAuthority) continue; // our own avatar; the local flag already covers us
                if (a.SeatedOnOutpostThrone) return true;
            }
            return false;
        }

        // -------------------------------------------------------------------- sit / stand
        private void SitDown(GorillaLocomotion.Player player)
        {
            isLocalSeated = true;
            LocalSeatState.SeatedOnOutpostThrone = true;
            preSitRigPosition = player.transform.position;
            preSitRigRotation = player.transform.rotation;
            preSitDisableMovement = player.disableMovement;
            player.disableMovement = true;

            // Teleport the rig so the headset ends up roughly at seat height facing forward of the chair.
            var seatPos = seatAnchor.position;
            var head = player.headCollider != null ? player.headCollider.transform : player.transform;
            // The rig root should sit below the head by the current head-above-rig delta so the head lands at seat height.
            float headAboveRig = head.position.y - player.transform.position.y;
            var target = new Vector3(seatPos.x, seatPos.y + seatHeight - headAboveRig, seatPos.z);
            RigTeleport(player, target, Quaternion.LookRotation(transform.forward, Vector3.up));

            MiningFeedback.Play(MiningSound.Chime, seatPos, 0.6f, 1.2f);
            MiningFeedback.HapticBoth(0.4f, 0.1f);
            SetPromptAlpha(0f);
        }

        private void StandUp(GorillaLocomotion.Player player)
        {
            RestoreLocomotion();
            // Drop the player just in front of the chair rather than back at the pre-sit spot, so they land in a
            // sensible place if the Gorilla rig was locked to the chair's local space.
            var head = player.headCollider != null ? player.headCollider.transform : player.transform;
            float headAboveRig = head.position.y - player.transform.position.y;
            var standPos = standAnchor != null ? standAnchor.position : seatAnchor.position + transform.forward * standForwardOffset;
            var target = new Vector3(standPos.x, standPos.y - headAboveRig + 0.1f, standPos.z);
            RigTeleport(player, target, preSitRigRotation);

            MiningFeedback.Play(MiningSound.Click, standPos, 0.5f);
        }

        private void RestoreLocomotion()
        {
            var player = GorillaLocomotion.Player.Instance;
            isLocalSeated = false;
            LocalSeatState.SeatedOnOutpostThrone = false;
            if (player != null) player.disableMovement = preSitDisableMovement;
        }

        private void HoldSeatedPose(GorillaLocomotion.Player player)
        {
            // While seated, keep the rig pinned so the player can't be pushed off by any residual velocity.
            var seatPos = seatAnchor.position;
            var head = player.headCollider != null ? player.headCollider.transform : player.transform;
            float headAboveRig = head.position.y - player.transform.position.y;
            var target = new Vector3(seatPos.x, seatPos.y + seatHeight - headAboveRig, seatPos.z);
            // Only re-teleport if we've drifted noticeably — avoids fighting the headset's local-space tracking every frame.
            if ((player.transform.position - target).sqrMagnitude > 0.04f)
                player.transform.position = target;
        }

        private static void RigTeleport(GorillaLocomotion.Player player, Vector3 position, Quaternion rotation)
        {
            // Mirrors the logic in PlayerHealth.TeleportTo without requiring that component to exist.
            var body = player.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.position = position;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            var offset = position - player.transform.position;
            player.transform.SetPositionAndRotation(position, rotation);
            if (player.leftHandFollower != null) player.leftHandFollower.position += offset;
            if (player.rightHandFollower != null) player.rightHandFollower.position += offset;
            Physics.SyncTransforms();
            player.InitializeValues();
        }

        // -------------------------------------------------------------------- prompt visuals
        private void ApplyPromptVisuals(GorillaLocomotion.Player player)
        {
            if (promptRoot == null) return;
            bool visible = promptAlpha > 0.005f;
            if (promptRoot.gameObject.activeSelf != visible) promptRoot.gameObject.SetActive(visible);
            if (!visible) return;

            var head = player.headCollider != null ? player.headCollider.transform : player.transform;
            var at = seatAnchor.position + Vector3.up * promptHeight;
            promptRoot.position = at;
            // Billboard: continuously LookAt the player's eyes regardless of their angle.
            var toHead = at - head.position;
            if (toHead.sqrMagnitude > 1e-4f)
                promptRoot.rotation = Quaternion.LookRotation(toHead.normalized, Vector3.up);

            float s = Mathf.SmoothStep(0.4f, 1f, promptAlpha);
            promptRoot.localScale = Vector3.one * s;
            foreach (var r in promptRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                var c = promptColor * (0.7f + Mathf.Sin(Time.time * 4f) * 0.25f);
                block.SetColor(EmissionId, c * promptAlpha);
                block.SetColor(BaseColorId, new Color(promptColor.r, promptColor.g, promptColor.b, promptAlpha));
                r.SetPropertyBlock(block);
            }
            if (promptLabel != null)
            {
                var c = promptLabel.color;
                c.a = promptAlpha;
                promptLabel.color = c;
            }
        }

        private void SetPromptAlpha(float a)
        {
            promptAlpha = Mathf.Clamp01(a);
            if (promptRoot != null && !Mathf.Approximately(a, 0f))
                promptRoot.gameObject.SetActive(true);
            else if (promptRoot != null)
                promptRoot.gameObject.SetActive(false);
        }

        // -------------------------------------------------------------------- construction
        private void BuildChair()
        {
            // Root scale
            transform.localScale = Vector3.one * chairScale;

            // Plinth / base (the only collider on the whole fixture, to stand on while deciding to sit).
            var plinth = MakePrimitive(PrimitiveType.Cylinder, "Plinth", transform,
                new Vector3(0f, 0.15f, 0f), Quaternion.identity,
                new Vector3(1.6f, 0.18f, 1.6f), frameColor * 0.7f, keepCollider: true);
            plinth.layer = 0;
            var plinthEdge = MakePrimitive(PrimitiveType.Cylinder, "PlinthEdge", plinth.transform,
                new Vector3(0f, 1.05f, 0f), Quaternion.identity,
                new Vector3(1.08f, 0.14f, 1.08f), accentColor);
            MakeEmissive(plinthEdge, accentColor, 0.9f);

            // Seat cushion.
            var seat = MakePrimitive(PrimitiveType.Cube, "Seat", transform,
                new Vector3(0f, 0.52f, 0f), Quaternion.identity,
                new Vector3(0.95f, 0.22f, 0.9f), cushionColor);
            // Seat trim
            MakePrimitive(PrimitiveType.Cube, "SeatTrim", seat.transform,
                new Vector3(0f, -0.52f, 0f), Quaternion.identity,
                new Vector3(1.05f, 0.14f, 1.1f), frameColor);

            // Backrest.
            var back = MakePrimitive(PrimitiveType.Cube, "Backrest", transform,
                new Vector3(0f, 1.18f, -0.42f), Quaternion.identity,
                new Vector3(1.1f, 1.6f, 0.15f), cushionColor);
            MakePrimitive(PrimitiveType.Cube, "BackFrame", back.transform,
                new Vector3(0f, 0f, -0.6f), Quaternion.identity,
                new Vector3(1.05f, 1.02f, 0.45f), frameColor);

            // Ornate top crown of the backrest.
            var crown = MakePrimitive(PrimitiveType.Cube, "Crown", transform,
                new Vector3(0f, 2.06f, -0.52f), Quaternion.identity,
                new Vector3(1.3f, 0.3f, 0.3f), frameColor);
            MakePrimitive(PrimitiveType.Sphere, "CrownGem", crown.transform,
                new Vector3(0f, 1.1f, 0.0f), Quaternion.identity,
                new Vector3(0.45f, 0.45f, 0.45f), accentColor);
            var crownGem = crown.transform.Find("CrownGem").gameObject;
            MakeEmissive(crownGem, accentColor, 1.6f);

            // Armrests (left/right)
            for (int side = -1; side <= 1; side += 2)
            {
                var arm = MakePrimitive(PrimitiveType.Cube, "Armrest" + side, transform,
                    new Vector3(side * 0.6f, 0.8f, -0.05f), Quaternion.identity,
                    new Vector3(0.18f, 0.18f, 0.9f), frameColor);
                MakePrimitive(PrimitiveType.Sphere, "ArmCap" + side, arm.transform,
                    new Vector3(0f, 0f, 0.55f), Quaternion.identity,
                    new Vector3(1.6f, 1.6f, 1.6f), accentColor);
                MakePrimitive(PrimitiveType.Cube, "ArmSupport" + side, transform,
                    new Vector3(side * 0.6f, 0.48f, 0.28f), Quaternion.identity,
                    new Vector3(0.14f, 0.5f, 0.14f), frameColor);
            }

            // Four legs with ornate feet.
            for (int i = 0; i < 4; i++)
            {
                float x = ((i & 1) == 0 ? -1f : 1f) * 0.42f;
                float z = ((i & 2) == 0 ? -1f : 1f) * 0.4f;
                MakePrimitive(PrimitiveType.Cube, "Leg" + i, transform,
                    new Vector3(x, 0.32f, z), Quaternion.identity,
                    new Vector3(0.14f, 0.5f, 0.14f), frameColor);
                MakePrimitive(PrimitiveType.Sphere, "Foot" + i, transform,
                    new Vector3(x, 0.14f, z), Quaternion.identity,
                    new Vector3(0.2f, 0.2f, 0.2f), accentColor);
            }

            // Seat anchor + stand anchor.
            var seatAnc = new GameObject("SeatAnchor").transform;
            seatAnc.SetParent(transform, false);
            seatAnc.localPosition = new Vector3(0f, 0.55f, 0f);
            seatAnchor = seatAnc;

            var standAnc = new GameObject("StandAnchor").transform;
            standAnc.SetParent(transform, false);
            standAnc.localPosition = new Vector3(0f, 0.15f, standForwardOffset);
            standAnchor = standAnc;
        }

        private void BuildPrompt()
        {
            promptRoot = new GameObject("Y Prompt").transform;
            promptRoot.SetParent(transform, false);
            promptRoot.localPosition = new Vector3(0f, promptHeight, 0f);
            promptRoot.gameObject.SetActive(false);

            // Soft glowing ring (billboarded disk of a flattened sphere).
            var halo = MakePrimitive(PrimitiveType.Sphere, "Halo", promptRoot,
                Vector3.zero, Quaternion.identity,
                new Vector3(0.55f, 0.55f, 0.08f), promptColor);
            MakeEmissive(halo, promptColor, 1.5f);
            promptRenderers.Add(halo.GetComponent<Renderer>());

            // Inner solid disc.
            var disc = MakePrimitive(PrimitiveType.Sphere, "Disc", promptRoot,
                new Vector3(0f, 0f, -0.03f), Quaternion.identity,
                new Vector3(0.36f, 0.36f, 0.05f), new Color(0.04f, 0.06f, 0.12f));
            promptRenderers.Add(disc.GetComponent<Renderer>());

            // The giant "Y" letter.
            var labelGo = new GameObject("YLabel");
            labelGo.transform.SetParent(promptRoot, false);
            labelGo.transform.localPosition = new Vector3(0f, 0f, -0.06f);
            labelGo.transform.localScale = Vector3.one;
            var tmp = labelGo.AddComponent<TextMeshPro>();
            tmp.text = "Y";
            tmp.fontSize = 6f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = new Color(promptColor.r, promptColor.g, promptColor.b, 1f);
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            var mr = tmp.GetComponent<MeshRenderer>();
            if (mr != null) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            promptLabel = tmp;

            // A subtle tag below reading "Sit".
            var sitGo = new GameObject("SitHint");
            sitGo.transform.SetParent(promptRoot, false);
            sitGo.transform.localPosition = new Vector3(0f, -0.38f, -0.05f);
            var sitLabel = sitGo.AddComponent<TextMeshPro>();
            sitLabel.text = "Press to Sit";
            sitLabel.fontSize = 1.5f;
            sitLabel.alignment = TextAlignmentOptions.Center;
            sitLabel.fontStyle = FontStyles.Bold;
            sitLabel.color = new Color(1f, 1f, 1f, 0.8f);
        }

        private static GameObject MakePrimitive(PrimitiveType type, string name, Transform parent,
            Vector3 localPos, Quaternion localRot, Vector3 localScale, Color color, bool keepCollider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (!keepCollider)
            {
                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                var mat = new Material(r.sharedMaterial != null ? r.sharedMaterial.shader : Shader.Find("Standard"));
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
                mat.color = color;
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            return go;
        }

        private static void MakeEmissive(GameObject go, Color color, float strength)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null || r.sharedMaterial == null) return;
            var mat = r.sharedMaterial;
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", color * strength);
            mat.EnableKeyword("_EMISSION");
        }
    }
}
