namespace GarMonkz.Mining
{
    using System.Collections;
    using UnityEngine;
    using UnityEngine.Events;

    /// <summary>
    /// A physical push-button pressed by a GorillaHand (hand follower) entering its trigger.
    /// Has a press cooldown, a depress animation, a click + haptic, and an onPressed event.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class PhysicalButton : MonoBehaviour
    {
        [Tooltip("The part that moves down when pressed.")]
        [SerializeField] private Transform cap;
        [SerializeField] private Renderer capRenderer;
        [Tooltip("How far the cap travels, in the button's local down direction.")]
        [SerializeField] private float pressDepth = 0.012f;
        [SerializeField] private float pressCooldown = 0.5f;
        [SerializeField] private float pressAnimSeconds = 0.2f;
        [Tooltip("Ignore hands that are holding something (e.g. the drone button while you feed the drone a chunk).")]
        [SerializeField] private bool ignoreHandsHoldingItems;

        public UnityEvent onPressed = new UnityEvent();

        private Vector3 capRestPosition;
        private float lastPressTime = float.NegativeInfinity;
        private Coroutine pressAnimation;
        private MaterialPropertyBlock block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public bool IsOnCooldown => Time.time - lastPressTime < pressCooldown;

        private void Awake()
        {
            if (cap != null)
            {
                capRestPosition = cap.localPosition;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            var hand = other.GetComponentInParent<GorillaHand>();
            if (hand != null)
            {
                if (ignoreHandsHoldingItems && hand.Held != null) return;
                Press(hand);
            }
        }

        /// <summary>Presses the button (hand may be null, e.g. from code).</summary>
        public void Press(GorillaHand hand = null)
        {
            if (IsOnCooldown)
            {
                return;
            }

            lastPressTime = Time.time;
            if (cap != null)
            {
                if (pressAnimation != null) StopCoroutine(pressAnimation);
                pressAnimation = StartCoroutine(AnimatePress());
            }

            MiningFeedback.Play(MiningSound.Click, transform.position, 0.6f);
            if (hand != null)
            {
                hand.Pulse(0.3f, 0.04f);
            }

            onPressed.Invoke();
        }

        public void SetColor(Color color)
        {
            if (capRenderer == null)
            {
                return;
            }

            block ??= new MaterialPropertyBlock();
            capRenderer.GetPropertyBlock(block);
            block.SetColor(BaseColorId, color);
            capRenderer.SetPropertyBlock(block);
        }

        private IEnumerator AnimatePress()
        {
            var pressed = capRestPosition + Vector3.down * pressDepth;
            float down = pressAnimSeconds * 0.3f;
            float up = pressAnimSeconds - down;
            for (float t = 0f; t < down; t += Time.deltaTime)
            {
                cap.localPosition = Vector3.Lerp(capRestPosition, pressed, t / down);
                yield return null;
            }
            for (float t = 0f; t < up; t += Time.deltaTime)
            {
                cap.localPosition = Vector3.Lerp(pressed, capRestPosition, t / up);
                yield return null;
            }
            cap.localPosition = capRestPosition;
            pressAnimation = null;
        }
    }
}
