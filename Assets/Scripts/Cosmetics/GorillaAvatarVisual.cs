namespace GarMonkz.Cosmetics
{
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Stylized low-poly gorilla body posed from three tracked points (head + two hands): the head follows the head,
    /// the barrel torso hangs below it (yaw only), and each arm is a two-bone chain (upper arm + forearm) solved from the
    /// shoulder to the hand with the elbow bending out and down. Also applies the fur colour (MaterialPropertyBlock on
    /// the fur renderers), shows one hat, and billboards a name tag. Used by the networked avatar (remote players) and
    /// the local first-person avatar (mirror only, except the hands).
    /// </summary>
    public class GorillaAvatarVisual : MonoBehaviour
    {
        [Header("Tracked sources")]
        public Transform headSource;
        public Transform leftHandSource;
        public Transform rightHandSource;
        [Tooltip("Optional: rotation for the hands (e.g. the controllers when the position comes from hand followers).")]
        public Transform leftRotationSource;
        public Transform rightRotationSource;

        [Header("Parts")]
        public Transform head;
        public Transform torso;
        public Transform upperArmL, foreArmL, handL;
        public Transform upperArmR, foreArmR, handR;
        public GameObject[] hats = new GameObject[6];
        public TMP_Text nameTag;
        public Renderer[] furRenderers;
        public Renderer[] handRenderers;

        [Header("Proportions (m)")]
        public float neckDrop = 0.34f;
        public float shoulderWidth = 0.21f;
        public float shoulderUp = 0.13f;
        public float upperArmLength = 0.3f;
        public float foreArmLength = 0.33f;
        public float nameTagHeight = 0.42f;

        public bool showNameTag = true;

        private MaterialPropertyBlock block;
        private Color appliedFur = new Color(-1, -1, -1, -1);
        private int appliedHat = -1;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public Color Fur => appliedFur;
        public int Hat => appliedHat;

        public void SetFur(Color c)
        {
            if (c == appliedFur) return;
            appliedFur = c;
            if (block == null) block = new MaterialPropertyBlock();
            block.SetColor(BaseColor, c);
            if (furRenderers != null) foreach (var r in furRenderers) if (r != null) r.SetPropertyBlock(block);
        }

        public void SetHat(int index)
        {
            if (index == appliedHat) return;
            appliedHat = index;
            for (int i = 0; i < hats.Length; i++) if (hats[i] != null) hats[i].SetActive(i == index);
        }

        public void SetName(string playerName)
        {
            if (nameTag != null && nameTag.text != playerName) nameTag.text = playerName;
        }

        private void LateUpdate()
        {
            if (headSource == null) return;
            var hp = headSource.position; var hr = headSource.rotation;
            head.SetPositionAndRotation(hp, hr);

            var fwd = hr * Vector3.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = hr * Vector3.up * -1f; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            var body = Quaternion.LookRotation(fwd.normalized, Vector3.up);
            var torsoPos = hp - Vector3.up * neckDrop - body * Vector3.forward * 0.07f;
            torso.SetPositionAndRotation(torsoPos, body);

            PoseArm(+1, torsoPos, body, rightHandSource, rightRotationSource, upperArmR, foreArmR, handR);
            PoseArm(-1, torsoPos, body, leftHandSource, leftRotationSource, upperArmL, foreArmL, handL);

            if (nameTag != null)
            {
                bool show = showNameTag && !string.IsNullOrEmpty(nameTag.text);
                if (nameTag.enabled != show) nameTag.enabled = show;
                if (show)
                {
                    nameTag.transform.position = hp + Vector3.up * nameTagHeight;
                    var cam = Camera.main;
                    if (cam != null) nameTag.transform.rotation = Quaternion.LookRotation(nameTag.transform.position - cam.transform.position, Vector3.up);
                }
            }
        }

        private void PoseArm(int side, Vector3 torsoPos, Quaternion body, Transform src, Transform rotSrc, Transform upper, Transform fore, Transform hand)
        {
            if (src == null || upper == null) return;
            var shoulder = torsoPos + body * new Vector3(side * shoulderWidth, shoulderUp, 0f);
            var target = src.position;
            hand.SetPositionAndRotation(target, (rotSrc != null ? rotSrc : src).rotation);

            var d = target - shoulder; float dist = Mathf.Max(0.001f, d.magnitude); var dir = d / dist;
            float l1 = upperArmLength, l2 = foreArmLength;
            Vector3 elbow;
            if (dist >= l1 + l2 - 0.001f) { float k = dist / (l1 + l2); l1 *= k; l2 *= k; elbow = shoulder + dir * l1; }
            else
            {
                float a = (l1 * l1 - l2 * l2 + dist * dist) / (2f * dist);
                float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));
                var pole = body * new Vector3(side * 0.8f, -0.55f, -0.35f);
                var p = pole - dir * Vector3.Dot(pole, dir);
                if (p.sqrMagnitude < 1e-5f) p = body * Vector3.down;
                elbow = shoulder + dir * a + p.normalized * h;
            }
            Segment(upper, shoulder, elbow);
            Segment(fore, elbow, target);
        }

        /// <summary>Segment meshes run along local +Y from 0 to 1; stretch them from a to b.</summary>
        private static void Segment(Transform t, Vector3 a, Vector3 b)
        {
            var v = b - a; float len = v.magnitude;
            t.SetPositionAndRotation(a, len > 1e-4f ? Quaternion.FromToRotation(Vector3.up, v / len) : Quaternion.identity);
            t.localScale = new Vector3(1f, Mathf.Max(0.01f, len), 1f);
        }
    }
}
