namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// Draws temporary glowing shells over objects (and extra meshes such as floor danger rings) with a GlowShell
    /// material, without touching the objects themselves. Used by the Crystal Resonance pulse and the Hazard Scanner.
    /// Each highlight can start after a delay (so it pops when a sonar wave reaches it), fades in, pulses and fades out.
    /// Shells follow their renderers every frame (e.g. a falling dripstone) and skip hidden ones.
    /// </summary>
    public class HighlightGlow : MonoBehaviour
    {
        private class Entry
        {
            public Renderer[] renderers;     // highlight these renderers' meshes...
            public Mesh mesh;                // ...or this mesh at this matrix
            public Matrix4x4 matrix;
            public Material material;
            public Color color;
            public float start, end;
        }

        private static HighlightGlow runner;
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private readonly List<Entry> entries = new List<Entry>();
        private MaterialPropertyBlock block;

        public static int ActiveCount => runner != null ? runner.CountActive() : 0;

        private static HighlightGlow Runner
        {
            get
            {
                if (runner == null)
                {
                    var go = new GameObject("Highlight Glow Runner");
                    runner = go.AddComponent<HighlightGlow>();
                }
                return runner;
            }
        }

        /// <summary>Glow shell over every mesh renderer (not particles) under these renderers' objects.</summary>
        public static void Highlight(IEnumerable<Renderer> renderers, Material material, Color color, float seconds, float delay = 0f)
        {
            var list = new List<Renderer>();
            foreach (var r in renderers)
                if (r is MeshRenderer && r.GetComponent<MeshFilter>() != null && r.GetComponent<MeshFilter>().sharedMesh != null) list.Add(r);
            if (list.Count == 0 || material == null) return;
            Runner.entries.Add(new Entry { renderers = list.ToArray(), material = material, color = color, start = Time.time + delay, end = Time.time + delay + seconds });
        }

        /// <summary>Glowing mesh drawn at a fixed matrix (e.g. a danger ring on the floor).</summary>
        public static void HighlightMesh(Mesh mesh, Matrix4x4 matrix, Material material, Color color, float seconds, float delay = 0f)
        {
            if (mesh == null || material == null) return;
            Runner.entries.Add(new Entry { mesh = mesh, matrix = matrix, material = material, color = color, start = Time.time + delay, end = Time.time + delay + seconds });
        }

        private int CountActive()
        {
            int n = 0;
            foreach (var e in entries) if (Time.time >= e.start && Time.time < e.end) n++;
            return n;
        }

        private void Update()
        {
            if (block == null) block = new MaterialPropertyBlock();
            float now = Time.time;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var e = entries[i];
                if (now >= e.end) { entries.RemoveAt(i); continue; }
                if (now < e.start) continue;

                float age = now - e.start, left = e.end - now;
                float k = Mathf.Clamp01(age / 0.15f) * Mathf.Clamp01(left / 0.6f) * (0.8f + 0.2f * Mathf.Sin(age * 9f));
                var c = e.color; c.a = k;
                block.SetColor(ColorId, c);

                if (e.mesh != null)
                {
                    Graphics.DrawMesh(e.mesh, e.matrix, e.material, 0, null, 0, block, false, false, false);
                    continue;
                }
                foreach (var r in e.renderers)
                {
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                    for (int s = 0; s < mesh.subMeshCount; s++)
                        Graphics.DrawMesh(mesh, r.localToWorldMatrix, e.material, 0, null, s, block, false, false, false);
                }
            }
        }

        private void OnDestroy() { if (runner == this) runner = null; }
    }
}
