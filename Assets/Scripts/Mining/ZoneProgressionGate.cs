namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// Anti-skip entrance gate for one of the deeper zones. Place at the mouth of each zone's station (Zone 2 and
    /// deeper — Zone 1 is always discoverable). If the local player rides into a zone they've never visited on foot,
    /// this gate safely teleports them back to the Start / Overworld with a warning. Everything they're carrying is
    /// kept: Backpack ores, Pickaxe, Headlamp, Cash, cosmetics. Nothing is sold, nothing is lost.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class ZoneProgressionGate : MonoBehaviour
    {
        [SerializeField, Range(1, ZoneDiscovery.ZoneCount)] private int zone = 2;
        [SerializeField] private string zoneName = "Zone";
        [SerializeField] private Color bannerColor = new Color(1f, 0.6f, 0.25f);
        [Tooltip("Cooldown before the gate will teleport the same player again.")]
        [SerializeField] private float cooldown = 4f;

        private float lastTeleport = float.NegativeInfinity;
        private static GarMonkz.Events.EventAnnouncer announcer;

        private void Reset() => GetComponent<Collider>().isTrigger = true;

        private void OnTriggerEnter(Collider other)
        {
            if (!LocalPlayerUtil.IsLocalPlayer(other)) return;
            if (ZoneDiscovery.IsDiscovered(zone)) return;
            if (Time.time - lastTeleport < cooldown) return;
            lastTeleport = Time.time;
            BounceLocalPlayer();
        }

        /// <summary>Teleport the local player back to the Start/Hub without touching anything they're carrying.</summary>
        private void BounceLocalPlayer()
        {
            var player = GorillaLocomotion.Player.Instance;
            var rails = MinecartRailSystem.Instance;
            if (player == null) return;

            // Pop the player out of any minecart first so the cart doesn't pin them back in next frame.
            if (rails != null)
            {
                foreach (var c in rails.Carts) if (c != null && c.LocalSeated) c.UnseatLocal();
            }

            var destination = rails != null
                ? rails.StartTeleportPosition()
                : player.transform.position + Vector3.up * 1.5f;

            // IMPORTANT: no bag drops, no sells, no stat resets. Just move the rig.
            SafeTeleport(player, destination);

            if (announcer == null) announcer = Object.FindFirstObjectByType<GarMonkz.Events.EventAnnouncer>();
            string msg = "You haven't been to <b>" + zoneName + "</b> yet!\n<size=65%>Discover it on foot first — your gear is safe.</size>";
            if (announcer != null) announcer.Show(msg, bannerColor, 4f);
            else FloatingPopup.Show(msg, destination + Vector3.up * 1.2f, bannerColor, 0.07f, 3f);

            MiningFeedback.Play(MiningSound.Siren, destination, 0.7f);
            MiningFeedback.Play(MiningSound.Whoosh, destination, 0.6f);
            MiningFeedback.HapticBoth(0.6f, 0.2f);
        }

        /// <summary>Mirrors PlayerHealth.TeleportTo without requiring that component.</summary>
        private static void SafeTeleport(GorillaLocomotion.Player player, Vector3 position)
        {
            var body = player.GetComponent<Rigidbody>();
            var offset = position - player.transform.position;
            if (body != null)
            {
                body.position = position;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            player.transform.position = position;
            if (player.leftHandFollower != null) player.leftHandFollower.position += offset;
            if (player.rightHandFollower != null) player.rightHandFollower.position += offset;
            Physics.SyncTransforms();
            player.InitializeValues();
        }
    }
}
