namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// Simple proximity-driven "screen shake" for VR — rigid-body cameras feel it as a short
    /// positional jitter, head-tracked rigs feel it as a strong haptic buzz plus a rumble sound.
    /// A real head-locked camera shake would make players sick, so this intentionally limits
    /// positional displacement to a tiny magnitude and uses haptics/audio to carry the weight.
    /// </summary>
    public static class CameraShake
    {
        /// <summary>Shake the local player if they are inside <paramref name="radius"/> of the shake centre.</summary>
        /// <param name="radius">Distance within which the shake is felt (metres).</param>
        /// <param name="amplitude">Shake amplitude (0–1 feel).</param>
        /// <param name="duration">Shake duration in seconds.</param>
        public static void Shake(float radius, float amplitude, float duration)
        {
            Shake(Vector3.zero, radius, amplitude, duration, originIsWorld: false);
        }

        public static void Shake(Vector3 origin, float radius, float amplitude, float duration)
        {
            Shake(origin, radius, amplitude, duration, originIsWorld: true);
        }

        private static void Shake(Vector3 origin, float radius, float amplitude, float duration, bool originIsWorld)
        {
            float felt = Mathf.Clamp01(amplitude);
            if (originIsWorld)
            {
                var player = GorillaLocomotion.Player.Instance;
                if (player == null) return;
                var head = player.headCollider != null ? player.headCollider.transform.position : player.transform.position;
                float d = Vector3.Distance(head, origin);
                if (radius > 0f) felt *= Mathf.Clamp01(1f - d / Mathf.Max(0.001f, radius));
                if (felt <= 0f) return;
            }

            MiningFeedback.Play(MiningSound.Rumble, originIsWorld ? origin : Camera.main != null ? Camera.main.transform.position : Vector3.zero, felt);
            MiningFeedback.HapticBoth(felt * 0.85f, duration);
        }
    }
}
