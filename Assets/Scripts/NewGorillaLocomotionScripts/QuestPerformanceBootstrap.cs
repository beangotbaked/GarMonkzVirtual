namespace GorillaLocomotion
{
    using UnityEngine;

    /// <summary>
    /// Attach to a persistent scene GameObject (the same one that holds <see cref="Player"/> is fine).
    /// Applies Meta Quest VR performance defaults at load time:
    ///
    ///   - Target 72 Hz by default (the XR pipeline raises it to 80/90/120 when the headset
    ///     requests a higher mode; -1 lets the OS drive).
    ///   - vSync off (the XR compositor controls frame pacing, not Unity's vSync).
    ///   - Physics.autoSyncTransforms off so every Translate/SetPosition doesn't force a
    ///     per-call Physics.SyncTransforms pass. Our locomotion loop writes the rig once per
    ///     frame and the next FixedUpdate syncs for us.
    ///   - Shadow distance capped so the Kraken's Maw's dozens of point lights don't each
    ///     drag a shadow pass across the cave.
    ///   - Fixed timestep at 60 Hz (physics stays stable under Meta Quest 72/90 Hz display
    ///     refresh without over-stepping, which was causing per-frame hitches in the deep
    ///     cave zones).
    ///
    /// All values are inspector-exposed so project leads can override per-scene.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class QuestPerformanceBootstrap : MonoBehaviour
    {
        [Header("Frame pacing")]
        [Tooltip("Application.targetFrameRate. -1 = let the XR runtime decide. 72 is the Quest 2/3 baseline.")]
        [SerializeField] private int targetFrameRate = -1;
        [Tooltip("Set QualitySettings.vSyncCount to 0 (XR compositor controls pacing).")]
        [SerializeField] private bool disableVSync = true;
        [Tooltip("Fixed-physics timestep. 1/60 is a stable default for Gorilla Tag-style locomotion on Quest.")]
        [SerializeField, Min(1f / 240f)] private float fixedDeltaTime = 1f / 60f;

        [Header("Physics")]
        [Tooltip("Turn off Physics.autoSyncTransforms so GameObject writes don't each force a sync pass.")]
        [SerializeField] private bool disableAutoSyncTransforms = true;

        [Header("Rendering")]
        [Tooltip("Hard cap on shadow draw distance (metres). 0 = leave as authored.")]
        [SerializeField, Min(0f)] private float shadowDistanceCap = 25f;
        [Tooltip("Hard cap on dynamic pixel-light count (QualitySettings.pixelLightCount). 0 = leave as authored.")]
        [SerializeField, Min(0)] private int pixelLightCountCap = 4;

        private void Awake()
        {
            if (targetFrameRate != 0) Application.targetFrameRate = targetFrameRate;
            if (disableVSync) QualitySettings.vSyncCount = 0;
            if (fixedDeltaTime > 0f) Time.fixedDeltaTime = fixedDeltaTime;
            if (disableAutoSyncTransforms) Physics.autoSyncTransforms = false;
            if (shadowDistanceCap > 0f && QualitySettings.shadowDistance > shadowDistanceCap)
                QualitySettings.shadowDistance = shadowDistanceCap;
            if (pixelLightCountCap > 0 && QualitySettings.pixelLightCount > pixelLightCountCap)
                QualitySettings.pixelLightCount = pixelLightCountCap;
        }
    }
}
