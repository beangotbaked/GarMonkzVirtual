namespace GarMonkz.Cosmetics
{
    using UnityEngine;

    /// <summary>
    /// Real-time planar mirror. A camera sits at the viewer's head reflected through the mirror plane and renders,
    /// through an off-axis frustum fitted exactly to the mirror frame, into a RenderTexture shown (flipped) on the
    /// mirror surface - so the reflection has correct perspective and parallax as you move. The near plane is the mirror
    /// plane, so nothing behind the mirror shows up. Renders the "LocalAvatar" layer, so you see your own gorilla.
    /// The camera only runs while someone is in front of the mirror and within <see cref="activeDistance"/>.
    /// This transform: centre of the mirror, forward = the side you look at it from, up = up.
    /// </summary>
    public class MirrorSurface : MonoBehaviour
    {
        [SerializeField] private Renderer surface;
        [SerializeField] private float width = 1.6f;
        [SerializeField] private float height = 2.3f;
        [SerializeField] private int resolution = 1024;
        [SerializeField] private float activeDistance = 16f;
        [SerializeField] private float farClip = 160f;
        [SerializeField] private LayerMask cullingMask = ~((1 << 1) | (1 << 5)); // not TransparentFX (the mirror itself) or UI

        private Camera cam;
        private RenderTexture rt;
        private Material mat;

        public bool Rendering => cam != null && cam.enabled;
        public Camera MirrorCamera => cam;
        public RenderTexture Texture => rt;

        private void Start()
        {
            rt = new RenderTexture(resolution, Mathf.RoundToInt(resolution * height / width), 24) { name = "Mirror RT", antiAliasing = 2 };
            var go = new GameObject("Mirror Camera");
            go.transform.SetParent(transform.parent, false);
            cam = go.AddComponent<Camera>();
            cam.targetTexture = rt;
            int local = LayerMask.NameToLayer(LocalGorillaAvatar.LayerName);
            cam.cullingMask = cullingMask | (local >= 0 ? 1 << local : 0);
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.allowHDR = false; cam.allowMSAA = true;
            cam.enabled = false;
            mat = surface.material;
            mat.SetTexture("_BaseMap", rt); mat.mainTexture = rt;
            mat.SetTextureScale("_BaseMap", new Vector2(-1f, 1f)); mat.SetTextureOffset("_BaseMap", new Vector2(1f, 0f));
            mat.mainTextureScale = new Vector2(-1f, 1f); mat.mainTextureOffset = new Vector2(1f, 0f);
        }

        private void OnDestroy()
        {
            if (rt != null) { rt.Release(); Destroy(rt); }
            if (cam != null) Destroy(cam.gameObject);
        }

        private void LateUpdate()
        {
            var main = Camera.main;
            if (main == null || cam == null) return;
            var eye = main.transform.position;
            var n = transform.forward; var c = transform.position;
            float dist = Vector3.Dot(eye - c, n);
            bool on = dist > 0.03f && (eye - c).sqrMagnitude < activeDistance * activeDistance;
            if (cam.enabled != on) cam.enabled = on;
            if (!on) return;

            // the reflected eye looks through the mirror frame from behind
            var eyeV = eye - 2f * dist * n;
            var up = transform.up; var right = Vector3.Cross(up, n);
            cam.transform.SetPositionAndRotation(eyeV, Quaternion.LookRotation(n, up));
            var pa = c - right * (width * 0.5f) - up * (height * 0.5f);
            float l = Vector3.Dot(right, pa - eyeV), b = Vector3.Dot(up, pa - eyeV);
            float near = Mathf.Max(0.01f, dist);
            cam.nearClipPlane = near; cam.farClipPlane = farClip;
            cam.projectionMatrix = Matrix4x4.Frustum(l, l + width, b, b + height, near, farClip);
        }
    }
}
