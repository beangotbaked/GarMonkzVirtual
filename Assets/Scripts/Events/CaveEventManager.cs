namespace GarMonkz.Events
{
    using GarMonkz.Mining;
    using GarMonkz.Networking;
    using UnityEngine;

    public enum CaveEventKind { GoldenMeteor = 0, PrismaticRift = 1 }

    [System.Serializable]
    public class CaveEventSettings
    {
        public string displayName = "Event";
        [Tooltip("Possible spawn spots; name them 'Zone N · X' so the announcement can say where it landed.")]
        public Transform[] spawnPoints;
        public EventCrystalNode node;
        public int maxHealth = 40;
        public float intervalSeconds = 240f;
        [Tooltip("How long it stays before despawning if nobody breaks it.")]
        public float durationSeconds = 120f;
        public OreChunk rewardChunk;
        [Tooltip("A reward chunk drops for every this-much damage the local player deals.")]
        public int damagePerReward = 8;
        [Tooltip("Extra chunks for the player who lands the final hit.")]
        public int breakBonusDrops = 2;
        public int xpPerHit = 5;
        public int xpBreakBonus = 100;
        public Color color = Color.yellow;
    }

    /// <summary>
    /// Local side of the rare cave events. The networked CaveEventDirector (Fusion Shared Mode) owns the timers,
    /// spawn point and shared HP and pushes them here every frame; this shows/hides the event crystal, plays the
    /// rumble / siren / announcement / rift atmosphere, forwards pickaxe hits and pays the local player's drops + XP.
    /// With no network session it runs the same timers locally, so events still happen offline.
    /// </summary>
    public class CaveEventManager : MonoBehaviour
    {
        public static CaveEventManager Instance { get; private set; }

        [SerializeField] private CaveEventSettings meteor = new CaveEventSettings();
        [SerializeField] private CaveEventSettings rift = new CaveEventSettings();
        [SerializeField] private EventAnnouncer announcer;

        [Header("Rift atmosphere")]
        [SerializeField] private Color riftAmbient = new Color(0.3f, 0.14f, 0.42f);
        [SerializeField] private Color riftFogColor = new Color(0.32f, 0.1f, 0.48f);
        [SerializeField] private float riftFogDensity = 0.035f;
        [SerializeField] private float atmosphereBlendSeconds = 2f;
        [Tooltip("Lightning/glitter that surrounds the player during the rift (follows the head).")]
        [SerializeField] private ParticleSystem riftStorm;

        [Header("Offline")]
        [Tooltip("Seconds to wait for a network session before running the event timers locally.")]
        [SerializeField] private float offlineGraceSeconds = 15f;

        private class Runtime
        {
            public bool active; public int point; public int hp; public int serial = -1;
            public bool contributed; public int damageAccum; public bool bonusGiven;
            public float offlineNext; public float offlineExpire;
        }

        private readonly Runtime[] rt = { new Runtime(), new Runtime() };
        private CaveEventDirector director;
        private float startTime;
        private Color baseAmbient, baseFogColor;
        private bool baseFog;
        private float baseFogDensity;
        private float riftBlend, riftTarget;

        public bool HasDirector => director != null;
        public bool IsOfflineMode { get; private set; }
        public int LastRewardDrops { get; private set; }
        /// <summary>True while the Prismatic Rift atmosphere is blending in or held at full.
        /// CaveAtmosphereController defers its direct RenderSettings write during this window so
        /// CaveEventManager's rift tint (blended on top of zone darkness) is the last cave write.</summary>
        public bool IsRiftActive => rt[(int)CaveEventKind.PrismaticRift].active || riftBlend > 0.01f;

        public CaveEventSettings Settings(CaveEventKind k) => k == CaveEventKind.GoldenMeteor ? meteor : rift;
        public int PointCount(CaveEventKind k) => Mathf.Max(1, Settings(k).spawnPoints.Length);
        public bool IsActive(CaveEventKind k) => rt[(int)k].active;
        public int CurrentHP(CaveEventKind k) => rt[(int)k].hp;
        public int CurrentPoint(CaveEventKind k) => rt[(int)k].point;

        private void Awake()
        {
            Instance = this;
            startTime = Time.time;
            baseAmbient = RenderSettings.ambientLight; baseFog = RenderSettings.fog; baseFogColor = RenderSettings.fogColor; baseFogDensity = RenderSettings.fogDensity;
            rt[0].offlineNext = Time.time + meteor.intervalSeconds;
            rt[1].offlineNext = Time.time + rift.intervalSeconds;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            RenderSettings.ambientLight = baseAmbient; RenderSettings.fog = baseFog; RenderSettings.fogColor = baseFogColor; RenderSettings.fogDensity = baseFogDensity;
        }

        // ---------------- network side ----------------
        public void AttachDirector(CaveEventDirector d)
        {
            director = d;
            IsOfflineMode = false;
            for (int k = 0; k < 2; k++) if (rt[k].active) { Settings((CaveEventKind)k).node.Hide(false); rt[k].active = false; StopAtmosphere((CaveEventKind)k); }
        }

        public void DetachDirector(CaveEventDirector d)
        {
            if (director != d) return;
            director = null;
            rt[0].offlineNext = Time.time + meteor.intervalSeconds;
            rt[1].offlineNext = Time.time + rift.intervalSeconds;
        }

        /// <summary>Called by the director every frame with the replicated event state.</summary>
        public void ApplyState(CaveEventKind k, bool active, int point, int hp, int serial)
        {
            var r = rt[(int)k];
            var s = Settings(k);
            if (active && (!r.active || serial != r.serial)) Begin(k, point, hp, serial);
            else if (active && hp < r.hp) { r.hp = hp; s.node.SetHP(hp, s.maxHealth); s.node.Punch(); }
            else if (!active && r.active) End(k, hp <= 0);
        }

        // ---------------- event flow ----------------
        private void Begin(CaveEventKind k, int point, int hp, int serial)
        {
            var r = rt[(int)k]; var s = Settings(k);
            if (s.spawnPoints == null || s.spawnPoints.Length == 0 || s.node == null) return;
            r.active = true; r.point = Mathf.Clamp(point, 0, s.spawnPoints.Length - 1); r.hp = hp; r.serial = serial;
            r.contributed = false; r.damageAccum = 0; r.bonusGiven = false;
            s.node.Show(s.spawnPoints[r.point]);
            s.node.SetHP(hp, s.maxHealth);
            string zone = ZoneName(s.spawnPoints[r.point]);
            var at = HeadPosition();
            if (k == CaveEventKind.GoldenMeteor)
            {
                Announce("GOLDEN METEOR CRYSTAL\n<size=55%>crashed into " + zone + "! Mine it for Golden Shards ($" + Price(s) + " each)</size>", s.color);
                MiningFeedback.Play(MiningSound.Rumble, at, 1f);
                MiningFeedback.HapticBoth(0.6f, 1.2f);
            }
            else
            {
                Announce("PRISMATIC RIFT TITAN\n<size=55%>tore open in " + zone + "! Huge Rift Cores ($" + Price(s) + " each) + bonus XP</size>", s.color);
                MiningFeedback.Play(MiningSound.Siren, at, 0.8f);
                MiningFeedback.Play(MiningSound.Chime, at, 0.9f);
                MiningFeedback.Play(MiningSound.Rumble, at, 1f);
                MiningFeedback.HapticBoth(0.8f, 1.5f);
                riftTarget = 1f;
                if (riftStorm != null) riftStorm.Play(true);
            }
        }

        private void End(CaveEventKind k, bool broken)
        {
            var r = rt[(int)k]; var s = Settings(k);
            r.active = false;
            s.node.Hide(broken);
            if (broken)
            {
                Announce(s.displayName.ToUpper() + " SHATTERED!" + (r.contributed ? "\n<size=55%>+" + s.xpBreakBonus + " XP for helping</size>" : ""), s.color, 4f);
                MiningFeedback.Play(MiningSound.Shatter, HeadPosition(), 0.8f);
                if (r.contributed && PlayerProgress.Instance != null) { PlayerProgress.Instance.AddXp(s.xpBreakBonus); PlayerProgress.Instance.RegisterEventBreak((int)k); }
            }
            else Announce(s.displayName + " faded back into the rock...", new Color(0.7f, 0.7f, 0.75f), 3.5f);
            StopAtmosphere(k);
        }

        private void StopAtmosphere(CaveEventKind k)
        {
            if (k != CaveEventKind.PrismaticRift) return;
            riftTarget = 0f;
            if (riftStorm != null) riftStorm.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>Pickaxe hit on an event crystal by the local player. Returns true if it did damage.</summary>
        public bool Hit(CaveEventKind k, int damage, Vector3 point)
        {
            var r = rt[(int)k]; var s = Settings(k);
            if (!r.active || r.hp <= 0 || damage <= 0) return false;

            r.contributed = true;
            if (PlayerProgress.Instance != null) PlayerProgress.Instance.AddXp(s.xpPerHit);
            r.damageAccum += damage;
            while (r.damageAccum >= s.damagePerReward) { r.damageAccum -= s.damagePerReward; SpawnReward(s, point); }
            if (r.hp - damage <= 0 && !r.bonusGiven)
            {
                r.bonusGiven = true;
                for (int i = 0; i < s.breakBonusDrops; i++) SpawnReward(s, point);
            }

            s.node.Punch();
            if (director != null) director.RPC_Hit((int)k, damage);
            else
            {
                r.hp = Mathf.Max(0, r.hp - damage);
                s.node.SetHP(r.hp, s.maxHealth);
                if (r.hp == 0) { End(k, true); r.offlineNext = Time.time + s.intervalSeconds; }
            }
            return true;
        }

        private void SpawnReward(CaveEventSettings s, Vector3 point)
        {
            if (s.rewardChunk == null) return;
            var c = Instantiate(s.rewardChunk, point + Vector3.up * 0.25f + Random.insideUnitSphere * 0.08f, Random.rotation);
            c.GetComponent<Rigidbody>().linearVelocity = (Vector3.up + Random.insideUnitSphere * 0.6f).normalized * 1.8f;
            LastRewardDrops++;
        }

        /// <summary>Starts an event now (state authority / offline), e.g. for testing or admin tools.</summary>
        public void ForceStart(CaveEventKind k)
        {
            if (director != null) director.RPC_ForceStart((int)k);
            else rt[(int)k].offlineNext = 0f;
        }

        [ContextMenu("Trigger Golden Meteor Now")] private void ForceMeteor() => ForceStart(CaveEventKind.GoldenMeteor);
        [ContextMenu("Trigger Prismatic Rift Now")] private void ForceRift() => ForceStart(CaveEventKind.PrismaticRift);

        // ---------------- per frame ----------------
        private void Update()
        {
            if (director == null && Time.time - startTime > offlineGraceSeconds && !RunnerRunning())
            {
                IsOfflineMode = true;
                for (int k = 0; k < 2; k++)
                {
                    var r = rt[k]; var s = Settings((CaveEventKind)k);
                    if (!r.active && Time.time >= r.offlineNext)
                    {
                        Begin((CaveEventKind)k, Random.Range(0, PointCount((CaveEventKind)k)), s.maxHealth, r.serial + 1);
                        r.offlineExpire = Time.time + s.durationSeconds;
                    }
                    else if (r.active && Time.time >= r.offlineExpire)
                    {
                        End((CaveEventKind)k, false);
                        r.offlineNext = Time.time + s.intervalSeconds;
                    }
                }
            }
            riftBlend = Mathf.MoveTowards(riftBlend, riftTarget, Time.deltaTime / Mathf.Max(0.01f, atmosphereBlendSeconds));
            // CaveAtmosphereController is the preferred zone-darkness baseline (trigger-volume-based, Zones 3-6).
            // Fall back to HeadlampController (bounds-based) if CaveAtmosphereController is absent.
            // The rift storm tint is then blended on top of whichever baseline is active.
            var atmo = GarMonkz.Mining.CaveAtmosphereController.Instance;
            bool hasAtmo = atmo != null && atmo.isActiveAndEnabled;
            var zoneLight = GarMonkz.Shop.HeadlampController.Instance;
            bool zoned = zoneLight != null && zoneLight.isActiveAndEnabled;
            var amb0     = hasAtmo ? atmo.ZoneAmbient    : zoned ? zoneLight.ZoneAmbient    : baseAmbient;
            var fogCol0  = hasAtmo ? atmo.ZoneFogColor   : zoned ? zoneLight.ZoneFogColor   : baseFogColor;
            float fogDen0 = hasAtmo ? atmo.ZoneFogDensity : zoned ? zoneLight.ZoneFogDensity : (baseFog ? baseFogDensity : 0f);
            RenderSettings.ambientLight = Color.Lerp(amb0, riftAmbient, riftBlend);
            RenderSettings.fog = hasAtmo || zoned || baseFog || riftBlend > 0.01f;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Color.Lerp(fogCol0, riftFogColor, riftBlend);
            RenderSettings.fogDensity = Mathf.Lerp(fogDen0, riftFogDensity, riftBlend);
            if (riftStorm != null && riftBlend > 0f) riftStorm.transform.position = HeadPosition();
        }

        // ---------------- helpers ----------------
        public string StatusLine()
        {
            string Line(CaveEventKind k, string label, string hex)
            {
                var r = rt[(int)k]; var s = Settings(k);
                if (r.active) return "<color=" + hex + ">" + label + " ACTIVE in " + ZoneName(s.spawnPoints[r.point]) + "!</color>";
                float secs = director != null ? director.SecondsUntil(k) : Mathf.Max(0f, r.offlineNext - Time.time);
                return label + " in " + Mathf.FloorToInt(secs / 60f) + ":" + Mathf.FloorToInt(secs % 60f).ToString("00");
            }
            return Line(CaveEventKind.GoldenMeteor, "Golden Meteor", "#FFD24A") + "   ·   " + Line(CaveEventKind.PrismaticRift, "Rift Titan", "#C98BFF");
        }

        private int Price(CaveEventSettings s) => s.rewardChunk != null && PlayerEconomyManager.Instance != null ? PlayerEconomyManager.Instance.PriceOf(s.rewardChunk.Type) : 0;

        private void Announce(string msg, Color c, float seconds = 6f) { if (announcer != null) announcer.Show(msg, c, seconds); }

        private static string ZoneName(Transform point)
        {
            if (point == null) return "the caves";
            int i = point.name.IndexOf(" ·", System.StringComparison.Ordinal);
            return i > 0 ? point.name.Substring(0, i) : point.name;
        }

        private static Vector3 HeadPosition()
        {
            var p = GorillaLocomotion.Player.Instance;
            return p != null ? p.headCollider.transform.position : Vector3.zero;
        }

        private static bool RunnerRunning()
        {
            var runner = FindFirstObjectByType<Fusion.NetworkRunner>();
            return runner != null && runner.IsRunning;
        }
    }
}
