namespace GarMonkz.Survival
{
    using UnityEngine;

    /// <summary>
    /// Applies a velocity change to the Gorilla rig that survives Gorilla Locomotion: Player.Update zeroes the
    /// rigidbody velocity every frame a hand touches a surface, so the push is re-applied in LateUpdate (after it)
    /// for a short hold window. Used by launch geysers and hazard knockback.
    /// </summary>
    [DisallowMultipleComponent]
    public class GorillaImpulse : MonoBehaviour
    {
        private Rigidbody body;
        private Vector3 target;
        private float holdUntil = float.NegativeInfinity;

        /// <summary>Sets the rig's horizontal velocity to velocity.xz and its vertical velocity to at least velocity.y, for holdSeconds.</summary>
        public static void Apply(Vector3 velocity, float holdSeconds = 0.12f)
        {
            var player = GorillaLocomotion.Player.Instance != null ? GorillaLocomotion.Player.Instance : FindFirstObjectByType<GorillaLocomotion.Player>();
            if (player == null) return;
            var impulse = player.GetComponent<GorillaImpulse>();
            if (impulse == null) impulse = player.gameObject.AddComponent<GorillaImpulse>();
            impulse.Set(velocity, holdSeconds);
        }

        private void Set(Vector3 velocity, float holdSeconds)
        {
            if (body == null) body = GetComponent<Rigidbody>();
            target = velocity;
            holdUntil = Time.time + holdSeconds;
            body.linearVelocity = Merge(body.linearVelocity);
        }

        private void LateUpdate()
        {
            if (body != null && Time.time <= holdUntil)
            {
                body.linearVelocity = Merge(body.linearVelocity);
            }
        }

        private Vector3 Merge(Vector3 current) => new Vector3(target.x, Mathf.Max(current.y, target.y), target.z);
    }
}
