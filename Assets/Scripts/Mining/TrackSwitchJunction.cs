namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// Physical trackside switch at a rail branch: a hand-reachable lever and a signal light at the junction mouth.
    /// Players must swat the signal lever as the cart approaches to force the cart onto the branch station —
    /// miss it and the cart stays on the main line. The junction cares about the local player's cart (first cart
    /// in <see cref="MinecartRailSystem.Carts"/> whose head/seat the player is actually inside).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class TrackSwitchJunction : MonoBehaviour
    {
        [Tooltip("Track the branch sends the cart to.")]
        [SerializeField] private RailDirection branchDir = RailDirection.Downbound;
        [Tooltip("Distance-along-track on the branch that the cart lands on after a successful flip.")]
        [SerializeField] private float branchDistance = 0f;
        [Tooltip("The junction only reacts while a cart is this close (world-space metres) to its position.")]
        [SerializeField] private float activationRadius = 6f;
        [Tooltip("Cooldown before the junction will re-flip after a cart has just taken it.")]
        [SerializeField] private float cooldown = 3f;
        [Tooltip("Zone label shown on the signal light.")]
        [SerializeField] private string branchLabel = "Zone 3";

        private float lastFlip = float.NegativeInfinity;

        private void OnTriggerEnter(Collider other)
        {
            if (Time.time - lastFlip < cooldown) return;
            // Any hand that strikes this signal while a cart is in range flips the junction for that cart.
            if (other.GetComponentInParent<GorillaHand>() == null) return;
            var rails = MinecartRailSystem.Instance;
            if (rails == null) return;

            Minecart best = null;
            float bestD = activationRadius * activationRadius;
            foreach (var c in rails.Carts)
            {
                if (c == null) continue;
                float d = (c.transform.position - transform.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = c; }
            }
            if (best == null) return;

            lastFlip = Time.time;
            best.ApplyJunctionSwitch(branchDir, branchDistance);
            FloatingPopup.Show("<color=#FFD36A>Junction: " + branchLabel + "</color>",
                transform.position + Vector3.up * 0.6f, new Color(1f, 0.85f, 0.3f), 0.07f, 1.8f);
            MiningFeedback.Play(MiningSound.Clunk, transform.position, 0.8f);
            MiningFeedback.HapticBoth(0.6f, 0.15f);
        }
    }
}
