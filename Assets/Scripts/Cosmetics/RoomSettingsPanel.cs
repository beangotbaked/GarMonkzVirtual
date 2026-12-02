namespace GarMonkz.Cosmetics
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using GarMonkz.Mining;
    using GarMonkz.Networking;
    using GarMonkz.Shop;
    using GarMonkz.Wildlife;
    using TMPro;
    using UnityEngine;
    using UnityEngine.InputSystem;
    using UnityEngine.UI;

    /// <summary>
    /// Private Room-Code &amp; Settings panel (opened by <see cref="QuickMenuGesture"/>). Strictly local: it lives on the
    /// local Gorilla Rig side of the scene (never on the networked avatar), on the "LocalOnlyUI" layer (mirrors don't
    /// draw it either), so nobody else can see your screen or room codes.
    /// - VR keyboard for 4-letter room codes: JOIN (existing room only) / CREATE (new private room) / PUBLIC LOBBY.
    /// - Player list with per-player Mute toggles (mutes their voice source on this client only).
    /// - Music / Ambience and SFX volume sliders (saved).
    /// - Laser pointer from the right hand (LineRenderer + dot): aim and pull the right trigger to click / drag a slider.
    ///   Fingertip pokes work too. The beam is parented to the raw right controller (local space) and re-solved right
    ///   before rendering, so it never lags behind or drifts away from the hand.
    /// </summary>
    [DefaultExecutionOrder(1000)] // after GorillaLocomotion.Player has moved the rig this frame
    public class RoomSettingsPanel : MonoBehaviour
    {
        public const string LayerName = "LocalOnlyUI";
        private const float Scale = 0.001f;            // 1 canvas unit = 1 mm
        private static readonly Vector2 Size = new Vector2(1100f, 720f);
        private static readonly Color Cyan = new Color(0.3f, 0.9f, 1f);
        private static readonly Color Glass = new Color(0.02f, 0.05f, 0.09f, 0.6f);

        [SerializeField] private Material laserMaterial;
        [SerializeField] private float distance = 0.7f;

        private class Btn { public RectTransform rect; public Image bg; public TMP_Text label; public Action click; public Color baseColor; public bool interactable = true; }
        private class Sld { public RectTransform track; public RectTransform fill; public RectTransform knob; public TMP_Text value; public float v; public Action<float> change; }

        private readonly List<Btn> buttons = new List<Btn>();
        private readonly List<Sld> sliders = new List<Sld>();
        private RectTransform canvasRect;
        private TMP_Text status, footer, netStatus;
        private readonly TMP_Text[] slots = new TMP_Text[4];
        private readonly List<(TMP_Text name, Btn mute, NetworkGorillaAppearance who)> playerRows = new List<(TMP_Text, Btn, NetworkGorillaAppearance)>();
        private Btn joinBtn, createBtn, publicBtn, ownerTeleportBtn, teleportBackBtn, teleportSelectAllBtn, teleportClearBtn;
        private RectTransform teleportOverlay;
        private TMP_Text teleportStatus;
        private bool teleportOpen;

        /// <summary>One row in the Teleport tab's multi-select player list.</summary>
        private class TeleportPlayerRow { public Btn toggle; public TMP_Text label; public NetworkGorillaAppearance who; public bool selected; }
        private readonly List<TeleportPlayerRow> teleportPlayerRows = new List<TeleportPlayerRow>();
        /// <summary>Destination buttons on the Teleport tab, in <see cref="TeleportLocationInfo.Ordered"/> order.</summary>
        private readonly List<(TeleportLocation loc, Btn btn)> teleportDestButtons = new List<(TeleportLocation, Btn)>();

        /// <summary>Exact VR display name the Teleport tab is reserved for (trim + case-insensitive match).</summary>
        public const string OwnerName = "BeanGotBaked";
        /// <summary>True if the local player's saved VR display name matches <see cref="OwnerName"/>.</summary>
        public static bool IsOwner => string.Equals((CosmeticsSave.PlayerName ?? string.Empty).Trim(), OwnerName, StringComparison.OrdinalIgnoreCase);
        private string code = "";
        private string statusFlash; private float flashUntil;
        private readonly HashSet<int> muted = new HashSet<int>();

        private LineRenderer laser; private Transform dot; private float laserLength = 1.2f; private bool laserHit;
        private InputAction rightTrigger;
        private bool triggerWasDown; private Sld dragging; private Btn hovered;
        private readonly Dictionary<PokeTip, bool> tipDown = new Dictionary<PokeTip, bool>();
        private float nextRefresh;

        public static RoomSettingsPanel Instance { get; private set; }
        public bool IsOpen => canvasRect != null && canvasRect.gameObject.activeSelf;
        public string Code => code;
        public string StatusText => status != null ? status.text : "";
        public string NetworkReadout => netStatus != null ? netStatus.text : "";
        public bool LaserVisible => laser != null && laser.enabled;
        /// <summary>World-space end of the beam (the beam itself lives in the controller's local space).</summary>
        public Vector3 LaserEnd => laser != null ? (laser.useWorldSpace ? laser.GetPosition(1) : laser.transform.TransformPoint(laser.GetPosition(1))) : Vector3.zero;
        public int Clicks { get; private set; }
        public float MusicVolume => sliders.Count > 0 ? sliders[0].v : 1f;
        public float SfxVolume => sliders.Count > 1 ? sliders[1].v : 1f;
        public int PlayerRowCount => playerRows.Count(r => r.name.gameObject.activeSelf);

        /// <summary>Test hook: overrides the right trigger value (null = real controller).</summary>
        public static float? SimRightTrigger;

        // ------------------------------------------------------------------ build
        private void Awake()
        {
            Instance = this;
            Application.onBeforeRender += OnBeforeRender;
            rightTrigger = new InputAction("Panel Right Trigger", InputActionType.Value, expectedControlType: "Axis");
            rightTrigger.AddBinding("<XRController>{RightHand}/trigger"); rightTrigger.Enable();
            Build();
            ApplySavedVolumes();
            canvasRect.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            Application.onBeforeRender -= OnBeforeRender;
            rightTrigger?.Dispose();
            if (laser != null) Destroy(laser.gameObject);
        }

        /// <summary>Exact world-space ray of the right controller, read fresh from its tracked transform.</summary>
        private static Ray ControllerRay(Transform controller)
        {
            controller.GetPositionAndRotation(out var pos, out var rot);
            return new Ray(pos, rot * Vector3.forward);
        }

        /// <summary>Keeps the beam attached to the raw right controller (local space: origin 0, end forward * length).</summary>
        private void AttachLaser(Transform controller)
        {
            if (laser == null || controller == null || laser.transform.parent == controller) return;
            var t = laser.transform; t.SetParent(controller, false);
            t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; t.localScale = Vector3.one;
            laser.useWorldSpace = false;
        }

        /// <summary>Right before rendering: re-solve the beam length + dot from the controller's final pose this frame.</summary>
        private void OnBeforeRender()
        {
            if (laser == null || !laser.enabled || !IsOpen) return;
            var p = GorillaLocomotion.Player.Instance; if (p == null) return;
            var ray = ControllerRay(p.rightHandTransform);
            if (laserHit && new Plane(-canvasRect.forward, canvasRect.position).Raycast(ray, out float enter) && enter > 0f)
            {
                laserLength = enter;
                dot.position = ray.GetPoint(enter) - canvasRect.forward * 0.002f;
            }
            laser.SetPosition(0, Vector3.zero); laser.SetPosition(1, Vector3.forward * laserLength);
        }

        private static int UiLayer => Mathf.Max(0, LayerMask.NameToLayer(LayerName));

        private RectTransform Rect(string name, Transform parent, Vector2 pos, Vector2 size)
        {
            var g = new GameObject(name, typeof(RectTransform)); g.layer = UiLayer;
            var r = (RectTransform)g.transform; r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f); // top-left layout
            r.anchoredPosition = new Vector2(pos.x, -pos.y); r.sizeDelta = size;
            return r;
        }

        private Image Img(string name, Transform parent, Vector2 pos, Vector2 size, Color c)
        {
            var i = Rect(name, parent, pos, size).gameObject.AddComponent<Image>(); i.color = c; i.raycastTarget = false; return i;
        }

        private TMP_Text Txt(Transform parent, string text, Vector2 pos, Vector2 size, float fontSize, Color c, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, FontStyles style = FontStyles.Normal)
        {
            var t = Rect("Text", parent, pos, size).gameObject.AddComponent<TextMeshProUGUI>();
            t.text = text; t.fontSize = fontSize; t.color = c; t.alignment = align; t.fontStyle = style; t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Truncate;
            return t;
        }

        private Btn Button(Transform parent, string label, Vector2 pos, Vector2 size, Color c, Action click, float font = 26f)
        {
            var bg = Img("Button " + label, parent, pos, size, c);
            Img("Edge", bg.transform, new Vector2(0, size.y - 3f), new Vector2(size.x, 3f), new Color(1f, 1f, 1f, 0.18f));
            var t = Txt(bg.transform, label, new Vector2(6f, 0f), new Vector2(size.x - 12f, size.y), font, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            t.enableAutoSizing = true; t.fontSizeMax = font; t.fontSizeMin = font * 0.55f; // long labels shrink to fit
            var b = new Btn { rect = (RectTransform)bg.transform, bg = bg, label = t, click = click, baseColor = c };
            buttons.Add(b); return b;
        }

        private Sld Slider(Transform parent, string label, Vector2 pos, float width, Action<float> change)
        {
            Txt(parent, label, pos, new Vector2(300, 34), 24, new Color(0.8f, 0.92f, 1f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            var value = Txt(parent, "100%", pos + new Vector2(width - 100, 0), new Vector2(100, 34), 24, Cyan, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            var track = Img("Slider Track", parent, pos + new Vector2(0, 46), new Vector2(width, 18), new Color(1f, 1f, 1f, 0.12f));
            var fill = Img("Fill", track.transform, Vector2.zero, new Vector2(width, 18), new Color(Cyan.r, Cyan.g, Cyan.b, 0.75f));
            var knob = Img("Knob", track.transform, new Vector2(width - 14, -8), new Vector2(28, 34), Color.white);
            var s = new Sld { track = (RectTransform)track.transform, fill = (RectTransform)fill.transform, knob = (RectTransform)knob.transform, value = value, change = change, v = 1f };
            sliders.Add(s); return s;
        }

        private void Build()
        {
            var cgo = new GameObject("Room & Settings Panel", typeof(RectTransform)); cgo.layer = UiLayer;
            cgo.transform.SetParent(transform, false);
            var canvas = cgo.AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.sortingOrder = 50;
            canvasRect = (RectTransform)cgo.transform; canvasRect.sizeDelta = Size; canvasRect.localScale = Vector3.one * Scale;
            var root = Rect("Root", canvasRect, new Vector2(-Size.x / 2f, -Size.y / 2f), Size);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f); root.pivot = new Vector2(0f, 1f); root.anchoredPosition = new Vector2(-Size.x / 2f, Size.y / 2f);

            // dark glass + glowing border
            Img("Glow Halo", root, new Vector2(-10, -10), Size + new Vector2(20, 20), new Color(Cyan.r, Cyan.g, Cyan.b, 0.12f));
            Img("Glass", root, Vector2.zero, Size, Glass);
            foreach (var (p, s) in new[] { (Vector2.zero, new Vector2(Size.x, 4)), (new Vector2(0, Size.y - 4), new Vector2(Size.x, 4)), (Vector2.zero, new Vector2(4, Size.y)), (new Vector2(Size.x - 4, 0), new Vector2(4, Size.y)) })
                Img("Border", root, p, s, new Color(Cyan.r, Cyan.g, Cyan.b, 0.95f));
            Img("Header Bar", root, new Vector2(4, 4), new Vector2(Size.x - 8, 74), new Color(0.05f, 0.15f, 0.22f, 0.55f));
            Txt(root, "ROOMS & SETTINGS", new Vector2(26, 10), new Vector2(600, 40), 36, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            Txt(root, "<color=#7FDBFF>PRIVATE</color> · only you can see this panel", new Vector2(26, 48), new Vector2(600, 26), 20, new Color(0.7f, 0.8f, 0.9f));
            Button(root, "CLOSE  X", new Vector2(Size.x - 190, 14), new Vector2(170, 54), new Color(0.6f, 0.12f, 0.15f, 0.95f), Close, 24);
            // Owner-only Teleport tab — hidden & locked out for everyone whose VR display name doesn't match OwnerName.
            ownerTeleportBtn = Button(root, "TELEPORT", new Vector2(Size.x - 380, 14), new Vector2(180, 54),
                new Color(0.18f, 0.45f, 0.7f, 0.95f), ToggleTeleport, 22);
            ownerTeleportBtn.rect.gameObject.SetActive(false);

            BuildTeleportOverlay(root);

            // ---- left: room codes
            status = Txt(root, "", new Vector2(26, 92), new Vector2(530, 34), 22, new Color(0.75f, 0.9f, 1f));
            // live network readout: region, room, connection state, players, voice
            netStatus = Txt(root, "", new Vector2(440, 14), new Vector2(455, 60), 18, new Color(0.7f, 0.95f, 0.85f), TextAlignmentOptions.TopRight);
            netStatus.textWrappingMode = TextWrappingModes.Normal;
            Txt(root, "ROOM CODE", new Vector2(26, 134), new Vector2(200, 30), 22, Cyan, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            for (int i = 0; i < 4; i++)
            {
                var slot = Img("Code Slot", root, new Vector2(200 + i * 92, 128), new Vector2(80, 88), new Color(0.08f, 0.16f, 0.24f, 0.85f));
                Img("Underline", slot.transform, new Vector2(8, 80), new Vector2(64, 4), Cyan);
                slots[i] = Txt(slot.transform, "", Vector2.zero, new Vector2(80, 88), 56, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            }
            string[] rows = { "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" };
            for (int r = 0; r < rows.Length; r++)
            {
                float x0 = 26 + r * 26;
                for (int k = 0; k < rows[r].Length; k++)
                {
                    char ch = rows[r][k];
                    Button(root, ch.ToString(), new Vector2(x0 + k * 53, 236 + r * 60), new Vector2(48, 54), new Color(0.1f, 0.22f, 0.32f, 0.9f), () => TypeLetter(ch), 28);
                }
            }
            Button(root, "DEL", new Vector2(26 + 52 + 7 * 53, 356), new Vector2(100, 54), new Color(0.32f, 0.2f, 0.1f, 0.9f), Backspace, 24);
            joinBtn = Button(root, "JOIN ROOM", new Vector2(26, 436), new Vector2(170, 66), new Color(0.05f, 0.45f, 0.55f, 0.95f), Join, 24);
            createBtn = Button(root, "CREATE ROOM", new Vector2(206, 436), new Vector2(170, 66), new Color(0.35f, 0.2f, 0.6f, 0.95f), Create, 22);
            publicBtn = Button(root, "PUBLIC LOBBY", new Vector2(386, 436), new Vector2(170, 66), new Color(0.12f, 0.45f, 0.2f, 0.95f), PublicLobby, 22);
            footer = Txt(root, "Type a 4-letter code + JOIN (friends with the same code meet). CREATE = new random code.", new Vector2(26, 512), new Vector2(540, 28), 18, new Color(0.6f, 0.7f, 0.8f));

            // ---- right: players + volume
            Img("Divider", root, new Vector2(580, 96), new Vector2(2, Size.y - 130), new Color(Cyan.r, Cyan.g, Cyan.b, 0.35f));
            Txt(root, "PLAYERS IN THIS ROOM", new Vector2(604, 92), new Vector2(460, 34), 24, Cyan, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            for (int i = 0; i < 6; i++)
            {
                float y = 132 + i * 50;
                var name = Txt(root, "", new Vector2(608, y), new Vector2(330, 44), 24, Color.white);
                int idx = i;
                var mute = Button(root, "MUTE", new Vector2(950, y + 4), new Vector2(120, 38), new Color(0.18f, 0.24f, 0.3f, 0.9f), () => ToggleMute(idx), 20);
                playerRows.Add((name, mute, null));
            }
            Slider(root, "MUSIC / AMBIENCE", new Vector2(604, 448), 466, SetMusic);
            Slider(root, "SFX", new Vector2(604, 548), 466, SetSfx);
            Txt(root, "Aim with your right hand + pull the trigger, or poke the keys.", new Vector2(26, Size.y - 48), new Vector2(Size.x - 52, 30), 18, new Color(0.55f, 0.65f, 0.75f));

            // ---- laser pointer
            var lg = new GameObject("Panel Laser"); lg.layer = UiLayer; lg.transform.SetParent(transform, false);
            laser = lg.AddComponent<LineRenderer>(); laser.positionCount = 2; laser.useWorldSpace = true;
            laser.startWidth = 0.004f; laser.endWidth = 0.0015f; laser.sharedMaterial = laserMaterial; laser.numCapVertices = 3;
            laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; laser.enabled = false;
            var d = GameObject.CreatePrimitive(PrimitiveType.Sphere); d.name = "Laser Dot"; Destroy(d.GetComponent<Collider>());
            d.layer = UiLayer; d.transform.SetParent(transform, false); d.transform.localScale = Vector3.one * 0.014f;
            var dr = d.GetComponent<Renderer>(); dr.sharedMaterial = laserMaterial; dr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            dot = d.transform; d.SetActive(false);
        }

        /// <summary>
        /// Builds the owner-only Teleport tab: a step-1 multi-select player checklist on the left, and a step-2 grid
        /// of destination buttons on the right. The destination buttons stay disabled until at least one player is
        /// selected. Pressing a destination fires a Photon RPC (on each selected target's NetworkGorillaAppearance)
        /// that, after validating the sender's VR name is BeanGotBaked, teleports that player's local rig.
        /// </summary>
        private void BuildTeleportOverlay(Transform parent)
        {
            // Overlay sits above every other control inside the panel, so toggling it hides the main view.
            var overlayGo = new GameObject("Teleport Overlay", typeof(RectTransform));
            overlayGo.layer = UiLayer;
            var overlay = (RectTransform)overlayGo.transform;
            overlay.SetParent(parent, false);
            overlay.anchorMin = overlay.anchorMax = new Vector2(0f, 1f);
            overlay.pivot = new Vector2(0f, 1f);
            overlay.anchoredPosition = new Vector2(0f, 0f);
            overlay.sizeDelta = Size;
            overlayGo.SetActive(false);
            teleportOverlay = overlay;

            // Opaque glass + subtle glow so the main panel disappears underneath.
            Img("Teleport Glass", overlay, new Vector2(4, 82), new Vector2(Size.x - 8, Size.y - 86), new Color(0.03f, 0.08f, 0.14f, 0.96f));
            Img("Teleport Glow", overlay, new Vector2(4, 82), new Vector2(Size.x - 8, 4), new Color(0.35f, 0.85f, 1f, 0.95f));

            // Header
            Txt(overlay, "<color=#7FDBFF>TELEPORT</color> <size=70%>· Owner Only</size>", new Vector2(36, 100), new Vector2(760, 54), 34,
                Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            Txt(overlay, "Signed in as <b>" + OwnerName + "</b> — this tab is hidden for every other player.",
                new Vector2(36, 150), new Vector2(Size.x - 72, 30), 20, new Color(0.7f, 0.85f, 1f));

            // -------- Step 1: multi-select player list (left column)
            Txt(overlay, "<b>STEP 1</b> <size=75%>— Select players in this room</size>",
                new Vector2(40, 200), new Vector2(520, 30), 22, Cyan, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            var listBg = Img("Teleport Player List", overlay, new Vector2(40, 236), new Vector2(520, Size.y - 390), new Color(0.06f, 0.14f, 0.2f, 0.9f));
            Img("List Top Rule", listBg.transform, new Vector2(0, -2f), new Vector2(520, 2f), new Color(0.35f, 0.85f, 1f, 0.55f));

            const int MaxPlayerRows = 8;
            const float RowHeight = 36f;
            const float RowGap = 3f;
            float listInset = 8f;
            for (int i = 0; i < MaxPlayerRows; i++)
            {
                float y = listInset + i * (RowHeight + RowGap);
                int idx = i;
                var btn = Button(listBg.transform, "— empty slot —", new Vector2(listInset, y), new Vector2(520 - listInset * 2f, RowHeight),
                    new Color(0.14f, 0.22f, 0.28f, 0.85f), () => ToggleTeleportPlayer(idx), 20);
                teleportPlayerRows.Add(new TeleportPlayerRow { toggle = btn, label = btn.label, who = null, selected = false });
            }

            teleportSelectAllBtn = Button(overlay, "SELECT ALL", new Vector2(40, Size.y - 148), new Vector2(240, 54),
                new Color(0.12f, 0.35f, 0.45f, 0.95f), SelectAllTeleportPlayers, 22);
            teleportClearBtn = Button(overlay, "CLEAR", new Vector2(320, Size.y - 148), new Vector2(240, 54),
                new Color(0.35f, 0.18f, 0.2f, 0.95f), ClearTeleportSelection, 22);

            // -------- Step 2: destination buttons (right column)
            Txt(overlay, "<b>STEP 2</b> <size=75%>— Choose destination</size>",
                new Vector2(600, 200), new Vector2(Size.x - 640, 30), 22, Cyan, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            var destBg = Img("Teleport Destinations", overlay, new Vector2(600, 236), new Vector2(Size.x - 640, Size.y - 390), new Color(0.06f, 0.14f, 0.2f, 0.9f));
            Img("Dest Top Rule", destBg.transform, new Vector2(0, -2f), new Vector2(Size.x - 640, 2f), new Color(0.35f, 0.85f, 1f, 0.55f));

            const int Cols = 2;
            float destInset = 10f;
            float cellW = (Size.x - 640 - destInset * (Cols + 1)) / Cols;
            float cellH = 46f;
            float cellGap = 4f;
            var ordered = TeleportLocationInfo.Ordered;
            for (int i = 0; i < ordered.Length; i++)
            {
                int row = i / Cols;
                int col = i % Cols;
                float x = destInset + col * (cellW + destInset);
                float y = destInset + row * (cellH + cellGap);
                var loc = ordered[i];
                var btn = Button(destBg.transform, TeleportLocationInfo.DisplayName(loc),
                    new Vector2(x, y), new Vector2(cellW, cellH),
                    new Color(0.18f, 0.38f, 0.55f, 0.95f), () => FireTeleport(loc), 20);
                btn.interactable = false;
                teleportDestButtons.Add((loc, btn));
            }

            teleportStatus = Txt(overlay, "", new Vector2(600, Size.y - 148), new Vector2(Size.x - 820, 54), 20,
                new Color(0.75f, 0.9f, 1f), TextAlignmentOptions.MidlineLeft);

            teleportBackBtn = Button(overlay, "BACK", new Vector2(36, Size.y - 86), new Vector2(170, 54),
                new Color(0.1f, 0.22f, 0.32f, 0.95f), CloseTeleport, 24);
        }

        // ------------------------------------------------------------------ Teleport tab actions
        private void ToggleTeleportPlayer(int index)
        {
            if (index < 0 || index >= teleportPlayerRows.Count) return;
            var row = teleportPlayerRows[index];
            if (row.who == null) return;
            row.selected = !row.selected;
            Refresh();
        }

        private void SelectAllTeleportPlayers()
        {
            foreach (var r in teleportPlayerRows) if (r.who != null) r.selected = true;
            Refresh();
        }

        private void ClearTeleportSelection()
        {
            foreach (var r in teleportPlayerRows) r.selected = false;
            Refresh();
        }

        private int CountSelectedTeleport()
        {
            int n = 0;
            foreach (var r in teleportPlayerRows) if (r.who != null && r.selected) n++;
            return n;
        }

        /// <summary>Fires the teleport RPC on every selected player. Owner-only; silently refuses otherwise.</summary>
        public void FireTeleport(TeleportLocation loc)
        {
            if (!IsOwner) return;
            int targets = 0, delivered = 0;
            int idx = 0;
            foreach (var r in teleportPlayerRows)
            {
                if (r.who == null || !r.selected) continue;
                targets++;
                if (r.who.Object == null) { idx++; continue; }
                try { r.who.RPC_TeleportToLocation((int)loc, idx); delivered++; }
                catch (System.Exception e) { Debug.LogWarning("[RoomSettingsPanel] Teleport RPC failed: " + e.Message); }
                idx++;
            }
            if (targets == 0)
            {
                Flash("<color=#FF9A8A>Select at least one player first</color>");
                return;
            }
            string plural = targets == 1 ? "player" : "players";
            string label = TeleportLocationInfo.DisplayName(loc);
            if (teleportStatus != null)
            {
                teleportStatus.text = "<color=#7CFC00>Sent " + delivered + "/" + targets + " " + plural + " to <b>" + label + "</b></color>";
            }
            Flash("Teleported " + delivered + " " + plural + " → <b>" + label + "</b>", 3f);
            MiningFeedback.Play(MiningSound.Chime, canvasRect != null ? canvasRect.position : transform.position, 0.5f, 1.3f);
        }

        /// <summary>Test / scripting hook: returns the number of players currently selected on the Teleport tab.</summary>
        public int TeleportSelectedCount => CountSelectedTeleport();
        /// <summary>Test / scripting hook: true if the Teleport tab has at least one destination button registered.</summary>
        public bool TeleportHasDestinations => teleportDestButtons.Count > 0;

        /// <summary>Flips the Teleport overlay on/off. Silently refuses when the local player is not the owner.</summary>
        public void ToggleTeleport()
        {
            if (!IsOwner) { teleportOpen = false; if (teleportOverlay != null) teleportOverlay.gameObject.SetActive(false); return; }
            if (teleportOpen) CloseTeleport(); else OpenTeleport();
        }

        private void OpenTeleport()
        {
            if (!IsOwner || teleportOverlay == null) return;
            teleportOpen = true;
            teleportOverlay.gameObject.SetActive(true);
            MiningFeedback.Play(MiningSound.Chime, canvasRect != null ? canvasRect.position : transform.position, 0.5f, 1.3f);
            Refresh();
        }

        private void CloseTeleport()
        {
            if (teleportOverlay != null) teleportOverlay.gameObject.SetActive(false);
            teleportOpen = false;
            foreach (var r in teleportPlayerRows) r.selected = false;
            MiningFeedback.Play(MiningSound.Click, canvasRect != null ? canvasRect.position : transform.position, 0.4f);
            Refresh();
        }

        // ------------------------------------------------------------------ open / close
        public void Open()
        {
            var p = GorillaLocomotion.Player.Instance; var head = p != null ? p.headCollider.transform : Camera.main.transform;
            var fwd = head.forward; fwd.y = 0f; if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
            var pos = head.position + fwd * distance - Vector3.up * 0.1f;
            canvasRect.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - head.position, Vector3.up));
            canvasRect.gameObject.SetActive(true);
            triggerWasDown = true; dragging = null; tipDown.Clear();
            MiningFeedback.Play(MiningSound.Chime, pos, 0.5f, 1.4f);
            Refresh();
        }

        public void Close()
        {
            canvasRect.gameObject.SetActive(false);
            laser.enabled = false; dot.gameObject.SetActive(false); dragging = null;
            if (teleportOverlay != null) { teleportOverlay.gameObject.SetActive(false); teleportOpen = false; }
            MiningFeedback.Play(MiningSound.Click, canvasRect.position, 0.5f);
        }

        // ------------------------------------------------------------------ actions
        public void TypeLetter(char c) { if (code.Length < FusionConnectionManager.CodeLength) code = (code + c).Trim().ToUpperInvariant(); Refresh(); }
        public void Backspace() { if (code.Length > 0) code = code.Substring(0, code.Length - 1); Refresh(); }

        /// <summary>Joins the typed room - or creates it if nobody is in it yet, so friends typing the same code meet up.</summary>
        public async void Join()
        {
            var fcm = FusionConnectionManager.Instance;
            var c = FusionConnectionManager.NormalizeCode(code); // trim + upper case: everyone typing "abcd " lands in ABCD
            if (c.Length == 0) { Flash("<color=#FF9A8A>Type a 4-letter room code first</color>"); return; }
            if (fcm != null && fcm.Switching) return;
            if (fcm != null && fcm.IsConnected && fcm.RoomCode == c) { Flash("Already in room <b>" + c + "</b>"); return; }
            code = c; Flash("Joining room <b>" + c + "</b>...", 30f);
            bool ok = await FusionConnectionManager.JoinPrivate(c);
            if (this == null) return;
            var now = FusionConnectionManager.Instance;
            if (!ok) { Flash("<color=#FF9A8A>Couldn't reach room " + c + " - back to a Public Lobby</color>", 4f); await FusionConnectionManager.JoinPublic(); return; }
            Flash(now != null && now.PlayerCount <= 1 ? "<color=#7CFC00>Room " + c + " is open - nobody here yet. Share the code!</color>" : "<color=#7CFC00>Joined room " + c + "!</color>", 5f);
        }

        public async void Create()
        {
            var fcm = FusionConnectionManager.Instance; if (fcm != null && fcm.Switching) return;
            const string letters = "ABCDEFGHJKLMNPQRSTUVWXYZ"; // no I / O (look like 1 / 0)
            var c = ""; for (int i = 0; i < 4; i++) c += letters[UnityEngine.Random.Range(0, letters.Length)];
            code = c; Flash("Creating private room <b>" + c + "</b>...", 30f);
            bool ok = await FusionConnectionManager.JoinPrivate(c);
            if (this == null) return;
            Flash(ok ? "<color=#7CFC00>Room " + c + " created - tell your friends the code!</color>" : "<color=#FF9A8A>Couldn't create a room</color>", 6f);
        }

        public async void PublicLobby()
        {
            var fcm = FusionConnectionManager.Instance; if (fcm != null && fcm.Switching) return;
            if (fcm != null && fcm.IsPublic && fcm.IsConnected) { Flash("Already in the Public Lobby"); return; }
            Flash("Finding a Public Lobby...", 30f);
            bool ok = await FusionConnectionManager.JoinPublic(); // joins any open lobby, makes a new one only if all are full
            if (this == null) return;
            Flash(ok ? "<color=#7CFC00>Back in the Public Lobby</color>" : "<color=#FF9A8A>Couldn't reach the Public Lobby</color>");
        }

        private void ToggleMute(int row)
        {
            var who = playerRows[row].who; if (who == null || who.Object == null) return;
            int id = who.Object.StateAuthority.PlayerId;
            if (!muted.Add(id)) muted.Remove(id);
            ApplyMutes(); Refresh();
        }

        public void ToggleMuteFor(NetworkGorillaAppearance who) { for (int i = 0; i < playerRows.Count; i++) if (playerRows[i].who == who) ToggleMute(i); }
        public bool IsMuted(NetworkGorillaAppearance who) => who != null && who.Object != null && muted.Contains(who.Object.StateAuthority.PlayerId);

        private void ApplyMutes()
        {
            foreach (var a in FindObjectsByType<NetworkGorillaAppearance>(FindObjectsSortMode.None))
            {
                if (a.Object == null || a.HasStateAuthority) continue;
                var head = a.transform.Find("Head"); var src = head != null ? head.GetComponent<AudioSource>() : null;
                if (src != null) src.mute = muted.Contains(a.Object.StateAuthority.PlayerId);
            }
        }

        private void SetMusic(float v) { var amb = FindFirstObjectByType<ProceduralAmbienceManager>(); if (amb != null) amb.MasterVolume = v; PlayerPrefs.SetFloat("GarMonkz.Settings.Music", v); }
        private void SetSfx(float v) { MiningFeedback.SfxVolume = v; PlayerPrefs.SetFloat("GarMonkz.Settings.Sfx", v); }

        private void ApplySavedVolumes()
        {
            float m = PlayerPrefs.GetFloat("GarMonkz.Settings.Music", 0.8f), s = PlayerPrefs.GetFloat("GarMonkz.Settings.Sfx", 1f);
            SetSliderValue(sliders[0], m, false); SetSliderValue(sliders[1], s, false);
            var amb = FindFirstObjectByType<ProceduralAmbienceManager>(); if (amb != null) amb.MasterVolume = m;
            MiningFeedback.SfxVolume = s;
        }

        public void SetSliderValue(int index, float v) => SetSliderValue(sliders[index], v, true);

        private void SetSliderValue(Sld s, float v, bool notify)
        {
            s.v = Mathf.Clamp01(v);
            float w = s.track.rect.width;
            s.fill.sizeDelta = new Vector2(w * s.v, s.fill.sizeDelta.y);
            s.knob.anchoredPosition = new Vector2(w * s.v - 14f, s.knob.anchoredPosition.y);
            s.value.text = Mathf.RoundToInt(s.v * 100f) + "%";
            if (notify) s.change?.Invoke(s.v);
        }

        private void Flash(string msg, float seconds = 3f) { statusFlash = msg; flashUntil = Time.time + seconds; Refresh(); }

        // ------------------------------------------------------------------ view
        private void Refresh()
        {
            for (int i = 0; i < 4; i++) slots[i].text = i < code.Length ? code[i].ToString() : "";
            var fcm = FusionConnectionManager.Instance;
            string conn = fcm == null ? "Offline" : fcm.Switching ? "Switching rooms..." : !fcm.IsConnected ? "Connecting..." :
                (fcm.IsPublic ? "<color=#7CFC00>Public Lobby</color>" : "<color=#C9A6FF>Private room " + fcm.RoomCode + "</color>") + " · " + fcm.PlayerCount + " player" + (fcm.PlayerCount == 1 ? "" : "s");
            status.text = Time.time < flashUntil ? statusFlash : "Connected: " + conn;
            if (netStatus != null) netStatus.text = fcm != null ? fcm.StatusReadout : "Region " + FusionConnectionManager.Region.ToUpperInvariant() + " · <b>Offline</b>";
            bool busy = fcm != null && fcm.Switching;
            joinBtn.interactable = !busy && code.Length == 4; createBtn.interactable = !busy; publicBtn.interactable = !busy;

            // Owner-only Teleport button visibility — hidden entirely for every other player.
            bool owner = IsOwner;
            if (ownerTeleportBtn != null && ownerTeleportBtn.rect != null)
                ownerTeleportBtn.rect.gameObject.SetActive(owner);
            if (!owner && teleportOverlay != null && teleportOverlay.gameObject.activeSelf)
            {
                teleportOverlay.gameObject.SetActive(false);
                teleportOpen = false;
            }

            var others = FindObjectsByType<NetworkGorillaAppearance>(FindObjectsSortMode.None).Where(a => a.Object != null && !a.HasStateAuthority).OrderBy(a => a.PlayerName.ToString()).ToList();
            // Teleport tab includes every player in the current Fusion room (local BeanGotBaked + remote players).
            if (teleportPlayerRows.Count > 0)
            {
                var all = FindObjectsByType<NetworkGorillaAppearance>(FindObjectsSortMode.None).Where(a => a.Object != null)
                    .OrderByDescending(a => a.HasStateAuthority).ThenBy(a => a.PlayerName.ToString()).ToList();
                for (int i = 0; i < teleportPlayerRows.Count; i++)
                {
                    var tr = teleportPlayerRows[i];
                    var who = i < all.Count ? all[i] : null;
                    tr.who = who;
                    if (who == null) { tr.selected = false; tr.toggle.rect.gameObject.SetActive(false); continue; }
                    tr.toggle.rect.gameObject.SetActive(true);
                    string tag = who.HasStateAuthority ? " <size=70%>(you)</size>" : "";
                    string check = tr.selected ? "<color=#7CFC00>[x]</color> " : "<color=#7A8A99>[ ]</color> ";
                    tr.toggle.label.text = check + who.PlayerName.ToString() + tag;
                    tr.toggle.baseColor = tr.selected
                        ? new Color(0.2f, 0.45f, 0.35f, 0.95f)
                        : new Color(0.14f, 0.22f, 0.28f, 0.85f);
                }
                int selCount = CountSelectedTeleport();
                bool canSend = IsOwner && selCount > 0;
                foreach (var pair in teleportDestButtons) pair.btn.interactable = canSend;
                if (teleportSelectAllBtn != null) teleportSelectAllBtn.interactable = IsOwner && all.Count > 0;
                if (teleportClearBtn != null) teleportClearBtn.interactable = IsOwner && selCount > 0;
                if (teleportStatus != null && Time.time >= flashUntil)
                {
                    teleportStatus.text = selCount == 0
                        ? "<color=#7A8A99>Pick at least one player, then tap a destination.</color>"
                        : "<color=#7FDBFF>" + selCount + " player" + (selCount == 1 ? "" : "s") + " selected</color>";
                }
            }
            for (int i = 0; i < playerRows.Count; i++)
            {
                var row = playerRows[i]; var who = i < others.Count ? others[i] : null;
                playerRows[i] = (row.name, row.mute, who);
                bool show = who != null || i == 0;
                row.name.gameObject.SetActive(show);
                row.mute.rect.gameObject.SetActive(who != null);
                row.mute.interactable = who != null;
                if (who == null) { row.name.text = i == 0 ? "<color=#7A8A99>No other players here yet</color>" : ""; continue; }
                bool m = muted.Contains(who.Object.StateAuthority.PlayerId);
                row.name.text = (m ? "<color=#FF8A7A>" : "") + who.PlayerName.ToString() + (m ? "</color>" : "");
                row.mute.label.text = m ? "MUTED" : "MUTE";
                row.mute.baseColor = m ? new Color(0.6f, 0.15f, 0.15f, 0.95f) : new Color(0.18f, 0.24f, 0.3f, 0.9f);
            }
            foreach (var b in buttons) b.bg.color = !b.interactable ? new Color(b.baseColor.r * 0.4f, b.baseColor.g * 0.4f, b.baseColor.b * 0.4f, 0.6f) : b == hovered ? Color.Lerp(b.baseColor, Color.white, 0.3f) : b.baseColor;
        }

        // ------------------------------------------------------------------ pointer + poke
        private bool Inside(RectTransform r, Vector3 world)
        {
            var l = r.InverseTransformPoint(world);
            return r.rect.Contains(new Vector2(l.x, l.y));
        }

        private void Press(Btn b, Vector3 at)
        {
            if (b == null || !b.interactable) return;
            Clicks++;
            MiningFeedback.Play(MiningSound.Click, at, 0.45f, 1.2f);
            b.bg.color = Color.white;
            b.click?.Invoke();
        }

        /// <summary>Clicks the button whose label matches (test / scripting hook).</summary>
        public bool ClickLabel(string label)
        {
            var b = buttons.FirstOrDefault(x => x.label.text == label && x.rect.gameObject.activeInHierarchy);
            if (b == null || !b.interactable) return false;
            Press(b, b.rect.position); return true;
        }

        /// <summary>World position of a button's centre (for tests that aim the laser).</summary>
        public Vector3 ButtonCenter(string label) { var b = buttons.First(x => x.label.text == label); return b.rect.TransformPoint(b.rect.rect.center); }

        private void Update()
        {
            if (!IsOpen) return;
            if (Time.time >= nextRefresh) { nextRefresh = Time.time + 0.5f; ApplyMutes(); Refresh(); }
            var p = GorillaLocomotion.Player.Instance; if (p == null) return;
            var plane = new Plane(-canvasRect.forward, canvasRect.position);

            // fingertip pokes
            bool tipNear = false;
            foreach (var tip in FindObjectsByType<PokeTip>(FindObjectsSortMode.None))
            {
                if (tip.IsVirtual) continue;
                float dd = plane.GetDistanceToPoint(tip.Position); // >0 in front (player side)
                bool inBounds = Inside(canvasRect, tip.Position);
                if (inBounds && dd < 0.15f && dd > -0.05f && tip.Hand != null && tip.Hand.IsRightHand) tipNear = true;
                bool touching = inBounds && dd < 0.015f && dd > -0.05f;
                tipDown.TryGetValue(tip, out var was);
                if (touching && !was)
                {
                    var b = buttons.FirstOrDefault(x => x.rect.gameObject.activeInHierarchy && Inside(x.rect, tip.Position));
                    if (b != null) { Press(b, tip.Position); tip.Pulse(0.25f, 0.04f); }
                    var s = sliders.FirstOrDefault(x => Inside(x.track, tip.Position) || Inside(x.knob, tip.Position));
                    if (s != null) SetSliderValue(s, s.track.InverseTransformPoint(tip.Position).x / s.track.rect.width, true);
                }
                tipDown[tip] = touching && dd > -0.05f || (was && dd < 0.04f && inBounds);
            }

            // laser from the RAW right controller (never the physics hand follower)
            AttachLaser(p.rightHandTransform);
            var ray = ControllerRay(p.rightHandTransform); var origin = ray.origin; var dir = ray.direction;
            float trig = SimRightTrigger ?? rightTrigger.ReadValue<float>();
            bool down = trig > 0.6f;
            float enter = 0f;
            bool hit = !tipNear && Vector3.Dot(dir, canvasRect.forward) > 0.05f && plane.Raycast(ray, out enter) && enter < 4f;
            var point = hit ? ray.GetPoint(enter) : origin + dir * 1.5f;
            hit = hit && Inside(canvasRect, point);
            laser.enabled = !tipNear;
            dot.gameObject.SetActive(hit);
            laserHit = hit;
            laserLength = hit ? enter : 1.2f;
            if (laser.enabled)
            {
                laser.SetPosition(0, Vector3.zero); laser.SetPosition(1, Vector3.forward * laserLength);
                var c = hit ? Cyan : new Color(Cyan.r, Cyan.g, Cyan.b, 0.25f);
                laser.startColor = c; laser.endColor = new Color(c.r, c.g, c.b, hit ? 0.9f : 0f);
            }
            if (hit) dot.position = point - canvasRect.forward * 0.002f;

            var over = hit ? buttons.FirstOrDefault(x => x.rect.gameObject.activeInHierarchy && Inside(x.rect, point)) : null;
            if (over != hovered) { hovered = over; if (over != null) MiningFeedback.Haptic(true, 0.08f, 0.02f); Refresh(); }
            if (hit && down && !triggerWasDown)
            {
                dragging = sliders.FirstOrDefault(x => Inside(x.track, point) || Inside(x.knob, point));
                if (dragging == null) { Press(over, point); MiningFeedback.Haptic(true, 0.3f, 0.04f); }
            }
            if (!down) dragging = null;
            if (dragging != null && hit) SetSliderValue(dragging, dragging.track.InverseTransformPoint(point).x / dragging.track.rect.width, true);
            triggerWasDown = down;
        }
    }
}
