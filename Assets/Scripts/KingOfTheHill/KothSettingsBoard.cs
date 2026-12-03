namespace GarMonkz.KingOfTheHill
{
    using System.Collections.Generic;
    using System.Text;
    using GarMonkz.Mining;
    using GarMonkz.Networking;
    using UnityEngine;

    /// <summary>
    /// Floating world-space board the KOTH arena host configures match settings on. All players see it;
    /// only the longest-tenured player (the current host per <see cref="KothDirector.IsHost"/>) can press
    /// the buttons — everyone else sees a locked overlay with the host's name.
    ///
    /// The board does its own ray hit-test from the local player's hand colliders (poke-style input, not
    /// a laser pointer — consistent with <see cref="KothArenaButton"/>s being physical buttons the gorilla
    /// punches). A small debounce stops a single punch from double-firing.
    /// </summary>
    public class KothSettingsBoard : MonoBehaviour
    {
        private static readonly Color Glass          = new Color(0.04f, 0.06f, 0.10f, 0.92f);
        private static readonly Color Gold           = new Color(1f, 0.82f, 0.25f);
        private static readonly Color Cyan           = new Color(0.3f, 0.9f, 1f);
        private static readonly Color DisabledGrey   = new Color(0.3f, 0.3f, 0.35f);
        private static readonly int[] DurationOptions = { 60, 120, 180, 300 };

        private TextMesh titleText;
        private TextMesh hostLine;
        private TextMesh statusLine;
        private readonly List<KothArenaButton> durationButtons = new List<KothArenaButton>();
        private readonly List<KothArenaButton> modifierButtons = new List<KothArenaButton>();
        private KothArenaButton startBtn;

        private int selectedDuration = 120;
        private KothModifier selectedModifier = KothModifier.Normal;

        private void Awake() => Build();

        private void Build()
        {
            // Backing plate.
            var plate = Prim(PrimitiveType.Cube, transform, new Vector3(0f, 0.6f, 0f), Quaternion.identity,
                new Vector3(2.4f, 1.6f, 0.08f), Glass);
            plate.name = "BoardPlate";

            // Title.
            titleText = Text(transform, new Vector3(0f, 1.35f, -0.08f), "KING OF THE HILL — HOST SETTINGS", Gold, 0.09f);
            hostLine  = Text(transform, new Vector3(0f, 1.18f, -0.08f), "Longest in lobby: —", Cyan, 0.05f);
            statusLine = Text(transform, new Vector3(0f, 0.08f, -0.08f), "Waiting for host to start the match…", Color.white, 0.055f);

            // Duration row label.
            Text(transform, new Vector3(-1.05f, 0.95f, -0.08f), "MATCH DURATION", Color.white, 0.055f);
            for (int i = 0; i < DurationOptions.Length; i++)
            {
                int seconds = DurationOptions[i];
                var pos = new Vector3(-0.75f + i * 0.5f, 0.78f, -0.08f);
                var btn = KothArenaButton.Create(transform, pos, new Vector3(0.44f, 0.18f, 0.06f),
                    seconds == 60 ? "1 MIN" : seconds == 120 ? "2 MIN" : seconds == 180 ? "3 MIN" : "5 MIN",
                    () => OnDurationButton(seconds));
                durationButtons.Add(btn);
            }

            // Modifier row label.
            Text(transform, new Vector3(-1.05f, 0.58f, -0.08f), "FUN MODIFIER", Color.white, 0.055f);
            var mods = KothModifierInfo.All;
            for (int i = 0; i < mods.Length; i++)
            {
                var mod = mods[i];
                float col = i % 4; float row = i / 4;
                var pos = new Vector3(-0.8f + col * 0.44f, 0.36f - row * 0.18f, -0.08f);
                var btn = KothArenaButton.Create(transform, pos, new Vector3(0.40f, 0.15f, 0.06f),
                    ShortLabel(mod), () => OnModifierButton(mod));
                modifierButtons.Add(btn);
            }

            // Start Match button — big gold slab on the right.
            startBtn = KothArenaButton.Create(transform, new Vector3(0.9f, 0.8f, -0.08f),
                new Vector3(0.7f, 0.5f, 0.1f), "START\nMATCH", OnStartButton);
            startBtn.SetAccent(Gold);
        }

        private static string ShortLabel(KothModifier m)
        {
            switch (m)
            {
                case KothModifier.Normal:        return "NORMAL";
                case KothModifier.SuperSpeed:    return "SUPER\nSPEED";
                case KothModifier.LowGravity:    return "LOW-G\nMOON";
                case KothModifier.MegaKnockback: return "MEGA\nFLING";
                case KothModifier.GiantMonkey:   return "GIANT";
                case KothModifier.TinyMonkey:    return "TINY";
                case KothModifier.SlipperyIce:   return "ICE\nFLOORS";
            }
            return m.ToString();
        }

        // ---------------------------------------------------------- click handlers
        private void OnDurationButton(int seconds)
        {
            if (!IsLocalHost()) { DenyBuzz(); return; }
            selectedDuration = seconds;
            var d = KothDirector.Instance;
            if (d != null) d.RPC_SetDuration(seconds);
            MiningFeedback.Play(MiningSound.Click, transform.position, 0.5f);
            MiningFeedback.HapticBoth(0.3f, 0.05f);
        }

        private void OnModifierButton(KothModifier mod)
        {
            if (!IsLocalHost()) { DenyBuzz(); return; }
            selectedModifier = mod;
            var d = KothDirector.Instance;
            if (d != null) d.RPC_SetModifier((int)mod);
            MiningFeedback.Play(MiningSound.Click, transform.position, 0.5f);
            MiningFeedback.HapticBoth(0.3f, 0.05f);
        }

        private void OnStartButton()
        {
            var d = KothDirector.Instance;
            if (d == null)
            {
                // Offline fallback: run a local practice round.
                KingOfTheHillSystem.Instance?.StartLocalPractice(selectedDuration, selectedModifier);
                MiningFeedback.Play(MiningSound.Chime, transform.position, 0.7f);
                return;
            }
            if (!IsLocalHost()) { DenyBuzz(); return; }
            if ((KothDirector.Phase)d.PhaseId != KothDirector.Phase.Waiting) { DenyBuzz(); return; }
            d.RPC_StartMatch();
            MiningFeedback.Play(MiningSound.Chime, transform.position, 0.8f);
            MiningFeedback.HapticBoth(0.6f, 0.15f);
        }

        private void DenyBuzz()
        {
            MiningFeedback.Play(MiningSound.Deny, transform.position, 0.6f);
            MiningFeedback.HapticBoth(0.4f, 0.1f);
        }

        // ---------------------------------------------------------- live update
        private void Update()
        {
            var d = KothDirector.Instance;
            bool hostLocal = IsLocalHost();
            foreach (var b in durationButtons) b.SetEnabled(hostLocal);
            foreach (var b in modifierButtons) b.SetEnabled(hostLocal);
            startBtn.SetEnabled(d == null || hostLocal);

            if (d == null)
            {
                hostLine.text = "Offline — practice mode (any player)";
                statusLine.text = KingOfTheHillSystem.Instance != null && KingOfTheHillSystem.Instance.LocalMatchLive
                    ? "Practice live — " + Mathf.CeilToInt(KingOfTheHillSystem.Instance.LocalMatchSecondsLeft) + "s · "
                      + KothModifierInfo.Display(KingOfTheHillSystem.Instance.LocalModifier)
                    : "Press START MATCH to begin a solo practice.";
                return;
            }

            var host = d.CurrentHost();
            hostLine.text = host == Fusion.PlayerRef.None
                ? "Longest in lobby: —"
                : "Longest in lobby: Player " + host.PlayerId + (hostLocal ? "  (that's you!)" : "");

            var sb = new StringBuilder();
            var phase = (KothDirector.Phase)d.PhaseId;
            sb.Append("Duration ").Append(Mathf.RoundToInt(d.MatchDurationSeconds)).Append("s · Modifier ").Append(KothModifierInfo.Display((KothModifier)d.ModifierId));
            sb.Append('\n');
            switch (phase)
            {
                case KothDirector.Phase.Waiting:
                    int n = d.ActivePlayerCount();
                    sb.Append("Waiting for host… (").Append(n).Append(" player").Append(n == 1 ? "" : "s").Append(" in lobby)");
                    break;
                case KothDirector.Phase.Countdown:
                    sb.Append("STARTING IN ").Append(Mathf.CeilToInt(d.PhaseTimeRemaining())).Append("s!");
                    break;
                case KothDirector.Phase.Live:
                    sb.Append("LIVE — ").Append(Mathf.CeilToInt(d.PhaseTimeRemaining())).Append("s left · King: ")
                      .Append(d.Leader == Fusion.PlayerRef.None ? "—" : ("Player " + d.Leader.PlayerId));
                    break;
                case KothDirector.Phase.Ending:
                    sb.Append("Winner: ").Append(d.Winner == Fusion.PlayerRef.None ? "nobody" : ("Player " + d.Winner.PlayerId))
                      .Append(" · resetting in ").Append(Mathf.CeilToInt(d.PhaseTimeRemaining())).Append("s");
                    break;
            }
            statusLine.text = sb.ToString();
        }

        private static bool IsLocalHost()
        {
            var d = KothDirector.Instance;
            return d != null && d.LocalIsHost();
        }

        // ---------------------------------------------------------- tiny primitive helpers
        private static GameObject Prim(PrimitiveType t, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(t);
            var c = go.GetComponent<Collider>(); if (c != null) Destroy(c);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localRotation = rot; go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                var mat = new Material(r.sharedMaterial != null ? r.sharedMaterial.shader : Shader.Find("Standard"));
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                if (mat.HasProperty("_Color"))     mat.SetColor("_Color",     color);
                mat.color = color; r.sharedMaterial = mat;
            }
            return go;
        }

        private static TextMesh Text(Transform parent, Vector3 pos, string s, Color c, float size)
        {
            var go = new GameObject("T_" + s);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var tm = go.AddComponent<TextMesh>();
            tm.text = s;
            tm.characterSize = size;
            tm.fontSize = 72;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = c;
            return tm;
        }
    }

    /// <summary>A chunky physical button on the KOTH board; gorilla punches trigger it.</summary>
    public class KothArenaButton : MonoBehaviour
    {
        private System.Action onClick;
        private Renderer plateRenderer;
        private TextMesh label;
        private Color accent = new Color(0.22f, 0.5f, 0.9f);
        private Color disabled = new Color(0.25f, 0.25f, 0.3f);
        private bool interactable = true;
        private float nextClickTime;

        public static KothArenaButton Create(Transform parent, Vector3 localPos, Vector3 scale, string text, System.Action onClick)
        {
            var root = new GameObject("KothButton_" + text.Replace('\n', ' '));
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;

            var btn = root.AddComponent<KothArenaButton>();
            btn.onClick = onClick;

            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = "Plate";
            plate.transform.SetParent(root.transform, false);
            plate.transform.localPosition = Vector3.zero;
            plate.transform.localScale = scale;
            plate.GetComponent<Collider>().isTrigger = true;
            btn.plateRenderer = plate.GetComponent<Renderer>();
            btn.ApplyColor(btn.accent);

            var lblGo = new GameObject("Label");
            lblGo.transform.SetParent(root.transform, false);
            lblGo.transform.localPosition = new Vector3(0f, 0f, -scale.z * 0.55f);
            var tm = lblGo.AddComponent<TextMesh>();
            tm.text = text;
            tm.characterSize = 0.045f;
            tm.fontSize = 72;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = Color.white;
            btn.label = tm;

            var trigger = plate.AddComponent<KothArenaButtonTrigger>();
            trigger.owner = btn;

            return btn;
        }

        public void SetAccent(Color c) { accent = c; ApplyColor(interactable ? accent : disabled); }

        public void SetEnabled(bool v)
        {
            interactable = v;
            ApplyColor(v ? accent : disabled);
            if (label != null) label.color = v ? Color.white : new Color(0.65f, 0.65f, 0.7f);
        }

        private void ApplyColor(Color c)
        {
            if (plateRenderer == null || plateRenderer.sharedMaterial == null) return;
            var m = plateRenderer.sharedMaterial;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color"))     m.SetColor("_Color",     c);
            m.color = c;
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", c * 0.6f);
            m.EnableKeyword("_EMISSION");
        }

        public void Punch()
        {
            if (Time.time < nextClickTime) return;
            nextClickTime = Time.time + 0.25f;
            onClick?.Invoke();
        }
    }

    /// <summary>Gorilla-hand trigger watcher, lives on the physical plate collider of a <see cref="KothArenaButton"/>.</summary>
    public class KothArenaButtonTrigger : MonoBehaviour
    {
        [System.NonSerialized] public KothArenaButton owner;

        private void OnTriggerEnter(Collider other)
        {
            if (owner == null) return;
            if (!LocalPlayerUtil.IsLocalPlayer(other)) return;
            owner.Punch();
        }
    }
}
