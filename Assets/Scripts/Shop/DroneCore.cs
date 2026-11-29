namespace GarMonkz.Shop
{
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// The Drone Core dispensed when the mining drone is bought. Grabbing it boots the CompanionDrone out of it;
    /// if nobody picks it up, it boots on its own after a while.
    /// </summary>
    public class DroneCore : HandGrabbable
    {
        [SerializeField] private float autoActivateSeconds = 20f;
        [SerializeField] private Transform spinner;

        private float spawnTime;
        private bool activated;

        public override bool CanGrab => base.CanGrab && !activated;

        protected override void Awake()
        {
            base.Awake();
            spawnTime = Time.time;
        }

        protected override void OnGrabbed(GorillaHand hand)
        {
            hand.Pulse(0.5f, 0.15f);
            Activate();
        }

        private void Update()
        {
            if (spinner != null) spinner.Rotate(0f, 180f * Time.deltaTime, 0f, Space.Self);
            if (!activated && autoActivateSeconds > 0f && Time.time - spawnTime > autoActivateSeconds) Activate();
        }

        public void Activate()
        {
            if (activated) return;
            activated = true;
            if (CompanionDrone.Instance != null) CompanionDrone.Instance.Activate(transform.position);
            Detach();
            Destroy(gameObject);
        }
    }
}
