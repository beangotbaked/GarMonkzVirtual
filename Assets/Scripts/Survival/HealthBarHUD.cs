namespace GarMonkz.Survival
{
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// World-space health bar that floats in the lower-left of the view (lazily following the head).
    /// Hidden at full HP; pops in when damaged or regenerating, shows a smooth fill + damage "chip" + HP number,
    /// and fades out again <see cref="hideDelay"/> seconds after the last damage / regeneration.
    /// </summary>
    public class HealthBarHUD : MonoBehaviour
    {
        [SerializeField] private PlayerHealth health;
        [SerializeField] private Transform head;

        [Header("UI")]
        [SerializeField] private Canvas canvas;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private RectTransform fill;
        [SerializeField] private UnityEngine.UI.Image fillImage;
        [SerializeField] private RectTransform chip;
        [SerializeField] private TMP_Text valueText;

        [Header("Placement")]
        [Tooltip("Position in the head's local space (metres): left, down, forward.")]
        [SerializeField] private Vector3 headOffset = new Vector3(-0.15f, -0.13f, 0.45f);
        [SerializeField] private float followSharpness = 10f;

        [Header("Behaviour")]
        [SerializeField] private float hideDelay = 3f;
        [SerializeField] private float fadeInSpeed = 8f;
        [SerializeField] private float fadeOutSpeed = 2.5f;
        [SerializeField] private float fillSharpness = 12f;
        [SerializeField] private float chipDelay = 0.4f;
        [SerializeField] private float chipSpeed = 0.6f;
        [SerializeField] private Color highColor = new Color(0.3f, 0.95f, 0.4f);
        [SerializeField] private Color midColor = new Color(1f, 0.85f, 0.2f);
        [SerializeField] private Color lowColor = new Color(1f, 0.25f, 0.2f);

        private float shownFill = 1f;
        private float chipFill = 1f;
        private float lastActivity = float.NegativeInfinity;
        private float lastDamage = float.NegativeInfinity;
        private float lastValue = 1f;
        private float pop;
        private Vector3 baseScale;

        public bool IsShowing => group != null && group.alpha > 0.01f;

        private void Start()
        {
            baseScale = transform.localScale;
            if (health == null) health = PlayerHealth.Local;
            if (health != null)
            {
                health.Damaged += OnDamaged;
                health.Respawned += OnRespawned;
                lastValue = health.Normalized;
                shownFill = chipFill = lastValue;
            }
            group.alpha = 0f;
            canvas.enabled = false;
            SnapToHead();
        }

        private void OnDestroy()
        {
            if (health != null)
            {
                health.Damaged -= OnDamaged;
                health.Respawned -= OnRespawned;
            }
        }

        private void OnDamaged(float amount)
        {
            lastActivity = lastDamage = Time.time;
            pop = 1f;
        }

        private void OnRespawned()
        {
            lastActivity = Time.time;
            shownFill = chipFill = 1f;
            pop = 1f;
        }

        private void LateUpdate()
        {
            if (health == null || head == null) return;

            float target = health.Normalized;
            if (target > lastValue + 0.0001f) lastActivity = Time.time; // regenerating keeps it up
            lastValue = target;

            bool visible = Time.time - lastActivity < hideDelay;
            float speed = visible ? fadeInSpeed : fadeOutSpeed;
            if (!IsShowing && visible) SnapToHead();
            group.alpha = Mathf.MoveTowards(group.alpha, visible ? 1f : 0f, speed * Time.deltaTime);
            canvas.enabled = group.alpha > 0.001f;
            if (!canvas.enabled) return;

            // Smooth fill, then a lagging "chip" that shows how much was just lost.
            shownFill = Mathf.Lerp(shownFill, target, 1f - Mathf.Exp(-fillSharpness * Time.deltaTime));
            if (chipFill < shownFill) chipFill = shownFill;
            else if (Time.time - lastDamage > chipDelay) chipFill = Mathf.MoveTowards(chipFill, shownFill, chipSpeed * Time.deltaTime);

            fill.anchorMax = new Vector2(shownFill, 1f);
            chip.anchorMax = new Vector2(chipFill, 1f);
            fillImage.color = shownFill > 0.5f ? Color.Lerp(midColor, highColor, (shownFill - 0.5f) * 2f)
                                               : Color.Lerp(lowColor, midColor, shownFill * 2f);
            valueText.text = "HP " + Mathf.CeilToInt(health.Current);

            pop = Mathf.MoveTowards(pop, 0f, 4f * Time.deltaTime);
            transform.localScale = baseScale * (1f + 0.12f * pop * pop);

            var targetPos = head.TransformPoint(headOffset);
            float k = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, targetPos, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(transform.position - head.position, head.up), k);
        }

        private void SnapToHead()
        {
            if (head == null) return;
            transform.position = head.TransformPoint(headOffset);
            transform.rotation = Quaternion.LookRotation(transform.position - head.position, head.up);
        }
    }
}
