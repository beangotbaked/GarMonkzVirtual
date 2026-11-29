namespace GarMonkz.Events
{
    using TMPro;
    using UnityEngine;

    /// <summary>Big world-space announcement banner that floats in front of the player's view and fades in/out.</summary>
    public class EventAnnouncer : MonoBehaviour
    {
        [SerializeField] private TextMeshPro text;
        [SerializeField] private Vector3 headOffset = new Vector3(0f, 0.16f, 0.95f);
        [SerializeField] private float followSharpness = 6f;
        [SerializeField] private float fadeSpeed = 3f;

        private float showUntil = float.NegativeInfinity;
        private float alpha;
        private Color color = Color.white;

        public bool IsShowing => alpha > 0.01f;
        public string CurrentText => text != null ? text.text : "";

        public void Show(string message, Color c, float seconds = 5f)
        {
            if (text == null) return;
            text.text = message;
            color = c;
            showUntil = Time.time + seconds;
            if (alpha < 0.01f) Snap();
        }

        private void Snap()
        {
            var head = Head();
            if (head == null) return;
            transform.position = head.TransformPoint(headOffset);
            transform.rotation = Quaternion.LookRotation(transform.position - head.position, Vector3.up);
        }

        private static Transform Head()
        {
            var p = GorillaLocomotion.Player.Instance;
            return p != null ? p.headCollider.transform : null;
        }

        private void LateUpdate()
        {
            if (text == null) return;
            alpha = Mathf.MoveTowards(alpha, Time.time < showUntil ? 1f : 0f, fadeSpeed * Time.deltaTime);
            text.enabled = alpha > 0.01f;
            if (!text.enabled) return;
            var head = Head();
            if (head != null)
            {
                float k = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
                transform.position = Vector3.Lerp(transform.position, head.TransformPoint(headOffset), k);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(transform.position - head.position, Vector3.up), k);
            }
            var c = color; c.a = alpha * (0.85f + 0.15f * Mathf.Sin(Time.time * 6f));
            text.color = c;
        }
    }
}
