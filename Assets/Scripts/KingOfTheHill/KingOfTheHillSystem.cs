namespace GarMonkz.KingOfTheHill
{
    using GarMonkz.Events;
    using GarMonkz.Mining;
    using GarMonkz.Networking;
    using GarMonkz.Overworld;
    using GarMonkz.Survival;
    using UnityEngine;

    /// <summary>
    /// Local-only coordinator that ties the <see cref="KingOfTheHillArena"/> to the networked
    /// <see cref="KothDirector"/>. It handles:
    /// <list type="bullet">
    ///   <item>Posting the local player's "in hill" reports to the director while a match is live.</item>
    ///   <item>Applying the current <see cref="KothModifier"/> to the local Gorilla rig while live and
    ///       reverting it when the round ends or the player leaves the arena.</item>
    ///   <item>Showing phase banners (Countdown / Live / Winner) via <see cref="EventAnnouncer"/>.</item>
    ///   <item>Driving a tiny floating "crown" marker above the current leader during a live match.</item>
    /// </list>
    /// A single instance is spawned by <see cref="GarMonkzFeatureBootstrapper"/>.
    /// </summary>
    public class KingOfTheHillSystem : MonoBehaviour
    {
        public static KingOfTheHillSystem Instance { get; private set; }

        public KingOfTheHillArena Arena { get; private set; }
        public KothSettingsBoard Board { get; private set; }
        public KothLocalLeaderCrown Crown { get; private set; }
        public KothModifierApplier Modifier { get; private set; }

        [Header("Placement")]
        [SerializeField] private Vector3 arenaCenter = new Vector3(240f, 6f, 60f);

        private EventAnnouncer announcer;
        private int lastAnnouncedPhase = -1;
        private Fusion.PlayerRef lastAnnouncedWinner = Fusion.PlayerRef.None;
        private float nextLocalFallbackScoreTick;
        private float waitingSince = -1f;
        private const float AutoStartAfterSeconds = 45f;

        // Local-only fallback state (when no Fusion runner is running).
        private bool localMatchLive;
        private float localMatchEndsAt;
        private float localScore;
        private KothModifier localModifier = KothModifier.Normal;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;

            // Build the arena far above the Mines (empty overworld airspace), so it doesn't collide
            // with anything else in the scene. Portal retargeting will point at the spawn pad.
            var arenaGo = new GameObject("King Of The Hill Arena");
            arenaGo.transform.SetParent(transform, false);
            arenaGo.transform.position = arenaCenter;
            Arena = arenaGo.AddComponent<KingOfTheHillArena>();

            // Settings board at the spawn pad.
            if (Arena.SettingsBoardAnchor != null)
            {
                var boardGo = new GameObject("KOTH Host Settings Board");
                boardGo.transform.SetParent(Arena.SettingsBoardAnchor, false);
                Board = boardGo.AddComponent<KothSettingsBoard>();
            }

            // Modifier applier lives on the system, not on the rig (singleton).
            Modifier = gameObject.AddComponent<KothModifierApplier>();

            // Local leader crown — tiny world-space marker that follows whoever currently leads.
            var crownGo = new GameObject("KOTH Leader Crown");
            crownGo.transform.SetParent(transform, false);
            Crown = crownGo.AddComponent<KothLocalLeaderCrown>();

            // Return portal — stepping through it drops you back at the Overworld hub origin.
            if (Arena.ReturnPortalAnchor != null)
            {
                var returnGo = new GameObject("KOTH Return Portal");
                returnGo.transform.SetParent(Arena.ReturnPortalAnchor, false);
                returnGo.AddComponent<KothReturnPortal>();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public Vector3 StagingSpawnPosition
        {
            get
            {
                if (Arena != null && Arena.SpawnPad != null)
                    return Arena.SpawnPad.position + Vector3.up * 0.5f;
                return arenaCenter + new Vector3(0f, 0.5f, -16f);
            }
        }

        private void Update()
        {
            if (Arena == null) return;
            if (announcer == null) announcer = Object.FindFirstObjectByType<EventAnnouncer>();

            var director = KothDirector.Instance;
            var localPos = GorillaLocomotion.Player.Instance != null
                ? GorillaLocomotion.Player.Instance.headCollider.transform.position
                : Vector3.zero;
            bool isInHill = Arena.IsInHill(localPos);

            if (director != null)
            {
                director.LocalTick(isInHill);
                ApplyPhaseFeedback(director);
                UpdateCrown(director);
                MaybeAutoStart(director);
            }
            else
            {
                // Offline fallback: solo practice. The local player can freely tick a local score so
                // the hill mechanic is at least demonstrable without a Fusion session.
                LocalOfflineTick(isInHill);
            }
        }

        private void ApplyPhaseFeedback(KothDirector director)
        {
            var phase = (KothDirector.Phase)director.PhaseId;
            bool isLive = phase == KothDirector.Phase.Live;
            Modifier.SetActive((KothModifier)director.ModifierId, isLive);

            if ((int)phase != lastAnnouncedPhase)
            {
                lastAnnouncedPhase = (int)phase;
                switch (phase)
                {
                    case KothDirector.Phase.Countdown:
                        Announce("ROUND STARTING!", new Color(1f, 0.9f, 0.3f), 3f);
                        MiningFeedback.Play(MiningSound.Chime, StagingSpawnPosition, 0.8f);
                        break;
                    case KothDirector.Phase.Live:
                        Announce("KING OF THE HILL — GO!", new Color(1f, 0.6f, 0.1f), 2.5f);
                        MiningFeedback.Play(MiningSound.Siren, StagingSpawnPosition, 0.9f);
                        MiningFeedback.HapticBoth(0.6f, 0.2f);
                        break;
                    case KothDirector.Phase.Ending:
                        AnnounceWinner(director);
                        break;
                    case KothDirector.Phase.Waiting:
                        lastAnnouncedWinner = Fusion.PlayerRef.None;
                        break;
                }
            }
            else if (phase == KothDirector.Phase.Ending && director.Winner != lastAnnouncedWinner)
            {
                AnnounceWinner(director);
            }
        }

        /// <summary>Kicks off an auto-countdown when 2+ players have been idle in Waiting phase for
        /// <see cref="AutoStartAfterSeconds"/>. Any client can request it; the director only honors the first.</summary>
        private void MaybeAutoStart(KothDirector director)
        {
            var phase = (KothDirector.Phase)director.PhaseId;
            if (phase != KothDirector.Phase.Waiting) { waitingSince = -1f; return; }
            if (director.ActivePlayerCount() < 2) { waitingSince = -1f; return; }
            if (waitingSince < 0f) waitingSince = Time.unscaledTime;
            if (Time.unscaledTime - waitingSince < AutoStartAfterSeconds) return;
            waitingSince = Time.unscaledTime + 60f; // dedup - back off for another minute if nothing happens
            director.RPC_RequestAutoStart();
        }

        private void AnnounceWinner(KothDirector director)
        {
            lastAnnouncedWinner = director.Winner;
            string name = director.Winner == Fusion.PlayerRef.None ? "NOBODY" : "PLAYER " + director.Winner.PlayerId;
            Announce(name + " IS KING!", new Color(1f, 0.85f, 0.2f), 6f);
            MiningFeedback.Play(MiningSound.Chime, StagingSpawnPosition, 1f);
            MiningFeedback.Play(MiningSound.Cash, StagingSpawnPosition, 0.8f);
            MiningFeedback.HapticBoth(0.8f, 0.4f);
        }

        private void UpdateCrown(KothDirector director)
        {
            if (Crown == null) return;
            bool show = (KothDirector.Phase)director.PhaseId == KothDirector.Phase.Live
                        && director.Leader != Fusion.PlayerRef.None;
            Crown.SetVisible(show);
            if (!show) return;

            // In Shared Mode each client can locate the leader's avatar by scanning
            // NetworkGorillaAppearance.Object.StateAuthority. For the owning client we parent to the
            // local head instead so the crown floats above their own real rig.
            if (director.Runner != null && director.Leader == director.Runner.LocalPlayer)
            {
                Crown.FollowLocalHead();
                return;
            }
            foreach (var a in Object.FindObjectsByType<NetworkGorillaAppearance>(FindObjectsSortMode.None))
            {
                if (a == null || a.Object == null) continue;
                if (a.Object.StateAuthority != director.Leader) continue;
                Crown.FollowTransform(a.transform);
                return;
            }
            Crown.FollowLocalHead();
        }

        private void LocalOfflineTick(bool isInHill)
        {
            if (!localMatchLive) return;
            if (Time.unscaledTime >= localMatchEndsAt)
            {
                localMatchLive = false;
                Modifier.SetActive(KothModifier.Normal, false);
                Announce("PRACTICE OVER — SCORE " + Mathf.RoundToInt(localScore), new Color(1f, 0.85f, 0.2f), 4f);
                return;
            }
            if (isInHill && Time.unscaledTime >= nextLocalFallbackScoreTick)
            {
                nextLocalFallbackScoreTick = Time.unscaledTime + 0.25f;
                localScore += 0.25f;
            }
        }

        /// <summary>Kicks off a local, non-networked practice match (used by the board when no runner is up).</summary>
        public void StartLocalPractice(float seconds, KothModifier modifier)
        {
            localMatchLive = true;
            localMatchEndsAt = Time.unscaledTime + seconds;
            localScore = 0f;
            localModifier = modifier;
            Modifier.SetActive(modifier, true);
            Announce("PRACTICE — " + KothModifierInfo.Display(modifier), new Color(0.5f, 1f, 0.6f), 3f);
        }

        public bool LocalMatchLive => localMatchLive;
        public float LocalMatchSecondsLeft => Mathf.Max(0f, localMatchEndsAt - Time.unscaledTime);
        public float LocalScore => localScore;
        public KothModifier LocalModifier => localModifier;

        private void Announce(string msg, Color c, float seconds)
        {
            if (announcer != null) announcer.Show(msg, c, seconds);
        }

        /// <summary>Public teleport that sends the local rig to the arena staging pad.</summary>
        public void TeleportToArena()
        {
            var health = PlayerHealth.Local;
            if (health != null && !health.IsDead) health.TeleportTo(StagingSpawnPosition);
        }
    }

    /// <summary>Tiny floating gold crown marker that hovers 0.6 m above its target. Used for the live leader.</summary>
    public class KothLocalLeaderCrown : MonoBehaviour
    {
        private Transform follow;
        private bool useLocalHead;
        private float bobPhase;
        private GameObject visual;

        private void Awake()
        {
            visual = BuildCrown();
            visual.transform.SetParent(transform, false);
            SetVisible(false);
        }

        public void SetVisible(bool v)
        {
            if (visual != null) visual.SetActive(v);
            enabled = v;
        }

        public void FollowTransform(Transform t) { follow = t; useLocalHead = false; }
        public void FollowLocalHead() { follow = null; useLocalHead = true; }

        private void LateUpdate()
        {
            bobPhase += Time.deltaTime * 2f;
            Vector3 anchor;
            if (useLocalHead && GorillaLocomotion.Player.Instance != null)
                anchor = GorillaLocomotion.Player.Instance.headCollider.transform.position;
            else if (follow != null)
                anchor = follow.position;
            else return;

            transform.position = anchor + Vector3.up * (0.75f + 0.05f * Mathf.Sin(bobPhase * 3f));
            transform.Rotate(0f, 55f * Time.deltaTime, 0f, Space.Self);
        }

        private static GameObject BuildCrown()
        {
            var root = new GameObject("CrownVisual");
            // Base band
            MakePrim(PrimitiveType.Cylinder, root.transform,
                new Vector3(0f, 0.00f, 0f), Quaternion.identity,
                new Vector3(0.22f, 0.04f, 0.22f), new Color(1f, 0.82f, 0.2f));
            // Four spikes
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f;
                MakePrim(PrimitiveType.Cube, root.transform,
                    new Vector3(Mathf.Cos(a) * 0.14f, 0.09f, Mathf.Sin(a) * 0.14f),
                    Quaternion.LookRotation(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a))),
                    new Vector3(0.05f, 0.18f, 0.05f), new Color(1f, 0.85f, 0.25f));
            }
            return root;
        }

        private static void MakePrim(PrimitiveType t, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Color c)
        {
            var go = GameObject.CreatePrimitive(t);
            var col = go.GetComponent<Collider>(); if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                var mat = new Material(r.sharedMaterial != null ? r.sharedMaterial.shader : Shader.Find("Standard"));
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                if (mat.HasProperty("_Color"))     mat.SetColor("_Color",     c);
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", c * 1.8f);
                mat.EnableKeyword("_EMISSION");
                mat.color = c;
                r.sharedMaterial = mat;
            }
        }
    }
}
