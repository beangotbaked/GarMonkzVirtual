namespace GarMonkz.Shop
{
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Small trigger sphere on a Gorilla hand follower that "pokes" PokeZones on the Tech Shop panel.
    /// It rides on the follower's kinematic rigidbody, so trigger events fire against the panel's static zones.
    /// </summary>
    [RequireComponent(typeof(SphereCollider))]
    public class PokeTip : MonoBehaviour
    {
        public GorillaHand Hand { get; private set; }
        public Vector3 Position => transform.position;
        /// <summary>True for the hand-laser cursor tips (they press zones only through SimulatePoke, never by touch).</summary>
        public bool IsVirtual { get; set; }

        private void Awake()
        {
            Hand = GetComponentInParent<GorillaHand>();
            GetComponent<SphereCollider>().isTrigger = true;
        }

        public void Pulse(float amplitude, float duration)
        {
            if (Hand != null) Hand.Pulse(amplitude, duration);
        }
    }
}
