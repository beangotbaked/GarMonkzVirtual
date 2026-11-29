namespace GarMonkz.Shop
{
    using UnityEngine;

    /// <summary>One-shot explosion visuals: plays its particle systems, expands a glowing shockwave sphere and fades a flash light.</summary>
    public class ExplosionEffect : MonoBehaviour
    {
        [SerializeField] private ParticleSystem[] systems;
        [SerializeField] private Transform shockwave;
        [SerializeField] private Renderer shockwaveRenderer;
        [SerializeField] private Light flash;
        [SerializeField] private float radius = 3f;
        [SerializeField] private float shockwaveSeconds = 0.35f;
        [SerializeField] private float lifetime = 3f;
        [SerializeField] private Color shockwaveColor = new Color(1f, 0.6f, 0.2f, 0.5f);

        private float age;
        private float flashStart;
        private MaterialPropertyBlock block;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public void SetRadius(float r) => radius = r;

        private void Start()
        {
            foreach (var s in systems) if (s != null) s.Play(true);
            if (flash != null) flashStart = flash.intensity;
            block = new MaterialPropertyBlock();
        }

        private void Update()
        {
            age += Time.deltaTime;
            float k = Mathf.Clamp01(age / shockwaveSeconds);
            if (shockwave != null)
            {
                shockwave.localScale = Vector3.one * Mathf.Lerp(0.2f, radius * 2f, 1f - (1f - k) * (1f - k));
                if (shockwaveRenderer != null)
                {
                    var c = shockwaveColor; c.a *= 1f - k;
                    shockwaveRenderer.GetPropertyBlock(block); block.SetColor(BaseColor, c); shockwaveRenderer.SetPropertyBlock(block);
                }
                if (k >= 1f) shockwave.gameObject.SetActive(false);
            }
            if (flash != null) flash.intensity = flashStart * Mathf.Clamp01(1f - age / 0.5f);
            if (age >= lifetime) Destroy(gameObject);
        }
    }
}
