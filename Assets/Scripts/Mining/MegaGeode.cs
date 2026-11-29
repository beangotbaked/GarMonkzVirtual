namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Damage rule of a Co-Op Mega-Geode: its shield only lets damage through when 2+ different players have swung at it
    /// within the co-op window, or when both of its star weak spots are struck within the star window (any players -
    /// a solo player can dual-wield two pickaxes). The star combo deals extra damage.
    /// </summary>
    public class MegaGeodeHitTracker
    {
        private readonly Dictionary<int, float> lastHit = new Dictionary<int, float>();
        private readonly float[] starTime = { -99f, -99f };

        /// <returns>Damage that gets through (0 = blocked by the shield).</returns>
        public int Register(int player, int damage, int star, float now, float coopWindow, float starWindow, int starMultiplier, out int players, out bool viaStars)
        {
            lastHit[player] = now;
            players = 0;
            foreach (var t in lastHit.Values) if (now - t <= coopWindow) players++;
            viaStars = false;
            if (star == 0 || star == 1)
            {
                starTime[star] = now;
                if (now - starTime[1 - star] <= starWindow)
                {
                    viaStars = true;
                    starTime[0] = starTime[1] = -99f;
                    return damage * starMultiplier;
                }
            }
            return players >= 2 ? damage : 0;
        }
    }

    /// <summary>
    /// A massive Co-Op Mega-Geode node (Zones 3-6). A shimmering shield blocks normal mining: two or more players must
    /// swing at it within <see cref="coopWindow"/> seconds of each other, or someone must strike both purple 4-point star
    /// weak spots at (almost) the same time. When its health runs out it shatters into a huge shower of high-value
    /// crystals for every player nearby (each client spawns its own loot), then regrows.
    /// Online, the networked MegaGeodeDirector (Fusion Shared Mode, master client) owns health/shield/regrow and this
    /// component renders it; offline it simulates itself (only the star combo can work alone).
    /// </summary>
    public class MegaGeode : MonoBehaviour, IMineable
    {
        private static readonly List<MegaGeode> all = new List<MegaGeode>();
        public static IReadOnlyList<MegaGeode> All => all;
        public static MegaGeode ByIndex(int index) { foreach (var g in all) if (g != null && g.index == index) return g; return null; }

        /// <summary>Set by the networking layer: sends a hit to the session's state authority. Null = offline.</summary>
        public static System.Action<int, int, int> SendHit;

        [SerializeField] private int index;
        [SerializeField] private int zone = 3;
        [SerializeField] private int maxHealth = 80;
        [SerializeField] private float coopWindow = 2f;
        [SerializeField] private float starWindow = 0.5f;
        [SerializeField] private int starComboMultiplier = 3;
        [SerializeField] private float regrowSeconds = 240f;

        [Header("Parts")]
        [SerializeField] private GameObject body;
        [SerializeField] private GameObject remnant;
        [SerializeField] private Renderer shield;
        [SerializeField] private Transform[] stars = new Transform[2];
        [SerializeField] private Renderer[] starRenderers;
        [SerializeField] private TMP_Text label;
        [SerializeField] private Light coreLight;
        [SerializeField] private Color glowColor = new Color(0.75f, 0.35f, 1f);
        [SerializeField] private float starHitRadius = 0.24f;

        [Header("Loot")]
        [Tooltip("Common first, rare last.")]
        [SerializeField] private OreChunk[] rewardPrefabs;
        [SerializeField] private int rewardCount = 16;
        [SerializeField] private float rewardRadius = 15f;

        private readonly MegaGeodeHitTracker localTracker = new MegaGeodeHitTracker();
        private MaterialPropertyBlock block;
        private Vector3 shieldScale;
        private float ripple, openFlash;
        private readonly float[] starFlash = new float[2];
        private float shieldDownUntil, regrowAt;
        private int shownSerial = -1;
        private bool networked;
        private string feedback; private float feedbackUntil;
        private Transform viewer;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        public int Index => index;
        public int Zone => zone;
        public int MaxHealth => maxHealth;
        public float CoopWindow => coopWindow;
        public float StarWindow => starWindow;
        public int StarComboMultiplier => starComboMultiplier;
        public float RegrowSeconds => regrowSeconds;
        public int Health { get; private set; }
        public int BreakCount { get; private set; }
        public int Showers { get; private set; }
        public bool IsBroken => Health <= 0;
        public bool ShieldDown => Time.time < shieldDownUntil;
        public Transform[] Stars => stars;
        public int LastResult { get; private set; } = -1;   // 0 blocked, 1 co-op hit, 2 star combo
        public int LastDamage { get; private set; }

        private void Awake()
        {
            Health = maxHealth;
            block = new MaterialPropertyBlock();
            if (shield != null) shieldScale = shield.transform.localScale;
        }

        private void OnEnable() { if (!all.Contains(this)) all.Add(this); }
        private void OnDisable() => all.Remove(this);

        // ---------------- hits ----------------
        public bool ReceiveHit(int damage, int pickaxeTier, Vector3 hitPoint)
        {
            if (IsBroken) return false;
            int star = StarAt(hitPoint);
            if (star >= 0) starFlash[star] = 1f;
            ripple = 1f;
            if (SendHit != null) SendHit(index, damage, star);   // online: the state authority decides
            else LocalHit(0, damage, star);                       // offline
            return true;
        }

        /// <summary>Which star weak spot (0/1) a hit point is on, or -1.</summary>
        public int StarAt(Vector3 point)
        {
            for (int i = 0; i < stars.Length; i++)
                if (stars[i] != null && (stars[i].position - point).sqrMagnitude <= starHitRadius * starHitRadius) return i;
            return -1;
        }

        /// <summary>Offline simulation of the authority's rule (also used by tests).</summary>
        public int LocalHit(int player, int damage, int star)
        {
            if (networked || IsBroken) return -1;
            int dmg = localTracker.Register(player, damage, star, Time.time, coopWindow, starWindow, starComboMultiplier, out int players, out bool viaStars);
            if (dmg > 0)
            {
                Health = Mathf.Max(0, Health - dmg);
                shieldDownUntil = Time.time + coopWindow;
                if (Health == 0) { BreakCount++; regrowAt = Time.time + regrowSeconds; Shatter(); }
            }
            ShowFeedback(dmg > 0 ? (viaStars ? 2 : 1) : 0, players, dmg);
            return dmg;
        }

        // ---------------- network state ----------------
        /// <summary>Called every render frame by the networked director with the shared state.</summary>
        public void ApplyNetworkState(int health, int serial, float shieldDownRemaining, float regrowRemaining)
        {
            networked = true;
            Health = health;
            shieldDownUntil = Time.time + shieldDownRemaining;
            regrowAt = Time.time + regrowRemaining;
            if (shownSerial < 0) shownSerial = serial;            // joined late: don't replay old shatters
            else if (serial != shownSerial) { shownSerial = serial; BreakCount++; Shatter(); }
        }

        public void ReleaseNetworkState() => networked = false;

        /// <summary>Result of a hit (from the authority): 0 blocked by the shield, 1 co-op damage, 2 star combo.</summary>
        public void ShowFeedback(int result, int players, int damage)
        {
            LastResult = result; LastDamage = damage;
            var p = transform.position + Vector3.up * 1.0f;
            if (result == 0)
            {
                ripple = 1f;
                MiningFeedback.Play(MiningSound.Deny, p, 0.45f, 0.8f);
                Say("SHIELDED!\n<size=70%>Swing together with a teammate\nor strike BOTH stars at once</size>", new Color(0.8f, 0.6f, 1f));
            }
            else
            {
                openFlash = 1f;
                MiningFeedback.Play(MiningSound.Crack, p, 0.7f, result == 2 ? 0.8f : 1f);
                CaveGlowFX.Sparks(p, glowColor, result == 2 ? 30 : 16);
                Say(result == 2 ? "STAR STRIKE! -" + damage : "TEAMWORK! -" + damage + (players >= 2 ? "  (" + players + " miners)" : ""), result == 2 ? new Color(1f, 0.85f, 0.4f) : new Color(0.5f, 1f, 0.7f));
            }
        }

        private void Say(string text, Color color)
        {
            feedback = "<color=#" + ColorUtility.ToHtmlStringRGB(color) + ">" + text + "</color>";
            feedbackUntil = Time.time + 1.6f;
        }

        // ---------------- shatter ----------------
        private void Shatter()
        {
            var center = transform.position + Vector3.up * 0.9f;
            CaveGlowFX.Burst(center, glowColor, 90, 9f);
            MiningFeedback.Play(MiningSound.Explosion, center, 0.9f);
            MiningFeedback.Play(MiningSound.Shatter, center, 1f);
            var player = GorillaLocomotion.Player.Instance;
            if (player == null || rewardPrefabs == null || rewardPrefabs.Length == 0) return;
            if ((player.headCollider.transform.position - center).magnitude > rewardRadius) return;   // only miners nearby
            for (int i = 0; i < rewardCount; i++)
            {
                int k = Mathf.Min(rewardPrefabs.Length - 1, Mathf.FloorToInt(Mathf.Pow(Random.value, 1.8f) * rewardPrefabs.Length)); // rare ones less often
                var prefab = rewardPrefabs[k];
                if (prefab == null) continue;
                var c = Instantiate(prefab, center + Random.insideUnitSphere * 0.4f, Random.rotation);
                var rb = c.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    var dir = (Random.onUnitSphere + Vector3.up * 1.2f).normalized;
                    rb.linearVelocity = dir * Random.Range(2f, 4.5f);
                    rb.angularVelocity = Random.insideUnitSphere * 8f;
                }
            }
            Showers++;
            MiningFeedback.HapticBoth(0.9f, 0.35f);
            FloatingPopup.Show("MEGA-GEODE SHATTERED!", center + Vector3.up * 0.6f, glowColor * 1.3f, 0.08f, 2.5f);
        }

        // ---------------- visuals ----------------
        private void Update()
        {
            if (!networked && IsBroken && Time.time >= regrowAt) Health = maxHealth; // offline regrow

            bool broken = IsBroken;
            if (body != null && body.activeSelf == broken) body.SetActive(!broken);
            if (remnant != null && remnant.activeSelf != broken) remnant.SetActive(broken);

            ripple = Mathf.MoveTowards(ripple, 0f, Time.deltaTime * 2.5f);
            openFlash = Mathf.MoveTowards(openFlash, 0f, Time.deltaTime * 2f);
            if (shield != null)
            {
                shield.enabled = !broken;
                bool down = ShieldDown;
                float shimmer = 0.5f + 0.5f * Mathf.Sin(Time.time * 3.1f + index) * Mathf.Sin(Time.time * 1.7f);
                // a faint shimmering film that flares bright only when it blocks a swing
                float a = down ? 0.015f + 0.03f * Mathf.PerlinNoise(Time.time * 20f, index) : 0.06f + 0.05f * shimmer + 0.3f * ripple;
                var c = glowColor; c.a = a;
                shield.GetPropertyBlock(block);
                block.SetColor(BaseColorId, c);
                block.SetColor(EmissionId, glowColor * (down ? 0.03f : 0.08f + 0.18f * shimmer + 1.6f * ripple));
                shield.SetPropertyBlock(block);
                shield.transform.localScale = shieldScale * (1f + 0.015f * Mathf.Sin(Time.time * 2.3f) + 0.04f * ripple);
            }
            for (int i = 0; i < stars.Length && i < starFlash.Length; i++)
            {
                starFlash[i] = Mathf.MoveTowards(starFlash[i], 0f, Time.deltaTime * 2f);
                if (stars[i] == null) continue;
                stars[i].gameObject.SetActive(!broken);
                float pulse = 1f + 0.12f * Mathf.Sin(Time.time * 4f + i * 1.7f) + 0.5f * starFlash[i];
                stars[i].localScale = Vector3.one * pulse;
            }
            if (starRenderers != null)
                foreach (var r in starRenderers)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(block);
                    block.SetColor(EmissionId, new Color(0.75f, 0.3f, 1f) * (1.6f + 0.8f * Mathf.Sin(Time.time * 4f)));
                    r.SetPropertyBlock(block);
                }
            if (coreLight != null)
            {
                coreLight.color = glowColor;
                coreLight.enabled = !broken; // shattered geode: dark until it regrows
                coreLight.intensity = broken ? 0f : 1.6f + 0.4f * Mathf.Sin(Time.time * 1.3f) + 3f * openFlash;
            }
            UpdateLabel(broken);
        }

        private void UpdateLabel(bool broken)
        {
            if (label == null) return;
            if (viewer == null && GorillaLocomotion.Player.Instance != null) viewer = GorillaLocomotion.Player.Instance.headCollider.transform;
            if (viewer != null)
            {
                var d = label.transform.position - viewer.position; d.y = 0f;
                if (d.sqrMagnitude > 0.01f) label.transform.rotation = Quaternion.LookRotation(d, Vector3.up);
            }
            string status;
            if (broken)
            {
                int s = Mathf.Max(0, Mathf.CeilToInt(regrowAt - Time.time));
                status = "<color=#9AA0AA>Shattered - regrowing " + s / 60 + ":" + (s % 60).ToString("00") + "</color>";
            }
            else if (Time.time < feedbackUntil) status = feedback;
            else if (ShieldDown) status = "<color=#7CFC00>SHIELD DOWN! KEEP SWINGING!</color>";
            else status = "<color=#C9A0FF>SHIELDED</color>\n<size=70%>2+ miners swinging together\nor both purple stars at once</size>";
            label.text = "<b>CO-OP MEGA-GEODE</b>\n<size=80%>" + (broken ? "" : Health + " / " + maxHealth + " HP") + "</size>\n<size=60%>" + status + "</size>";
        }
    }
}
