namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>Per-level backpack colours, shared by the worn bag, the dropped bag items and networked avatars.</summary>
    public static class BackpackTint
    {
        private static readonly Color[] Colors =
        {
            new Color(0.55f, 0.36f, 0.2f),   // Lv1 Basic - brown leather
            new Color(0.32f, 0.45f, 0.24f),  // Lv2 - olive canvas
            new Color(0.2f, 0.36f, 0.62f),   // Lv3 - expedition blue
            new Color(0.72f, 0.18f, 0.16f),  // Lv4 - crimson
        };
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static MaterialPropertyBlock block;

        public static Color ColorFor(int level) => Colors[Mathf.Clamp(level - 1, 0, Colors.Length - 1)];

        /// <summary>Tints every renderer under root except the straps and the dark bag opening.</summary>
        public static void Apply(Transform root, int level)
        {
            if (root == null || level < 1) return;
            block ??= new MaterialPropertyBlock();
            var c = ColorFor(level);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.StartsWith("Strap") || r.name.StartsWith("Opening") || r is ParticleSystemRenderer || r.GetComponent<TMPro.TMP_Text>() != null) continue;
                r.GetPropertyBlock(block);
                block.SetColor(BaseColorId, c);
                block.SetColor(ColorId, c);
                r.SetPropertyBlock(block);
            }
        }
    }
}
