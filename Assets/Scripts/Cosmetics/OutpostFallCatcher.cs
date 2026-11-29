namespace GarMonkz.Cosmetics
{
    using GarMonkz.Mining;
    using GarMonkz.Survival;
    using UnityEngine;

    /// <summary>
    /// Catches anyone who falls off the floating Cosmetics Outpost (only in its own airspace, so it never affects the
    /// caves or the Overworld) and puts them back on the island.
    /// </summary>
    public class OutpostFallCatcher : MonoBehaviour
    {
        [SerializeField] private Transform respawnPoint;
        [SerializeField] private float radius = 120f;
        [SerializeField] private float catchBelowY = 90f;
        [SerializeField] private float floorY = 0f;

        private float last = float.NegativeInfinity;
        private static GarMonkz.Events.EventAnnouncer announcer;

        public int Catches { get; private set; }

        private void Update()
        {
            var p = GorillaLocomotion.Player.Instance;
            if (p == null || respawnPoint == null) return;
            var pos = p.headCollider.transform.position;
            var flat = pos - transform.position; flat.y = 0f;
            if (flat.magnitude > radius || pos.y > catchBelowY || pos.y < floorY) return;
            if (Time.time - last < 1f) return;
            last = Time.time; Catches++;
            if (PlayerHealth.Local != null) PlayerHealth.Local.TeleportTo(respawnPoint.position);
            MiningFeedback.Play(MiningSound.Whoosh, respawnPoint.position, 0.7f);
            if (announcer == null) announcer = FindFirstObjectByType<GarMonkz.Events.EventAnnouncer>();
            if (announcer != null) announcer.Show("Whoa - you fell off the Outpost!\n<size=65%>Caught by the cloud sea</size>", new Color(1f, 0.6f, 0.85f), 3f);
        }
    }
}
