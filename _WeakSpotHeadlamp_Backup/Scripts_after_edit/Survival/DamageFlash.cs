namespace GarMonkz.Survival
{
    using System.Collections;
    using UnityEngine;

    /// <summary>
    /// Full-view colour flash on a small world-space canvas just in front of the camera:
    /// short red pulses when hurt, and a red-to-black fade while dying.
    /// </summary>
    public class DamageFlash : MonoBehaviour
    {
        [SerializeField] private Canvas canvas;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private UnityEngine.UI.Image image;

        private float alpha;
        private float fadePerSecond = 1f;
        private bool holding;
        private Coroutine deathRoutine;

        private void Awake()
        {
            SetAlpha(0f);
        }

        public void Flash(Color color, float peakAlpha, float fadeSeconds = 0.35f)
        {
            if (holding) return;
            image.color = color;
            alpha = Mathf.Max(alpha, peakAlpha);
            fadePerSecond = Mathf.Max(0.01f, alpha / Mathf.Max(0.01f, fadeSeconds));
            SetAlpha(alpha);
        }

        /// <summary>Ramps to an opaque red-then-black screen over <paramref name="seconds"/> and holds until Release.</summary>
        public void DeathFade(float seconds)
        {
            holding = true;
            if (deathRoutine != null) StopCoroutine(deathRoutine);
            deathRoutine = StartCoroutine(DeathRoutine(seconds));
        }

        public void Release(float fadeSeconds = 0.6f)
        {
            if (deathRoutine != null) { StopCoroutine(deathRoutine); deathRoutine = null; }
            holding = false;
            fadePerSecond = 1f / Mathf.Max(0.01f, fadeSeconds);
        }

        private IEnumerator DeathRoutine(float seconds)
        {
            var red = new Color(0.8f, 0.02f, 0.02f);
            float start = alpha;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = t / seconds;
                image.color = Color.Lerp(red, Color.black, Mathf.SmoothStep(0f, 1f, k));
                alpha = Mathf.Lerp(start, 1f, Mathf.Clamp01(k * 2.5f));
                SetAlpha(alpha);
                yield return null;
            }
            image.color = Color.black;
            alpha = 1f;
            SetAlpha(alpha);
        }

        private void LateUpdate()
        {
            if (holding || alpha <= 0f) return;
            alpha = Mathf.MoveTowards(alpha, 0f, fadePerSecond * Time.deltaTime);
            SetAlpha(alpha);
        }

        private void SetAlpha(float a)
        {
            if (group != null) group.alpha = a;
            if (canvas != null) canvas.enabled = a > 0.001f;
        }
    }
}
