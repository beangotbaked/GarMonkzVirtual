namespace GarMonkz.Mining
{
    using TMPro;
    using UnityEngine;

    /// <summary>Short-lived world-space text that rises, faces the player and fades out (e.g. "Pickaxe Too Weak!").</summary>
    public class FloatingPopup : MonoBehaviour
    {
        private TextMeshPro text;
        private Transform viewer;
        private Color baseColor;
        private float lifetime;
        private float age;
        private float riseSpeed;

        /// <param name="height">Approximate letter height in metres.</param>
        public static FloatingPopup Show(string message, Vector3 position, Color color, float height = 0.08f, float seconds = 1.3f)
        {
            var go = new GameObject("Popup: " + message, typeof(RectTransform));
            go.transform.position = position;
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.text = message;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = height * 10f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = color;
            tmp.rectTransform.sizeDelta = new Vector2(2f, 0.5f);
            tmp.textWrappingMode = TextWrappingModes.NoWrap;

            var popup = go.AddComponent<FloatingPopup>();
            popup.text = tmp;
            popup.baseColor = color;
            popup.lifetime = seconds;
            popup.riseSpeed = 0.25f;
            var player = GorillaLocomotion.Player.Instance;
            popup.viewer = player != null ? player.headCollider.transform : (Camera.main != null ? Camera.main.transform : null);
            popup.FaceViewer();
            return popup;
        }

        private void LateUpdate()
        {
            age += Time.deltaTime;
            transform.position += Vector3.up * (riseSpeed * Time.deltaTime);
            FaceViewer();
            float k = Mathf.Clamp01(age / lifetime);
            text.color = new Color(baseColor.r, baseColor.g, baseColor.b, baseColor.a * (1f - k * k));
            if (age >= lifetime)
            {
                Destroy(gameObject);
            }
        }

        private void FaceViewer()
        {
            if (viewer == null) return;
            var dir = transform.position - viewer.position;
            if (dir.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        }
    }
}
