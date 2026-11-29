namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// The T-bar handle hanging from a zipline pulley. Grip it with a Gorilla hand to ride its CaveZipline;
    /// let go (every hand) to drop off. Needs a trigger collider around the grip bar.
    /// </summary>
    public class ZiplineHandle : MonoBehaviour, IHandGrabbable
    {
        [SerializeField] private CaveZipline zipline;

        public CaveZipline Zipline => zipline;
        public bool CanGrab => zipline != null && zipline.CanGrabHandle;

        public void Grab(GorillaHand hand)
        {
            if (zipline != null) zipline.OnHandleGrabbed(hand);
        }

        public void Release(Vector3 velocity)
        {
            if (zipline != null) zipline.OnHandleReleased();
        }
    }
}
