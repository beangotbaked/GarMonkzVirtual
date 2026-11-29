namespace GarMonkz.Networking
{
    using Fusion;
    using UnityEngine;

    /// <summary>
    /// Starts a Fusion 2 Shared Mode session on Start and spawns the local player's networked avatar.
    /// Lives on the same GameObject as the NetworkRunner (and, once Photon Voice for Fusion 2 is
    /// imported, the FusionVoiceClient and Recorder), so Fusion registers it as a runner callback.
    /// </summary>
    [RequireComponent(typeof(NetworkRunner))]
    public class FusionConnectionManager : SimulationBehaviour, IPlayerJoined
    {
        [Tooltip("Shared Mode session (room) every client joins.")]
        [SerializeField] private string sessionName = "GarMonkzPublic";

        [Tooltip("Networked avatar spawned for the local player when they join.")]
        [SerializeField] private NetworkObject playerPrefab;

        [Tooltip("Shared cave-event director, spawned once by the session's master client.")]
        [SerializeField] private NetworkObject eventDirectorPrefab;

        private NetworkRunner runner;

        private async void Start()
        {
            runner = GetComponent<NetworkRunner>();
            runner.ProvideInput = true;

            var result = await runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Shared,
                SessionName = sessionName,
            });

            // Play mode stopped (or the scene unloaded) while connecting: nothing to report.
            if (this == null || !Application.isPlaying)
            {
                return;
            }

            if (!result.Ok)
            {
                Debug.LogError($"[FusionConnectionManager] Failed to join '{sessionName}': {result.ShutdownReason} {result.ErrorMessage}", this);
            }
        }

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
        }
    }
}
