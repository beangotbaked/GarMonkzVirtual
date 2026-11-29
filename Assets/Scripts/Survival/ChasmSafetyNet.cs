namespace GarMonkz.Survival
{
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Trigger at the bottom of the Great Chasm (the open space the ziplines cross). Anyone who lets go mid-ride
    /// and falls in is brought back to the Hub respawn point unharmed. Also catches the rig if it ever ends up far
    /// below the cave (missed trigger at high fall speed).
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class ChasmSafetyNet : MonoBehaviour
    {
        [SerializeField] private Transform respawnPoint;
        [Tooltip("Fallback: rescue the player if their body drops below this height.")]
        [SerializeField] private float killHeight = -45f;

        private static GarMonkz.Events.EventAnnouncer announcer;
        private float lastRescue = float.NegativeInfinity;

        public int Rescues { get; private set; }

        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        private void OnTriggerEnter(Collider other)
        {
            if (LocalPlayerUtil.IsLocalPlayer(other)) Rescue();
        }

        private void Update()
        {
            var p = GorillaLocomotion.Player.Instance;
            if (p != null && p.transform.position.y < killHeight) Rescue();
        }

        public void Rescue()
        {
            if (Time.time - lastRescue < 1f || respawnPoint == null) return;
            if (CaveZipline.ActiveRide != null) return; // riders are carried, never rescued mid-ride
            lastRescue = Time.time;
            Rescues++;
            if (PlayerHealth.Local != null) PlayerHealth.Local.TeleportTo(respawnPoint.position);
            if (announcer == null) announcer = FindFirstObjectByType<GarMonkz.Events.EventAnnouncer>();
            if (announcer != null) announcer.Show("You fell into the Great Chasm!\n<size=65%>Hold the zipline handle all the way down</size>", new Color(1f, 0.55f, 0.35f), 3.5f);
            MiningFeedback.Play(MiningSound.Whoosh, respawnPoint.position, 0.7f);
        }
    }
}
