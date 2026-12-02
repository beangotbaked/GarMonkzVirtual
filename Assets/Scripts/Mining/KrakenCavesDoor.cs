namespace GarMonkz.Mining
{
    using System.Collections;
    using System.Collections.Generic;
    using GarMonkz.Shop;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// The massive, chained Kraken Caves Door sealed under Zone 6's end platform. The door is held shut by two
    /// heavy crossed metal chains and a huge ornate padlock. The player can only open it by:
    ///   1) Selling 50+ ores harvested from Zones 1-5 (combined)
    ///   2) Selling 25+ ores harvested from Zone 6
    ///   3) Having at least $10,000 cash
    ///   4) Forging the <see cref="OreForgedKrakenKey"/> at the Shop inside the mines ($10,000)
    ///   5) Bringing the key up to the padlock
    ///
    /// Attach this to a GameObject with a BoxCollider trigger (the trigger is the sense-the-key / sense-the-player
    /// zone just in front of the door). The visual door, chains and padlock are built procedurally at Start so the
    /// door can be dropped into Zone 6 without needing authored meshes.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class KrakenCavesDoor : MonoBehaviour
    {
        [Header("Door placement under the Zone 6 end platform")]
        [Tooltip("World-space Transform of the final platform at the end of Zone 6. If set, the door anchors below " +
                 "it with a traversable tunnel approach carved out beneath. Leave null to keep the door's authored pose.")]
        [SerializeField] private Transform zone6EndPlatform;
        [Tooltip("How far below the end platform the top of the door sits (metres).")]
        [SerializeField] private float platformDropHeight = 6f;
        [Tooltip("Lateral offset from the platform's centre toward the tunnel mouth.")]
        [SerializeField] private Vector3 doorOffsetFromPlatform = new Vector3(0f, -6f, 2.5f);

        [Header("Door size")]
        [SerializeField] private float doorWidth  = 10f;
        [SerializeField] private float doorHeight = 12f;
        [SerializeField] private float doorThickness = 0.9f;

        [Header("Materials")]
        [SerializeField] private Color doorStone = new Color(0.22f, 0.21f, 0.23f);
        [SerializeField] private Color doorStoneDark = new Color(0.14f, 0.13f, 0.15f);
        [SerializeField] private Color chainMetal = new Color(0.28f, 0.27f, 0.3f);
        [SerializeField] private Color padlockBrass = new Color(0.72f, 0.56f, 0.18f);
        [SerializeField] private Color runeGlow = new Color(0.25f, 0.95f, 1f);

        [Header("Open animation")]
        [SerializeField] private Vector3 openOffset = new Vector3(0f, 6.5f, 0f);
        [SerializeField] private float openDuration = 3.2f;

        [Header("UI + audio")]
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private TMP_Text progressText;
        [SerializeField] private AudioSource doorAudio;
        [SerializeField] private AudioClip unlockClip;
        [SerializeField] private AudioClip lockedClip;
        [SerializeField] private float lockedHintCooldown = 3f;

        [Header("Key approach")]
        [Tooltip("Distance from the padlock within which an active Ore-Forged Kraken Key triggers the unlock sequence.")]
        [SerializeField] private float keyActivationRange = 1.1f;

        [Header("Tunnel approach (built under the platform)")]
        [SerializeField] private bool buildApproachTunnel = true;
        [Tooltip("Width of the tunnel carved out under the end platform.")]
        [SerializeField] private float tunnelWidth = 4.5f;
        [Tooltip("Height of the tunnel.")]
        [SerializeField] private float tunnelHeight = 3.2f;
        [Tooltip("How far the tunnel extends from the platform to the door.")]
        [SerializeField] private float tunnelDepth = 7f;

        // --- runtime state ---
        private bool isOpen;
        private Vector3 closedPosition;
        private Vector3 openPosition;
        private float lastLockedHint = float.NegativeInfinity;
        private float lastKeySense = float.NegativeInfinity;

        private Transform doorMesh;          // the two slabs together move/slide/rotate
        private Transform padlockRoot;
        private Transform[] chainRoots;      // the two crossed chains
        private readonly List<Renderer> runeRenderers = new List<Renderer>();
        private MaterialPropertyBlock block;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        private void Start()
        {
            block = new MaterialPropertyBlock();

            // Position under the Zone 6 end platform (only if assigned — otherwise respect the authored pose).
            if (zone6EndPlatform == null && Zone6EndPlatformAnchor.Instance != null)
                zone6EndPlatform = Zone6EndPlatformAnchor.Instance.transform;
            if (zone6EndPlatform != null)
            {
                transform.position = zone6EndPlatform.position + zone6EndPlatform.TransformVector(doorOffsetFromPlatform)
                                    + Vector3.down * platformDropHeight;
                // Face along the platform's forward, so the door mouth looks back toward the tunnel approach.
                var flat = Vector3.ProjectOnPlane(zone6EndPlatform.forward, Vector3.up);
                if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
                transform.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
            }

            BuildDoor();
            if (buildApproachTunnel) BuildApproachTunnel();

            closedPosition = doorMesh != null ? doorMesh.localPosition : Vector3.zero;
            openPosition   = closedPosition + openOffset;

            // Already opened on a previous session for this player.
            isOpen = SoldOreTracker.Instance != null && SoldOreTracker.Instance.KeyConsumed;
            if (isOpen) SnapOpen();

            if (SoldOreTracker.Instance != null) SoldOreTracker.Instance.Changed += RefreshStatus;
            if (PlayerEconomyManager.Instance != null) PlayerEconomyManager.Instance.Changed += RefreshStatus;

            RefreshStatus();
        }

        private void OnDestroy()
        {
            if (SoldOreTracker.Instance != null) SoldOreTracker.Instance.Changed -= RefreshStatus;
            if (PlayerEconomyManager.Instance != null) PlayerEconomyManager.Instance.Changed -= RefreshStatus;
        }

        private void Update()
        {
            if (runeRenderers.Count > 0 && !isOpen)
            {
                float k = 1f + Mathf.Sin(Time.time * 1.6f) * 0.45f;
                foreach (var r in runeRenderers)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(block);
                    block.SetColor(EmissionId, runeGlow * k);
                    r.SetPropertyBlock(block);
                }
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (isOpen) return;

            // A held Kraken Key brought up to the padlock trips the unlock sequence.
            var key = other.GetComponentInParent<OreForgedKrakenKey>();
            if (key != null && !key.WasConsumed)
            {
                if (SoldOreTracker.Instance != null && SoldOreTracker.Instance.QuotasMet)
                {
                    StartCoroutine(UnlockWithKey(key));
                    return;
                }
            }

            if (!LocalPlayerUtil.IsLocalPlayer(other)) return;
            if (Time.time - lastLockedHint > lockedHintCooldown)
            {
                lastLockedHint = Time.time;
                ShowLockedHint();
            }
        }

        private void OnTriggerStay(Collider other)
        {
            if (isOpen) return;
            var key = other.GetComponentInParent<OreForgedKrakenKey>();
            if (key == null || key.WasConsumed) return;
            // Re-check in case the player edged the key up to the lock after entering with empty hands.
            if (Time.time - lastKeySense < 0.5f) return;
            lastKeySense = Time.time;
            if (SoldOreTracker.Instance != null && SoldOreTracker.Instance.QuotasMet &&
                Vector3.Distance(key.transform.position, PadlockWorldPosition()) < keyActivationRange)
            {
                StartCoroutine(UnlockWithKey(key));
            }
        }

        private Vector3 PadlockWorldPosition() => padlockRoot != null ? padlockRoot.position : transform.position;

        // ---------------------------------------------------- unlock sequence

        private IEnumerator UnlockWithKey(OreForgedKrakenKey key)
        {
            if (isOpen) yield break;
            isOpen = true;
            if (SoldOreTracker.Instance != null) SoldOreTracker.Instance.MarkKeyConsumed();

            FloatingPopup.Show(
                "<color=#FFD700>ORE-FORGED KRAKEN KEY ACCEPTED</color>",
                PadlockWorldPosition() + Vector3.up * 0.3f,
                new Color(1f, 0.84f, 0.2f), 0.09f, 3f);

            if (doorAudio != null && unlockClip != null) { doorAudio.clip = unlockClip; doorAudio.Play(); }
            MiningFeedback.Play(MiningSound.Chime, PadlockWorldPosition(), 1f);
            MiningFeedback.HapticBoth(0.9f, 0.25f);

            // Hand the key off to its consume animation.
            key.ConsumeOnDoor();

            // Padlock snaps open and falls.
            yield return StartCoroutine(PadlockSnapOpen());
            // Chains fall / retract away.
            yield return StartCoroutine(ChainsFallAway());
            // Door slides upward.
            MiningFeedback.Play(MiningSound.Rumble, transform.position, 1f);
            yield return StartCoroutine(DoorOpen());

            FloatingPopup.Show(
                "<color=#FF6B00>THE KRAKEN CAVES OPEN!</color>",
                transform.position + Vector3.up * 1f,
                new Color(1f, 0.42f, 0f), 0.12f, 4f);

            RefreshStatus();
        }

        private IEnumerator PadlockSnapOpen()
        {
            if (padlockRoot == null) yield break;
            var shackle = padlockRoot.Find("Shackle");
            MiningFeedback.Play(MiningSound.Click, PadlockWorldPosition(), 1.2f, 0.9f);
            if (shackle != null)
            {
                var start = shackle.localPosition;
                var end = start + new Vector3(0f, 0.22f, 0f);
                var startRot = shackle.localRotation;
                var endRot = Quaternion.AngleAxis(42f, Vector3.right) * startRot;
                for (float t = 0f; t < 0.45f; t += Time.deltaTime)
                {
                    float k = Mathf.SmoothStep(0f, 1f, t / 0.45f);
                    shackle.localPosition = Vector3.Lerp(start, end, k);
                    shackle.localRotation = Quaternion.Slerp(startRot, endRot, k);
                    yield return null;
                }
            }
            MiningFeedback.Play(MiningSound.Clunk, PadlockWorldPosition(), 1f);
            yield return new WaitForSeconds(0.1f);

            // Drop the padlock to the ground.
            var startPos = padlockRoot.localPosition;
            float fallTime = 0.8f;
            for (float t = 0f; t < fallTime; t += Time.deltaTime)
            {
                float k = t / fallTime;
                padlockRoot.localPosition = startPos + Vector3.down * (doorHeight * 0.5f * k * k);
                padlockRoot.localRotation *= Quaternion.AngleAxis(240f * Time.deltaTime * (0.4f + k), Vector3.forward);
                yield return null;
            }
            padlockRoot.gameObject.SetActive(false);
        }

        private IEnumerator ChainsFallAway()
        {
            if (chainRoots == null || chainRoots.Length == 0) yield break;
            MiningFeedback.Play(MiningSound.Shatter, transform.position, 0.9f);
            float dropTime = 1.1f;
            for (float t = 0f; t < dropTime; t += Time.deltaTime)
            {
                float k = t / dropTime;
                foreach (var c in chainRoots)
                {
                    if (c == null) continue;
                    c.localPosition += Vector3.down * (Time.deltaTime * (0.4f + 1.1f * k));
                    c.localRotation *= Quaternion.AngleAxis(60f * Time.deltaTime, Vector3.forward);
                    var s = c.localScale;
                    c.localScale = new Vector3(s.x, s.y, Mathf.Max(0.001f, s.z - Time.deltaTime * 0.9f));
                }
                yield return null;
            }
            foreach (var c in chainRoots) if (c != null) c.gameObject.SetActive(false);
        }

        private IEnumerator DoorOpen()
        {
            if (doorMesh == null) yield break;
            float elapsed = 0f;
            while (elapsed < openDuration)
            {
                elapsed += Time.deltaTime;
                doorMesh.localPosition = Vector3.Lerp(closedPosition, openPosition,
                    Mathf.SmoothStep(0f, 1f, elapsed / openDuration));
                yield return null;
            }
            doorMesh.localPosition = openPosition;
        }

        private void SnapOpen()
        {
            if (doorMesh != null) doorMesh.localPosition = openPosition;
            if (padlockRoot != null) padlockRoot.gameObject.SetActive(false);
            if (chainRoots != null) foreach (var c in chainRoots) if (c != null) c.gameObject.SetActive(false);
        }

        // ---------------------------------------------------- UI

        private void ShowLockedHint()
        {
            if (doorAudio != null && lockedClip != null)
            {
                doorAudio.clip = lockedClip;
                doorAudio.Play();
            }

            string hint = BuildRequirementText();
            FloatingPopup.Show(
                "<color=#FF4444>SEALED</color>\n<size=70%>" + hint + "</size>",
                transform.position + Vector3.up * 0.6f,
                new Color(1f, 0.3f, 0.2f), 0.08f, 3f);
        }

        private string BuildRequirementText()
        {
            var sold = SoldOreTracker.Instance;
            var econ = PlayerEconomyManager.Instance;
            if (sold == null) return "???";

            int lower = sold.SoldLowerZones;
            int z6 = sold.SoldZone6;
            int money = econ != null ? econ.Money : 0;

            if (sold.KeyForged)
                return "Bring the Ore-Forged Kraken Key to the padlock.";

            var sb = new System.Text.StringBuilder();
            sb.Append(lower >= SoldOreTracker.LowerZonesQuota
                ? "<color=#7CFC00>✓ Sold ores Z1-5 (" + lower + "/" + SoldOreTracker.LowerZonesQuota + ")</color>\n"
                : "<color=#FF8A7A>✗ Sell " + (SoldOreTracker.LowerZonesQuota - lower) + " more Zone 1-5 ores</color>\n");
            sb.Append(z6 >= SoldOreTracker.Zone6Quota
                ? "<color=#7CFC00>✓ Sold ores Z6 (" + z6 + "/" + SoldOreTracker.Zone6Quota + ")</color>\n"
                : "<color=#FF8A7A>✗ Sell " + (SoldOreTracker.Zone6Quota - z6) + " more Zone 6 ores</color>\n");
            sb.Append(money >= SoldOreTracker.KrakenKeyCost
                ? "<color=#7CFC00>✓ Cash $" + money.ToString("N0") + "</color>\n"
                : "<color=#FF8A7A>✗ Need $" + (SoldOreTracker.KrakenKeyCost - money).ToString("N0") + " more cash</color>\n");
            sb.Append("<color=#FFD700>Forge the Ore-Forged Kraken Key at the Shop inside the mines.</color>");
            return sb.ToString();
        }

        private void RefreshStatus()
        {
            var sold = SoldOreTracker.Instance;

            if (isOpen)
            {
                if (statusText   != null) statusText.text   = "<color=#7CFC00>OPEN</color>";
                if (progressText != null) progressText.text = "";
                return;
            }

            if (statusText != null)
            {
                statusText.text = sold != null && sold.KeyForged
                    ? "<color=#FFD700>Present the Ore-Forged Key!</color>"
                    : "<color=#FF5555>LOCKED</color>";
            }

            if (progressText != null) progressText.text = BuildRequirementText();
        }

        // ---------------------------------------------------- procedural build

        /// <summary>Assembles the two-slab stone door, crossed chains and ornate padlock as children of this object.</summary>
        private void BuildDoor()
        {
            doorMesh = new GameObject("DoorMesh").transform;
            doorMesh.SetParent(transform, false);

            // Door frame around the opening.
            BuildFrame(transform);

            // Two slabs that split apart when open (they ride up together in this version).
            float halfW = doorWidth * 0.5f;
            var leftSlab = CreateCube("LeftSlab", doorMesh,
                new Vector3(-halfW * 0.5f, doorHeight * 0.5f, 0f),
                Quaternion.identity,
                new Vector3(halfW - 0.05f, doorHeight, doorThickness),
                doorStone);
            var rightSlab = CreateCube("RightSlab", doorMesh,
                new Vector3( halfW * 0.5f, doorHeight * 0.5f, 0f),
                Quaternion.identity,
                new Vector3(halfW - 0.05f, doorHeight, doorThickness),
                doorStone);

            // Central seam strip.
            CreateCube("CenterSeam", doorMesh,
                new Vector3(0f, doorHeight * 0.5f, 0f),
                Quaternion.identity,
                new Vector3(0.15f, doorHeight, doorThickness * 1.05f),
                doorStoneDark);

            // Decorative Kraken runes glowing through the slabs (5 glowing nodes per slab).
            foreach (var slab in new[] { leftSlab, rightSlab })
            {
                for (int i = 0; i < 5; i++)
                {
                    float y = Mathf.Lerp(-0.35f, 0.35f, (i + 0.5f) / 5f);
                    var rune = CreateCube("Rune" + i, slab.transform,
                        new Vector3(0f, y, 0.52f),
                        Quaternion.AngleAxis(25f + i * 15f, Vector3.forward),
                        new Vector3(0.18f, 0.08f, 0.06f),
                        runeGlow);
                    MakeEmissive(rune, runeGlow, 2.5f);
                    runeRenderers.Add(rune.GetComponent<Renderer>());
                }
            }

            // Two heavy crossed chains across the door slabs.
            chainRoots = new Transform[2];
            chainRoots[0] = BuildCrossedChain("ChainA",  30f);
            chainRoots[1] = BuildCrossedChain("ChainB", -30f);

            // Ornate padlock mounted in the center.
            padlockRoot = BuildPadlock();
        }

        private void BuildFrame(Transform parent)
        {
            float halfW = doorWidth * 0.5f;
            float h = doorHeight;
            float t = doorThickness * 1.15f;
            CreateCube("Frame_Top",    parent, new Vector3(0f, h + 0.45f, 0f), Quaternion.identity,
                new Vector3(doorWidth + 1.5f, 0.9f, t), doorStoneDark);
            CreateCube("Frame_Left",   parent, new Vector3(-halfW - 0.5f, h * 0.5f, 0f), Quaternion.identity,
                new Vector3(1.1f, h + 1f, t), doorStoneDark);
            CreateCube("Frame_Right",  parent, new Vector3( halfW + 0.5f, h * 0.5f, 0f), Quaternion.identity,
                new Vector3(1.1f, h + 1f, t), doorStoneDark);
            CreateCube("Frame_Bottom", parent, new Vector3(0f, -0.1f, 0f), Quaternion.identity,
                new Vector3(doorWidth + 1.5f, 0.3f, t), doorStoneDark);

            // Four corner Kraken-tentacle brackets.
            for (int i = 0; i < 4; i++)
            {
                float sx = (i == 0 || i == 2) ? -1f : 1f;
                float sy = (i < 2) ? 1f : 0f;
                float x = sx * (halfW + 0.3f);
                float y = sy > 0 ? h + 0.2f : 0.3f;
                CreateCube("FrameBoss" + i, parent,
                    new Vector3(x, y, t * 0.6f),
                    Quaternion.AngleAxis(sx * sy * 45f, Vector3.forward),
                    new Vector3(1.1f, 1.1f, 0.5f), padlockBrass);
            }
        }

        private Transform BuildCrossedChain(string name, float diagonalAngleDegrees)
        {
            // Chain path across the door surface, slightly in front of the slabs.
            var root = new GameObject(name).transform;
            root.SetParent(doorMesh, false);
            root.localPosition = new Vector3(0f, doorHeight * 0.5f, -doorThickness * 0.55f);

            float length = Mathf.Sqrt(doorWidth * doorWidth + doorHeight * doorHeight) * 1.02f;
            int linkCount = Mathf.Max(18, Mathf.RoundToInt(length / 0.35f));
            float step = length / linkCount;
            var axis = Quaternion.AngleAxis(diagonalAngleDegrees, Vector3.forward) * Vector3.right;
            var start = -axis * (length * 0.5f);
            for (int i = 0; i < linkCount; i++)
            {
                var pos = start + axis * (step * (i + 0.5f));
                var link = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                link.name = "Link" + i;
                Destroy(link.GetComponent<Collider>());
                link.transform.SetParent(root, false);
                link.transform.localPosition = pos;
                // Alternate link rotation so the chain reads as interlocked rings, not a straight tube.
                bool alt = (i & 1) == 0;
                link.transform.localRotation = Quaternion.AngleAxis(diagonalAngleDegrees + (alt ? 0f : 90f), Vector3.forward)
                                              * Quaternion.AngleAxis(90f, Vector3.right);
                link.transform.localScale = new Vector3(0.28f, 0.26f, 0.28f);
                Paint(link, chainMetal);
            }
            return root;
        }

        private Transform BuildPadlock()
        {
            var root = new GameObject("Padlock").transform;
            root.SetParent(doorMesh, false);
            root.localPosition = new Vector3(0f, doorHeight * 0.5f, -doorThickness * 0.6f - 0.35f);

            // Body
            var body = CreateCube("Body", root, Vector3.zero, Quaternion.identity,
                new Vector3(2.2f, 2.6f, 1.1f), padlockBrass);
            // Darker edge
            CreateCube("BodyEdge", body.transform, new Vector3(0f, 0f, 0.46f), Quaternion.identity,
                new Vector3(0.95f, 0.95f, 0.08f), doorStoneDark);

            // Keyhole
            var hole = CreateCube("Keyhole", body.transform, new Vector3(0f, -0.1f, 0.5f), Quaternion.identity,
                new Vector3(0.18f, 0.38f, 0.1f), Color.black);
            CreateCube("KeyholeRound", hole.transform, new Vector3(0f, 0.6f, 0f), Quaternion.identity,
                new Vector3(1.6f, 0.45f, 1f), Color.black);

            // Ornate boss ring around the keyhole.
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI * 2f / 12f;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                CreateCube("BossPin" + i, body.transform,
                    new Vector3(ca * 0.44f, -0.08f + sa * 0.44f, 0.49f),
                    Quaternion.AngleAxis(a * Mathf.Rad2Deg, Vector3.forward),
                    new Vector3(0.13f, 0.04f, 0.04f),
                    runeGlow);
            }

            // Shackle (U-shaped loop) — the left/right arms + top curve approximated with 3 cubes.
            var shackle = new GameObject("Shackle").transform;
            shackle.SetParent(root, false);
            shackle.localPosition = new Vector3(0f, 1.3f, 0f);
            CreateCube("ShackleLeft",  shackle, new Vector3(-0.68f, 0.45f, 0f), Quaternion.identity,
                new Vector3(0.28f, 1.3f, 0.28f), chainMetal);
            CreateCube("ShackleRight", shackle, new Vector3( 0.68f, 0.45f, 0f), Quaternion.identity,
                new Vector3(0.28f, 1.3f, 0.28f), chainMetal);
            CreateCube("ShackleTop",   shackle, new Vector3( 0f, 1.08f, 0f), Quaternion.identity,
                new Vector3(1.68f, 0.28f, 0.28f), chainMetal);

            // Decorative Kraken eye accent on the top of the body.
            var eye = CreateCube("Eye", body.transform, new Vector3(0f, 0.55f, 0.55f),
                Quaternion.AngleAxis(45f, Vector3.forward),
                new Vector3(0.2f, 0.2f, 0.08f), runeGlow);
            MakeEmissive(eye, runeGlow, 2f);
            runeRenderers.Add(eye.GetComponent<Renderer>());

            return root;
        }

        private void BuildApproachTunnel()
        {
            // A simple tunnel floor and framing in front of the door so the player can drop down from the end
            // platform and walk straight up to the padlock.
            var tunnel = new GameObject("TunnelApproach").transform;
            tunnel.SetParent(transform, false);
            tunnel.localPosition = new Vector3(0f, 0f, -doorThickness * 0.5f - tunnelDepth * 0.5f);

            // Floor
            CreateCube("TunnelFloor", tunnel,
                new Vector3(0f, -0.15f, 0f), Quaternion.identity,
                new Vector3(tunnelWidth, 0.3f, tunnelDepth), doorStoneDark);
            // Ceiling
            CreateCube("TunnelCeiling", tunnel,
                new Vector3(0f, tunnelHeight + 0.15f, 0f), Quaternion.identity,
                new Vector3(tunnelWidth, 0.3f, tunnelDepth), doorStoneDark);
            // Side walls
            CreateCube("TunnelWallL", tunnel,
                new Vector3(-tunnelWidth * 0.5f - 0.15f, tunnelHeight * 0.5f, 0f), Quaternion.identity,
                new Vector3(0.3f, tunnelHeight, tunnelDepth), doorStoneDark);
            CreateCube("TunnelWallR", tunnel,
                new Vector3( tunnelWidth * 0.5f + 0.15f, tunnelHeight * 0.5f, 0f), Quaternion.identity,
                new Vector3(0.3f, tunnelHeight, tunnelDepth), doorStoneDark);

            // Pair of lantern sconces glowing along the walls, to lead the eye to the door.
            for (int i = 0; i < 4; i++)
            {
                float z = Mathf.Lerp(-tunnelDepth * 0.4f, tunnelDepth * 0.4f, (i % 2 == 0 ? 0.25f : 0.75f));
                float x = (i < 2 ? -1f : 1f) * tunnelWidth * 0.48f;
                var sconce = CreateCube("Sconce" + i, tunnel,
                    new Vector3(x, tunnelHeight * 0.75f, z), Quaternion.identity,
                    new Vector3(0.25f, 0.3f, 0.25f), padlockBrass);
                MakeEmissive(sconce, runeGlow, 1.6f);
                runeRenderers.Add(sconce.GetComponent<Renderer>());
            }
        }

        // ---------------------------------------------------- primitive helpers

        private static GameObject CreateCube(string name, Transform parent, Vector3 localPosition,
            Quaternion localRotation, Vector3 localScale, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = localScale;
            Paint(go, color);
            return go;
        }

        private static void Paint(GameObject go, Color color)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            var mat = new Material(r.sharedMaterial != null ? r.sharedMaterial.shader : Shader.Find("Standard"));
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            mat.color = color;
            r.sharedMaterial = mat;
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
