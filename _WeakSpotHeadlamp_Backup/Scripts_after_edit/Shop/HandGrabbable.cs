namespace GarMonkz.Shop
{
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Base for shop items the Gorilla hands can grip, carry and throw (dynamite, the drone core...).
    /// Works like an ore chunk: kinematic + parented to the hand while held, thrown with hand velocity on release.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public abstract class HandGrabbable : MonoBehaviour, IHandGrabbable
    {
        protected Rigidbody body;
        protected Collider[] colliders;

        public GorillaHand Holder { get; private set; }
        public bool IsHeld => Holder != null;
        public virtual bool CanGrab => isActiveAndEnabled;

        protected virtual void Awake()
        {
            body = GetComponent<Rigidbody>();
            colliders = GetComponentsInChildren<Collider>();
            var player = GorillaLocomotion.Player.Instance != null ? GorillaLocomotion.Player.Instance : FindFirstObjectByType<GorillaLocomotion.Player>();
            if (player == null) return;
            foreach (var c in colliders)
            {
                if (player.headCollider != null) Physics.IgnoreCollision(c, player.headCollider);
                if (player.bodyCollider != null) Physics.IgnoreCollision(c, player.bodyCollider);
            }
        }

        public void Grab(GorillaHand hand)
        {
            if (Holder != null && Holder != hand) Holder.ForgetHeld(this);
            Holder = hand;
            body.interpolation = RigidbodyInterpolation.None;
            body.isKinematic = true;
            transform.SetParent(hand.HoldPoint, true);
            OnGrabbed(hand);
        }

        public void Release(Vector3 velocity)
        {
            if (Holder == null) return;
            Holder = null;
            transform.SetParent(null, true);
            body.isKinematic = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.linearVelocity = velocity;
            OnReleased();
        }

        /// <summary>Lets go of the item without throwing it (e.g. before destroying it).</summary>
        protected void Detach()
        {
            if (Holder != null) { Holder.ForgetHeld(this); Holder = null; }
            transform.SetParent(null, true);
        }

        protected virtual void OnGrabbed(GorillaHand hand) { }
        protected virtual void OnReleased() { }
    }
}
