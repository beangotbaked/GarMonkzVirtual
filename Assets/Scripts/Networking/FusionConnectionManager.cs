namespace GarMonkz.Networking
{
    using System;
    using System.Collections.Generic;
    using System.Reflection;
    using System.Threading.Tasks;
    using Fusion;
    using Fusion.Photon.Realtime;
    using UnityEngine;
    using UnityEngine.SceneManagement;

    /// <summary>
    /// Starts a Fusion 2 Shared Mode session on Start and spawns the local player's networked avatar.
    /// Lives on the same GameObject as the NetworkRunner, the FusionVoiceClient, the Recorder (mic) and MicrophonePermission,
    /// so Fusion registers it as a runner callback.
    /// - Public lobby: random matchmaking (SessionName = null). Fusion drops you into any open public lobby that still has
    ///   room and only creates a new one when every lobby is full (<see cref="MaxPlayers"/>).
    /// - Private room: a 4-letter code, normalized (trim + upper case) and used as the exact session name, hidden from
    ///   matchmaking (IsVisible = false) so random players never land in it.
    /// - Region: every client (game AND voice) is locked to the same Photon region (<see cref="Region"/>), so players can
    ///   never be split across region servers and miss each other.
    /// - Scene: the session is started with the current scene, which Fusion adopts (it's already loaded - no reload).
    /// A NetworkRunner can't be restarted, so switching shuts this runner down cleanly and builds a fresh copy of this
    /// whole GameObject (runner + every other component on it, e.g. FusionVoiceClient / Recorder with their settings).
    /// FusionVoiceClient follows the runner: its voice room is always "&lt;runner session name&gt;_voice", so everyone in the
    /// same Fusion session (public or private) is in the same voice room.
    /// </summary>
    [RequireComponent(typeof(NetworkRunner))]
    public class FusionConnectionManager : SimulationBehaviour, IPlayerJoined
    {
        /// <summary>Photon region every client connects to (game + voice).</summary>
        public const string Region = "us";
        public const int MaxPlayers = 20;
        public const int CodeLength = 4;
        // matchmaking filter / property stamped on public lobbies, so random matching only ever joins GarMonkz public lobbies
        private const string ModeKey = "gm";
        private const string PublicMode = "pub";

        [Tooltip("Empty = public lobby (random matchmaking). Otherwise the exact private session name to join.")]
        [SerializeField] private string sessionName = "";

        [Tooltip("Networked avatar spawned for the local player when they join.")]
        [SerializeField] private NetworkObject playerPrefab;

        [Tooltip("Shared cave-event director, spawned once by the session's master client.")]
        [SerializeField] private NetworkObject eventDirectorPrefab;

        [Tooltip("Shared Co-Op Mega-Geode director, spawned once by the session's master client.")]
        [SerializeField] private NetworkObject megaGeodeDirectorPrefab;

        [Tooltip("Shared Abyssal Kraken boss director, spawned once by the session's master client. " +
                 "When unassigned the boss falls back to a local, non-networked simulation.")]
        [SerializeField] private NetworkObject krakenBossDirectorPrefab;

        [Tooltip("Networked Companion Drone proxy (NetworkedCompanionDrone). Spawned once per " +
                 "joining player by the local client so every player sees each other's drones " +
                 "flying, hovering and collecting in real time. When unassigned, drones stay " +
                 "visible only to the owning player.")]
        [SerializeField] private NetworkObject networkedDronePrefab;

        [Tooltip("Networked Minecart proxy (NetworkedMinecart). Minecart.Awake calls " +
                 "ResolveNetworkedMinecartPrefab() to pick this up for rider / position sync. " +
                 "When unassigned, carts still run locally and riders only see their own cart.")]
        [SerializeField] private NetworkObject networkedMinecartPrefab;

        [Tooltip("Networked Grapple Beam proxy (NetworkedGrappleBeam). CrystalZipTether.Awake calls " +
                 "ResolveNetworkedGrappleBeamPrefab() to pick this up for beam sync. " +
                 "When unassigned, the gauntlet still fires locally; peers do not see the beam.")]
        [SerializeField] private NetworkObject networkedGrappleBeamPrefab;

        private NetworkRunner runner;
        private TaskCompletionSource<bool> startTask;

        public static FusionConnectionManager Instance { get; private set; }
        /// <summary>The session actually joined (public lobbies get a generated name), or the requested one while connecting.</summary>
        public string SessionName => runner != null && runner.IsRunning && runner.SessionInfo != null && runner.SessionInfo.IsValid ? runner.SessionInfo.Name : sessionName;
        public bool IsPublic => string.IsNullOrEmpty(sessionName);
        /// <summary>The code of the private room we're in ("" in a public lobby).</summary>
        public string RoomCode => IsPublic ? "" : sessionName;
        /// <summary>The Photon Voice room FusionVoiceClient joins for this session ("" until connected).</summary>
        public string VoiceRoomName => IsConnected ? SessionName + "_voice" : "";
        public bool IsConnected => runner != null && runner.IsRunning && runner.IsConnectedToServer;
        public bool Switching { get; private set; }
        public string LastError { get; private set; } = "";
        public int PlayerCount { get { int n = 0; if (runner != null && runner.IsRunning) foreach (var _ in runner.ActivePlayers) n++; return n; } }

        // settings captured from the scene's original manager, used to build fresh runners when switching rooms
        private static NetworkObject savedPlayerPrefab, savedEventDirector, savedMegaGeodeDirector;
        private static List<ComponentTemplate> savedComponents;

        /// <summary>Trims and upper-cases a typed room code ("" if it isn't <see cref="CodeLength"/> letters / digits).</summary>
        public static string NormalizeCode(string code)
        {
            var c = (code ?? "").Trim().ToUpperInvariant();
            if (c.Length != CodeLength) return "";
            foreach (var ch in c) if (!char.IsLetterOrDigit(ch)) return "";
            return c;
        }

        private void Awake()
        {
            Instance = this;
            LockRegion();
            ResolveMissingPrefabsFromResources();
            if (playerPrefab != null)
            {
                savedPlayerPrefab = playerPrefab; savedEventDirector = eventDirectorPrefab; savedMegaGeodeDirector = megaGeodeDirectorPrefab;
                savedComponents = CaptureComponents(gameObject);
            }
        }

        // ------------------------------------------------------------------ runtime prefab fallback

        private const string ResourcePathDrone        = "GarMonkz/Network/NetworkedCompanionDrone";
        private const string ResourcePathMinecart     = "GarMonkz/Network/NetworkedMinecart";
        private const string ResourcePathGrappleBeam  = "GarMonkz/Network/NetworkedGrappleBeam";
        private const string ResourcePathKrakenBoss   = "GarMonkz/Network/KrakenBossDirector";
        private const string ResourcePathKoth         = "GarMonkz/Network/KingOfTheHillDirector";

        [Tooltip("Shared King of the Hill director, spawned once by the session's master client. " +
                 "When unassigned the KOTH arena falls back to a local-only practice simulation.")]
        [SerializeField] private NetworkObject kothDirectorPrefab;
        public NetworkObject KothDirectorPrefab => kothDirectorPrefab;

        /// <summary>Public accessors so <see cref="GarMonkz.Mining.Minecart"/> and <see cref="GarMonkz.Shop.CrystalZipTether"/>
        /// can read the Fusion prefabs from the shared manager without needing their own inspector slot.</summary>
        public NetworkObject NetworkedMinecartPrefab    => networkedMinecartPrefab;
        public NetworkObject NetworkedGrappleBeamPrefab => networkedGrappleBeamPrefab;
        public NetworkObject NetworkedDronePrefab       => networkedDronePrefab;
        public NetworkObject KrakenBossDirectorPrefab   => krakenBossDirectorPrefab;

        /// <summary>For each networking prefab slot left blank in the inspector, loads a packaged fallback
        /// from Resources/GarMonkz/Network/. The fallback prefabs ship a bare NetworkObject + the correct
        /// NetworkBehaviour so a vanilla Quest build still replicates the four systems. When nothing can be
        /// resolved (editor not re-imported yet, Resources folder stripped from the build, ...), each system
        /// degrades to the per-player local simulation its script already supports.</summary>
        private void ResolveMissingPrefabsFromResources()
        {
            if (networkedDronePrefab == null)       networkedDronePrefab       = LoadFromResources(ResourcePathDrone,       nameof(networkedDronePrefab));
            if (networkedMinecartPrefab == null)    networkedMinecartPrefab    = LoadFromResources(ResourcePathMinecart,    nameof(networkedMinecartPrefab));
            if (networkedGrappleBeamPrefab == null) networkedGrappleBeamPrefab = LoadFromResources(ResourcePathGrappleBeam, nameof(networkedGrappleBeamPrefab));
            if (krakenBossDirectorPrefab == null)   krakenBossDirectorPrefab   = LoadFromResources(ResourcePathKrakenBoss,  nameof(krakenBossDirectorPrefab));
            if (kothDirectorPrefab == null)         kothDirectorPrefab         = LoadFromResources(ResourcePathKoth,         nameof(kothDirectorPrefab));
        }

        private static NetworkObject LoadFromResources(string path, string slotName)
        {
            var obj = Resources.Load<NetworkObject>(path);
            if (obj == null)
            {
                Debug.LogWarning("[FusionConnectionManager] " + slotName + " is not assigned and Resources/" + path +
                                 " was not found — this system will run in offline/local-only mode. " +
                                 "Wire the prefab in the inspector or drop one under Assets/Resources/" + path.Substring(0, path.LastIndexOf('/') + 1));
            }
            return obj;
        }

        /// <summary>Spawns a per-instance networked proxy (e.g. a <see cref="NetworkedMinecart"/> alongside a
        /// <see cref="GarMonkz.Mining.Minecart"/>, or a <see cref="NetworkedGrappleBeam"/> alongside a
        /// <see cref="GarMonkz.Shop.CrystalZipTether"/>) and parents it to <paramref name="owner"/>. The runner's
        /// <see cref="NetworkRunner.Spawn"/> replicates the object to every other client; the proxy's BindOwner
        /// hook (if present) is then invoked via <paramref name="bind"/> so the proxy knows which source to
        /// mirror. Returns null when no runner is active, when the prefab is unresolved, or when Fusion refuses
        /// the spawn — in every one of those cases the caller's local behaviour continues to drive the system.</summary>
        public NetworkObject TrySpawnPerInstanceProxy(NetworkObject prefab, Component owner, System.Action<NetworkObject> bind = null)
        {
            if (prefab == null || owner == null) return null;
            if (runner == null || !runner.IsRunning || !runner.IsConnectedToServer) return null;
            try
            {
                var spawned = runner.Spawn(prefab, owner.transform.position, owner.transform.rotation, runner.LocalPlayer);
                if (spawned == null) return null;
                spawned.transform.SetParent(owner.transform, worldPositionStays: false);
                bind?.Invoke(spawned);
                return spawned;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[FusionConnectionManager] Per-instance proxy spawn failed (" + prefab.name + " for " + owner.name + "): " + e.Message);
                return null;
            }
        }

        private async void Start()
        {
            runner = GetComponent<NetworkRunner>();
            runner.ProvideInput = true;

            var appSettings = PhotonAppSettings.Global.AppSettings.GetCopy();
            appSettings.FixedRegion = Region;                       // same region server for everyone
            var args = new StartGameArgs
            {
                GameMode = GameMode.Shared, PlayerCount = MaxPlayers, IsOpen = true,
                CustomPhotonAppSettings = appSettings,
                SceneManager = GetComponent<NetworkSceneManagerDefault>() ?? gameObject.AddComponent<NetworkSceneManagerDefault>(),
            };
            int buildIndex = SceneManager.GetActiveScene().buildIndex;
            if (buildIndex >= 0) args.Scene = SceneRef.FromIndex(buildIndex); // already loaded: Fusion takes it over, no reload
            if (IsPublic)
            {
                // random matchmaking: join any open, visible GarMonkz public lobby with a free slot, else create a new one
                args.SessionName = null;
                args.IsVisible = true;
                args.SessionProperties = new Dictionary<string, SessionProperty> { { ModeKey, PublicMode } };
            }
            else
            {
                args.SessionName = sessionName;   // exact, normalized private room name
                args.IsVisible = false;           // never handed out by random matchmaking
                args.EnableClientSessionCreation = true;
            }
            var result = await runner.StartGame(args);

            // Play mode stopped (or the scene unloaded) while connecting: nothing to report.
            if (this == null || !Application.isPlaying)
            {
                return;
            }

            if (!result.Ok)
            {
                LastError = result.ShutdownReason.ToString();
                Debug.LogWarning($"[FusionConnectionManager] Failed to join {(IsPublic ? "a public lobby" : "room '" + RoomCode + "'")}: {result.ShutdownReason} {result.ErrorMessage}", this);
            }
            else if (!HasVoiceClient(gameObject))
            {
                Debug.LogWarning("[FusionConnectionManager] No FusionVoiceClient on the runner object: voice chat is off. Install Photon Voice for Fusion 2 and add FusionVoiceClient + Recorder to this GameObject.", this);
            }
            startTask?.TrySetResult(result.Ok);
        }

        /// <summary>Locks game + voice to <see cref="Region"/> (FusionVoiceClient reads the same global app settings).</summary>
        public static void LockRegion()
        {
            var global = PhotonAppSettings.Global;
            if (global != null && global.AppSettings != null) global.AppSettings.FixedRegion = Region;
        }

        // ------------------------------------------------------------------ live status (panel + leaderboard readouts)

        /// <summary>Region server we're on (the locked region while connecting).</summary>
        public string RegionName
        {
            get
            {
                var r = runner != null && runner.IsRunning && runner.SessionInfo != null && runner.SessionInfo.IsValid ? runner.SessionInfo.Region : null;
                return (string.IsNullOrEmpty(r) ? Region : r).ToUpperInvariant();
            }
        }

        /// <summary>"ABCD (private)" or "Public #1a2b3c".</summary>
        public string RoomLabel
        {
            get
            {
                if (!IsPublic) return RoomCode + " (private)";
                var n = SessionName;
                return string.IsNullOrEmpty(n) ? "Public (matching...)" : "Public #" + (n.Length > 6 ? n.Substring(0, 6) : n);
            }
        }

        public string StateLabel
        {
            get
            {
                if (Switching) return "Switching";
                if (runner == null) return "Offline";
                if (IsConnected) return "Connected";
                if (runner.State == NetworkRunner.States.Starting) return "Connecting";
                return string.IsNullOrEmpty(LastError) ? runner.State.ToString() : "Failed (" + LastError + ")";
            }
        }

        public string VoiceLabel
        {
            get
            {
                var v = GetComponent<Photon.Voice.Unity.VoiceConnection>();
                if (v == null) return "off";
                var st = v.ClientState;
                return st == Photon.Realtime.ClientState.Joined ? "on" : st.ToString();
            }
        }

        /// <summary>Two-line live readout: region, room, connection state, players, voice.</summary>
        public string StatusReadout =>
            "Region <b>" + RegionName + "</b> · Room <b>" + RoomLabel + "</b>\n" +
            "<b>" + StateLabel + "</b> · " + PlayerCount + " player" + (PlayerCount == 1 ? "" : "s") + " connected · voice " + VoiceLabel;

        // ------------------------------------------------------------------ switching rooms

        /// <summary>Leaves the current session and matchmakes into a public lobby (joins an open one, creates one only if all are full).</summary>
        public static Task<bool> JoinPublic() => Switch("");

        /// <summary>Leaves the current session and joins (or creates) the private room with this code. False if the code is invalid.</summary>
        public static Task<bool> JoinPrivate(string code)
        {
            var c = NormalizeCode(code);
            return c.Length == 0 ? Task.FromResult(false) : Switch(c);
        }

        /// <summary>Joins a session ("" = public matchmaking) - safe to call even if the current runner already failed / was destroyed.</summary>
        private static Task<bool> Switch(string newSession)
        {
            var cur = Instance;
            if (cur != null) return cur.SwitchSession(newSession);
            var next = StartFresh(newSession);
            return next.startTask.Task.ContinueWith(t => { next.Switching = false; return t.Result; }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        private async Task<bool> SwitchSession(string newSession)
        {
            if (Switching) return false;
            Switching = true;
            var voice = GetComponent<Photon.Voice.Unity.VoiceConnection>();
            // let a voice connect / join that's still in flight finish first, so leaving never races its join confirmation
            if (voice != null && voice.Client != null) await WaitFor(() => VoiceSettled(voice.Client.State), 3f);
            // cleanly leave: despawns our avatar, disconnects (the FusionVoiceClient on this object follows the runner out)
            if (runner != null && runner.IsRunning) await runner.Shutdown(false, ShutdownReason.Ok);
            if (!Application.isPlaying) return false;
            // keep this object (whose Update services the voice client) alive until voice has fully disconnected
            if (voice != null && voice.Client != null)
            {
                var st = voice.Client.State;
                if (st != Photon.Realtime.ClientState.Disconnected && st != Photon.Realtime.ClientState.PeerCreated && st != Photon.Realtime.ClientState.Disconnecting)
                    voice.Client.Disconnect();
                await WaitFor(() => voice == null || voice.Client == null || voice.Client.State == Photon.Realtime.ClientState.Disconnected || voice.Client.State == Photon.Realtime.ClientState.PeerCreated, 3f);
            }
            if (!Application.isPlaying) return false;
            var next = StartFresh(newSession);
            if (this != null) Destroy(gameObject);
            bool ok = await next.startTask.Task;
            next.Switching = false;
            return ok;
        }

        private static bool VoiceSettled(Photon.Realtime.ClientState s) =>
            s == Photon.Realtime.ClientState.Joined || s == Photon.Realtime.ClientState.Disconnected || s == Photon.Realtime.ClientState.PeerCreated;

        private static async Task WaitFor(Func<bool> done, float timeoutSeconds)
        {
            float end = Time.realtimeSinceStartup + timeoutSeconds;
            while (Application.isPlaying && !done() && Time.realtimeSinceStartup < end) await Task.Yield();
        }

        /// <summary>Builds a brand-new runner object (a NetworkRunner can't be restarted) - with fresh copies of the voice
        /// client / recorder / any other component of the original - and starts it.</summary>
        private static FusionConnectionManager StartFresh(string session)
        {
            var go = new GameObject("FusionConnectionManager"); go.SetActive(false);
            var newRunner = go.AddComponent<NetworkRunner>();
            var next = go.AddComponent<FusionConnectionManager>();
            next.playerPrefab = savedPlayerPrefab; next.eventDirectorPrefab = savedEventDirector; next.megaGeodeDirectorPrefab = savedMegaGeodeDirector;
            next.sessionName = session ?? "";
            next.startTask = new TaskCompletionSource<bool>();
            next.Switching = true;
            RestoreComponents(go, newRunner, next, savedComponents);
            go.SetActive(true); // Awake now (voice client finds the new runner), Start (connect) next frame
            Instance = next;
            return next;
        }

        // ------------------------------------------------------------------ cloning the runner object's other components

        private class ComponentTemplate
        {
            public Type type; public string json;
            public List<(FieldInfo field, Type target)> selfRefs = new List<(FieldInfo, Type)>(); // target null = the GameObject itself
        }

        private static bool IsCore(Component c) => c is Transform || c is NetworkRunner || c is FusionConnectionManager;

        private static bool HasVoiceClient(GameObject go)
        {
            foreach (var c in go.GetComponents<MonoBehaviour>()) if (c != null && c.GetType().Name == "FusionVoiceClient") return true;
            return false;
        }

        private static IEnumerable<FieldInfo> SerializedFields(Type t)
        {
            for (; t != null && t != typeof(MonoBehaviour) && t != typeof(object); t = t.BaseType)
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if ((f.IsPublic && !f.IsNotSerialized) || f.IsDefined(typeof(SerializeField), false)) yield return f;
        }

        /// <summary>Snapshots every non-core component (type + serialized values + references to sibling components).</summary>
        private static List<ComponentTemplate> CaptureComponents(GameObject go)
        {
            var list = new List<ComponentTemplate>();
            foreach (var c in go.GetComponents<Component>())
            {
                if (c == null || IsCore(c) || !(c is MonoBehaviour mb)) continue;
                var tpl = new ComponentTemplate { type = c.GetType(), json = JsonUtility.ToJson(mb) };
                foreach (var f in SerializedFields(tpl.type))
                {
                    if (!typeof(UnityEngine.Object).IsAssignableFrom(f.FieldType)) continue;
                    var v = f.GetValue(c) as UnityEngine.Object;
                    if (v == null) continue;
                    // references to this object / its siblings are remembered by type and re-pointed at the new copies
                    if (v == go) tpl.selfRefs.Add((f, null));
                    else if (v is Component vc && vc.gameObject == go) tpl.selfRefs.Add((f, vc.GetType()));
                }
                list.Add(tpl);
            }
            return list;
        }

        private static void RestoreComponents(GameObject go, NetworkRunner newRunner, FusionConnectionManager manager, List<ComponentTemplate> templates)
        {
            if (templates == null) return;
            var made = new List<Component>();
            foreach (var tpl in templates)
            {
                if (tpl.type == null) continue;
                var c = go.GetComponent(tpl.type) ?? go.AddComponent(tpl.type); // RequireComponent may have added it already
                JsonUtility.FromJsonOverwrite(tpl.json, c);
                made.Add(c);
            }
            for (int i = 0; i < made.Count; i++)
                foreach (var (field, target) in templates[i].selfRefs)
                {
                    if (target == null) { field.SetValue(made[i], go); continue; }
                    Component v = target == typeof(NetworkRunner) ? newRunner : target == typeof(FusionConnectionManager) ? (Component)manager : go.GetComponent(target);
                    field.SetValue(made[i], v);
                }
        }

        // ------------------------------------------------------------------ spawning

        public void PlayerJoined(PlayerRef player)
        {
            // Shared Mode: every client spawns (and owns) only its own avatar.
            if (player != Runner.LocalPlayer)
            {
                return;
            }

            if (playerPrefab == null)
            {
                Debug.LogError("[FusionConnectionManager] Player Prefab is not assigned.", this);
                return;
            }

            // Spawned at the origin so the avatar's child NetworkTransforms line up with world space.
            Runner.Spawn(playerPrefab, Vector3.zero, Quaternion.identity, player);

            // One shared event director per session: the master client creates it; as a Master Client Object
            // its authority moves to the next master if this player leaves.
            if (eventDirectorPrefab != null && Runner.IsSharedModeMasterClient && CaveEventDirector.Instance == null)
            {
                Runner.Spawn(eventDirectorPrefab, Vector3.zero, Quaternion.identity);
            }

            if (megaGeodeDirectorPrefab != null && Runner.IsSharedModeMasterClient && MegaGeodeDirector.Instance == null)
            {
                Runner.Spawn(megaGeodeDirectorPrefab, Vector3.zero, Quaternion.identity);
            }

            if (krakenBossDirectorPrefab != null && Runner.IsSharedModeMasterClient && KrakenBossDirector.Instance == null)
            {
                Runner.Spawn(krakenBossDirectorPrefab, Vector3.zero, Quaternion.identity);
            }

            if (kothDirectorPrefab != null && Runner.IsSharedModeMasterClient && KothDirector.Instance == null)
            {
                Runner.Spawn(kothDirectorPrefab, Vector3.zero, Quaternion.identity);
            }

            // Networked drone proxy: the LOCAL client spawns their own, so the owning player holds
            // input + state authority (Shared Mode default). Remote clients see the replicated
            // visual; the owning client keeps using its local CompanionDrone.Instance. When the
            // owner disconnects Fusion despawns this object automatically, so no orphans remain.
            if (networkedDronePrefab != null && player == Runner.LocalPlayer)
            {
                Runner.Spawn(networkedDronePrefab, Vector3.zero, Quaternion.identity, player);
            }
        }
    }
}
