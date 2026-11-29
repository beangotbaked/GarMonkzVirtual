namespace GarMonkz.Shop
{
    using System.Collections.Generic;
    using GarMonkz.Cosmetics;
    using GarMonkz.Mining;
    using UnityEngine;
    using UnityEngine.InputSystem;

    /// <summary>
    /// Smart hand lasers for the VR tech panels (Tech Shop, Storage Locker, Cosmetics, and the OMNI watch's holographic
    /// shop). Each hand casts a ray from its controller; when the hand is within <see cref="range"/> of a panel AND
    /// pointing at the front of its canvas, a glowing beam + cursor dot fades in on the panel. Turn the hand away (to
    /// swing / climb) and it fades out, so it never gets in the way of Gorilla locomotion. It also hides while that
    /// hand's fingertip is close enough to poke.
    /// Pull the trigger to press: the laser drives a virtual fingertip (a PokeTip) that pokes whatever PokeZone is under
    /// the cursor, so every panel works exactly as with a finger - tap a row to select, hold + drag the list to scroll,
    /// hold the UP / DOWN pads, and hold "HOLD TO BUY" to fill the purchase bar. Real finger pokes keep working too.
    /// Drift-free: the ray is always rebuilt from the RAW tracked controller pose (never the physics hand follower), the
    /// beam is parented to that controller in local space (origin = controller, end = forward * distance), and right
    /// before rendering the beam length + cursor dot are re-solved from the controller's final pose for the frame.
    /// </summary>
    [DefaultExecutionOrder(1000)] // after GorillaLocomotion.Player has moved the rig this frame
    public class PanelHandLaser : MonoBehaviour
    {
        [SerializeField] private Material laserMaterial;
        [SerializeField] private float range = 3.5f;
        [SerializeField] private float minFacing = 0.25f;      // cos of the max angle between the ray and the panel normal
        [SerializeField] private float pokeHideDistance = 0.12f;
        [SerializeField] private float fadeSpeed = 7f;
        [SerializeField] private Color color = new Color(0.35f, 0.92f, 1f);

        private class Panel { public MonoBehaviour owner; public RectTransform canvas; public PokeZone[] zones; }

        public class HandLaser
        {
            public bool right; public Transform controller; public PokeTip realTip; public PokeTip tip;
            public LineRenderer line; public Transform dot; public InputAction trigger;
            public float alpha; public bool hitting; public Vector3 point; public PokeZone pressed; public PokeZone hovered;
            public MonoBehaviour target; public RectTransform targetCanvas; public float length = 0.3f;
        }

        private readonly List<Panel> panels = new List<Panel>();
        private readonly HandLaser[] hands = new HandLaser[2];
        private float nextScan;

        public static PanelHandLaser Instance { get; private set; }
        /// <summary>Test hooks: override a hand's trigger (null = real controller). [0] left, [1] right.</summary>
        public static readonly float?[] SimTrigger = new float?[2];

        public HandLaser Left => hands[0];
        public HandLaser Right => hands[1];

        private void Awake() => Instance = this;

        private void Start()
        {
            var p = GorillaLocomotion.Player.Instance != null ? GorillaLocomotion.Player.Instance : FindFirstObjectByType<GorillaLocomotion.Player>();
            if (p == null) { enabled = false; return; }
            foreach (var gh in FindObjectsByType<GorillaHand>(FindObjectsSortMode.None))
            {
                int i = gh.IsRightHand ? 1 : 0; if (hands[i] != null) continue;
                var h = new HandLaser { right = gh.IsRightHand, controller = gh.IsRightHand ? p.rightHandTransform : p.leftHandTransform };
                foreach (var t in FindObjectsByType<PokeTip>(FindObjectsSortMode.None)) if (t.Hand == gh && !t.IsVirtual) h.realTip = t;
                // virtual fingertip ridden by the laser cursor (collider off: it only presses through SimulatePoke)
                var tg = new GameObject((h.right ? "Right" : "Left") + " Laser Poke Tip"); tg.transform.SetParent(gh.transform, false);
                tg.layer = Mathf.Max(0, LayerMask.NameToLayer("Ignore Raycast")); // never a locomotion surface
                var sc = tg.AddComponent<SphereCollider>(); sc.radius = 0.01f;
                h.tip = tg.AddComponent<PokeTip>(); h.tip.IsVirtual = true; sc.enabled = false;
                // the beam rides the raw controller in its local space: origin (0,0,0), end (0,0,length) - it can never lag or drift
                var lg = new GameObject((h.right ? "Right" : "Left") + " Panel Laser"); lg.transform.SetParent(h.controller, false);
                lg.transform.localPosition = Vector3.zero; lg.transform.localRotation = Quaternion.identity; lg.transform.localScale = Vector3.one;
                h.line = lg.AddComponent<LineRenderer>(); h.line.positionCount = 2; h.line.useWorldSpace = false; h.line.numCapVertices = 3;
                h.line.SetPosition(0, Vector3.zero); h.line.SetPosition(1, Vector3.forward * h.length);
                h.line.startWidth = 0.005f; h.line.endWidth = 0.002f; h.line.sharedMaterial = laserMaterial; h.line.enabled = false;
                h.line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var d = GameObject.CreatePrimitive(PrimitiveType.Sphere); d.name = "Panel Laser Dot"; Destroy(d.GetComponent<Collider>());
                d.transform.SetParent(transform, false); d.transform.localScale = Vector3.one * 0.016f;
                var dr = d.GetComponent<Renderer>(); dr.sharedMaterial = laserMaterial; dr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                h.dot = d.transform; d.SetActive(false);
                h.trigger = new InputAction(lg.name + " Trigger", InputActionType.Value, expectedControlType: "Axis");
                h.trigger.AddBinding("<XRController>{" + (h.right ? "RightHand" : "LeftHand") + "}/trigger"); h.trigger.Enable();
                hands[i] = h;
            }
            Scan();
            Application.onBeforeRender += OnBeforeRender; // subscribed after the TrackedPoseDrivers, so it sees their final pose
        }

        private void OnDestroy()
        {
            Application.onBeforeRender -= OnBeforeRender;
            foreach (var h in hands)
            {
                if (h == null) continue;
                h.trigger?.Dispose();
                if (h.line != null) Destroy(h.line.gameObject);
            }
        }

        private void OnDisable()
        {
            foreach (var h in hands)
            {
                if (h == null) continue;
                if (h.line != null) h.line.enabled = false;
                if (h.dot != null) h.dot.gameObject.SetActive(false);
            }
        }

        /// <summary>Exact world-space ray of a controller, read fresh from its tracked transform (no cached offsets).</summary>
        private static Ray ControllerRay(Transform controller)
        {
            controller.GetPositionAndRotation(out var pos, out var rot);
            return new Ray(pos, rot * Vector3.forward);
        }

        /// <summary>Re-solves beam length + cursor dot against the current target panel from the controller's final pose.</summary>
        private void PlaceVisuals(HandLaser h)
        {
            if (h.line == null || !h.line.enabled) return;
            var ray = ControllerRay(h.controller);
            if (h.hitting && h.targetCanvas != null)
            {
                var n = h.targetCanvas.forward;
                if (new Plane(-n, h.targetCanvas.position).Raycast(ray, out float enter) && enter > 0f)
                {
                    h.length = enter;
                    h.point = ray.GetPoint(enter);
                    h.dot.position = h.point - n * 0.003f;
                }
            }
            h.line.SetPosition(0, Vector3.zero);
            h.line.SetPosition(1, Vector3.forward * h.length);
        }

        private void OnBeforeRender()
        {
            if (!isActiveAndEnabled) return;
            foreach (var h in hands) if (h != null) PlaceVisuals(h);
        }

        /// <summary>Finds every panel (re-run periodically: e.g. the OMNI hologram appears / disappears).</summary>
        private void Scan()
        {
            panels.Clear();
            void Add(MonoBehaviour mb)
            {
                if (mb == null) return;
                var cv = mb.GetComponentInChildren<Canvas>(true); if (cv == null || cv.renderMode != RenderMode.WorldSpace) return;
                panels.Add(new Panel { owner = mb, canvas = (RectTransform)cv.transform, zones = mb.GetComponentsInChildren<PokeZone>(true) });
            }
            foreach (var x in FindObjectsByType<TechShopPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Add(x);
            foreach (var x in FindObjectsByType<StorageLockerPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Add(x);
            foreach (var x in FindObjectsByType<CosmeticsPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Add(x);
        }

        public int PanelCount => panels.Count;

        private static bool OnRect(RectTransform r, Vector3 world)
        {
            var l = r.InverseTransformPoint(world);
            return r.rect.Contains(new Vector2(l.x, l.y));
        }

        /// <summary>Zone under a canvas point (tested in the zone's own plane, so slab depth doesn't matter).</summary>
        private static PokeZone ZoneAt(Panel p, Vector3 point, Vector3 rayDir, out Vector3 tipPos)
        {
            tipPos = point;
            foreach (var z in p.zones)
            {
                if (z == null || !z.isActiveAndEnabled) continue;
                var box = z.GetComponent<BoxCollider>(); if (box == null) continue;
                var l = z.transform.InverseTransformPoint(point) - box.center;
                var half = box.size * 0.5f;
                if (Mathf.Abs(l.x) <= half.x && Mathf.Abs(l.y) <= half.y)
                {
                    l.z = 0f; tipPos = z.transform.TransformPoint(l + box.center); // inside the touch slab
                    return z;
                }
            }
            return null;
        }

        private void Update()
        {
            if (Time.time >= nextScan) { nextScan = Time.time + 2f; Scan(); }
            bool roomPanelOpen = RoomSettingsPanel.Instance != null && RoomSettingsPanel.Instance.IsOpen;
            foreach (var h in hands)
            {
                if (h == null) continue;
                Panel best = null; float bestDist = float.MaxValue; Vector3 bestPoint = default;
                var ray = ControllerRay(h.controller); var origin = ray.origin; var dir = ray.direction;
                bool skip = h.right && roomPanelOpen; // the Room & Settings panel has its own right-hand laser
                if (!skip)
                    foreach (var p in panels)
                    {
                        if (p.canvas == null || !p.canvas.gameObject.activeInHierarchy) continue;
                        var c = p.canvas.position; float d = Vector3.Distance(origin, c);
                        if (d > range || d < 0.25f) continue;                       // out of range / it's on this very wrist
                        var n = p.canvas.forward;                                     // UI is viewed looking along +forward
                        if (Vector3.Dot(dir, n) < minFacing) continue;                // pointed away (or at its back)
                        if (!new Plane(-n, c).Raycast(new Ray(origin, dir), out float enter) || enter > range) continue;
                        var pt = origin + dir * enter;
                        if (!OnRect(p.canvas, pt)) continue;
                        // a fingertip right at the panel: let it poke instead
                        if (h.realTip != null && Mathf.Abs(new Plane(-n, c).GetDistanceToPoint(h.realTip.Position)) < pokeHideDistance && OnRect(p.canvas, h.realTip.Position)) continue;
                        if (enter < bestDist) { bestDist = enter; best = p; bestPoint = pt; }
                    }

                h.hitting = best != null; h.point = bestPoint; h.target = best?.owner; h.targetCanvas = best?.canvas;
                if (h.hitting) h.length = bestDist; // while fading out the beam keeps its last LENGTH along the hand, never a stale world point
                h.alpha = Mathf.MoveTowards(h.alpha, h.hitting ? 1f : 0f, Time.deltaTime * fadeSpeed);
                bool visible = h.alpha > 0.01f;
                h.line.enabled = visible;
                if (visible)
                {
                    h.line.SetPosition(0, Vector3.zero); h.line.SetPosition(1, Vector3.forward * h.length);
                    h.line.startColor = new Color(color.r, color.g, color.b, 0.15f * h.alpha);
                    h.line.endColor = new Color(color.r, color.g, color.b, 0.95f * h.alpha);
                }
                h.dot.gameObject.SetActive(h.hitting);
                if (h.hitting) { h.dot.position = bestPoint - best.canvas.forward * 0.003f; h.dot.localScale = Vector3.one * (0.016f * (0.6f + 0.4f * h.alpha)); }

                // press through the virtual fingertip
                float trig = SimTrigger[h.right ? 1 : 0] ?? h.trigger.ReadValue<float>();
                bool down = trig > 0.55f && h.hitting;
                PokeZone zone = null; Vector3 tipPos = bestPoint;
                if (h.hitting) zone = ZoneAt(best, bestPoint, dir, out tipPos);
                if (zone != h.hovered) { if (zone != null && h.hitting) MiningFeedback.Haptic(h.right, 0.06f, 0.02f); h.hovered = zone; }
                h.tip.transform.position = h.hitting ? tipPos : h.tip.transform.position;
                var want = down ? zone : null;
                if (h.pressed != want)
                {
                    if (h.pressed != null) h.pressed.SimulatePoke(h.tip, false);
                    if (want != null) { want.SimulatePoke(h.tip, true); MiningFeedback.Haptic(h.right, 0.25f, 0.03f); }
                    h.pressed = want;
                }
                if (h.dot.gameObject.activeSelf) h.dot.localScale *= down ? 0.75f : 1f; // squeeze the dot while pressing
            }
        }
    }
}
