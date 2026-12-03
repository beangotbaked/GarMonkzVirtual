namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// Makes the worn backpack mesh grip-grabbable by a <see cref="GorillaHand"/>. Grabbing pops the bag off the
    /// back into the hand so the player can inspect / manage it in front of them; releasing near the back socket
    /// snaps it right back on — <see cref="BackpackInventory.OnBagReleased"/> handles the re-dock. The handle is
    /// non-sticky (release = let go), so the player doesn't have to squeeze twice to put the bag down.
    ///
    /// <para>
    /// The handle lives on the backpack mesh itself, so it inherits any colliders the mesh already has (and adds a
    /// soft "catch" sphere if none is present). Only the local player's own bag is grabbable; the <see cref="Grab"/>
    /// implementation silently refuses if the local backpack inventory isn't worn or is already in-hand.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public class BackpackGrabHandle : MonoBehaviour, IHandGrabbable
    {
        [Tooltip("Radius of the auto-added catch collider when the mesh has none. Big enough to grip without a pixel-perfect aim.")]
        [SerializeField, Range(0.1f, 0.6f)] private float catchRadius = 0.22f;

        public BackpackInventory Owner { get; internal set; }

        public bool CanGrab => Owner != null && Owner.CanGrabBag;

        private void Awake()
        {
            // Make sure a collider exists so GorillaHand.OverlapSphere finds us. Using a trigger keeps the bag
            // from physically bumping the player's hands or chest.
            if (GetComponentInChildren<Collider>() == null)
            {
                var sc = gameObject.AddComponent<SphereCollider>();
                sc.radius = catchRadius;
                sc.isTrigger = true;
            }
        }

        public void Grab(GorillaHand hand)
        {
            if (Owner == null || hand == null) return;
            if (!Owner.CanGrabBag) return;
            Owner.OnBagGrabbed(hand);
        }

        public void Release(Vector3 velocity)
        {
            if (Owner == null) return;
            // The GorillaHand that was holding us passes its (optionally scaled) velocity. We ignore the vector —
            // the bag either re-docks or hovers at the release position — but we still need to know which hand to
            // notify. BackpackInventory tracks the hand it was grabbed by.
            Owner.OnBagReleased(FindOwningHand());
        }

        private GorillaHand FindOwningHand()
        {
            // The hand parented us on Grab; walk up to find it.
            var parent = transform.parent;
            while (parent != null)
            {
                var h = parent.GetComponent<GorillaHand>();
                if (h != null) return h;
                parent = parent.parent;
            }
            return null;
        }
    }
}
