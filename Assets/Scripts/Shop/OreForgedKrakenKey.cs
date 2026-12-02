namespace GarMonkz.Shop
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// A super-detailed, stylized 3D Ore-Forged Kraken Key the player can grip, carry, and bring up to the chained
    /// Kraken Caves Door. The mesh is assembled procedurally at Awake from Unity primitives so the key can be
    /// shipped without authored prefab assets:
    ///
    ///   Bow (handle)
    ///     * Thick octagonal/tentacle ring with 8 outer radial blades (tentacle limbs).
    ///     * Multi-tier crystal insets around the ring: Gold core, Ruby + Emerald arcs, Void & Prismatic accents.
    ///     * A glowing central Prismatic eye set into the bow's center.
    ///   Shaft
    ///     * Thick reinforced metallic cylinder with evenly carved rings and a mid collar.
    ///   Teeth (bit)
    ///     * Jagged, crystal-forged teeth at the end — three descending plates with faceted crystal nubs.
    ///
    /// Usage: drop this component on a root GameObject with a Rigidbody; it builds its mesh on Awake and acts as a
    /// <see cref="HandGrabbable"/> so the gorilla hands can grip, carry and present it to the door.
    /// </summary>
    [DisallowMultipleComponent]
    public class OreForgedKrakenKey : HandGrabbable
    {
        [Header("Scale")]
        [Tooltip("Overall length of the key from the far side of the bow to the tip of the teeth.")]
        [SerializeField] private float overallLength = 0.42f;
        [Tooltip("Radius of the ornate bow ring (handle end).")]
        [SerializeField] private float bowRadius = 0.070f;
        [Tooltip("Radius of the main metallic shaft.")]
        [SerializeField] private float shaftRadius = 0.0175f;

        [Header("Colors")]
        [SerializeField] private Color metalDark = new Color(0.17f, 0.17f, 0.21f);
        [SerializeField] private Color metalRim  = new Color(0.46f, 0.47f, 0.52f);
        [SerializeField] private Color goldInlay = new Color(1f, 0.82f, 0.28f);
        [SerializeField] private Color rubyInlay = new Color(0.95f, 0.18f, 0.22f);
        [SerializeField] private Color emeraldInlay = new Color(0.25f, 0.95f, 0.45f);
        [SerializeField] private Color voidInlay = new Color(0.32f, 0.08f, 0.58f);
        [SerializeField] private Color prismaticInlay = new Color(0.55f, 0.85f, 1f);

        [Header("FX")]
        [Tooltip("Pulsing glow intensity multiplier for the key's crystal inlays.")]
        [SerializeField] private float glowPulse = 0.35f;

        private readonly List<Renderer> gemRenderers = new List<Renderer>();
        private MaterialPropertyBlock block;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>True once the player has brought this specific key up to the chained door and consumed it.</summary>
        public bool WasConsumed { get; private set; }

        protected override void Awake()
        {
            // Build the key's parts BEFORE calling base.Awake() so HandGrabbable's collider / IgnoreCollision
            // bookkeeping sees the real colliders on the finished key.
            block = new MaterialPropertyBlock();
            Build();
            base.Awake();
        }

        private void Update()
        {
            if (gemRenderers.Count == 0) return;
            float k = 1f + Mathf.Sin(Time.time * 2.4f) * glowPulse;
            foreach (var r in gemRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                // Keep the authored emissive color but modulate its intensity.
                block.SetColor(EmissionId, r.sharedMaterial != null
                    ? r.sharedMaterial.GetColor(EmissionId) * k
                    : Color.white * k);
                r.SetPropertyBlock(block);
            }
        }

        /// <summary>Called by the chained door when the player hands the key to the padlock.</summary>
        public void ConsumeOnDoor()
        {
            if (WasConsumed) return;
            WasConsumed = true;
            Detach();
            // Fade the whole key, then destroy it.
            StartCoroutine(FadeAndDestroy());
        }

        private System.Collections.IEnumerator FadeAndDestroy()
        {
            foreach (var r in GetComponentsInChildren<Renderer>())
                if (r != null) r.transform.SetParent(transform, true);
            float t = 0f;
            var baseScale = transform.localScale;
            while (t < 0.9f)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / 0.9f);
                transform.localScale = baseScale * (1f - 0.65f * k);
                transform.position += Vector3.up * (Time.deltaTime * 0.25f);
                yield return null;
            }
            Destroy(gameObject);
        }

        // ---------------------------------------------------------------- mesh assembly

        private void Build()
        {
            // The shaft and teeth extend along +Z; the bow sits at -Z.
            float shaftLen = overallLength * 0.55f;
            float bowLen = overallLength * 0.32f;
            float teethLen = overallLength * 0.18f;

            // --- Shaft ---
            var shaft = CreatePrimitive(PrimitiveType.Cylinder, "Shaft", transform,
                new Vector3(0f, 0f, 0f),
                Quaternion.Euler(90f, 0f, 0f),
                new Vector3(shaftRadius * 2f, shaftLen * 0.5f, shaftRadius * 2f),
                metalDark);

            // Carved rings along the shaft.
            int ringCount = 5;
            for (int i = 0; i < ringCount; i++)
            {
                float f = (i + 0.5f) / ringCount;
                float z = Mathf.Lerp(-shaftLen * 0.45f, shaftLen * 0.45f, f);
                CreatePrimitive(PrimitiveType.Cylinder, "ShaftRing" + i, shaft.transform,
                    new Vector3(0f, z / (shaftLen * 0.5f), 0f),
                    Quaternion.identity,
                    new Vector3(1.22f, 0.04f, 1.22f),
                    metalRim);
            }

            // Mid collar (thick central band)
            CreatePrimitive(PrimitiveType.Cylinder, "ShaftCollar", shaft.transform,
                new Vector3(0f, 0f, 0f),
                Quaternion.identity,
                new Vector3(1.55f, 0.08f, 1.55f),
                metalRim);

            // --- Bow (ornate ring + tentacles + inlays) ---
            float bowZ = -shaftLen * 0.5f - bowLen * 0.35f;

            // Bow torus (two stacked discs make a thick ring).
            var bowRing = CreatePrimitive(PrimitiveType.Cylinder, "BowRing", transform,
                new Vector3(0f, 0f, bowZ),
                Quaternion.Euler(0f, 0f, 0f),
                new Vector3(bowRadius * 2f, bowRadius * 0.28f, bowRadius * 2f),
                metalDark);
            // Inner-cutout illusion: a slightly smaller, bright inner disc flushes with the ring face.
            CreatePrimitive(PrimitiveType.Cylinder, "BowInner", bowRing.transform,
                Vector3.zero, Quaternion.identity,
                new Vector3(0.62f, 1.05f, 0.62f),
                metalRim);

            // Eight tentacle-like radial blades around the bow.
            int blades = 8;
            for (int i = 0; i < blades; i++)
            {
                float a = i * Mathf.PI * 2f / blades;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                var worldPos = new Vector3(ca * bowRadius * 1.15f, sa * bowRadius * 1.15f, bowZ);
                var blade = CreatePrimitive(PrimitiveType.Capsule, "Tentacle" + i, transform,
                    worldPos,
                    Quaternion.FromToRotation(Vector3.up, new Vector3(ca, sa, 0f)),
                    new Vector3(bowRadius * 0.45f, bowRadius * 0.55f, bowRadius * 0.45f),
                    metalDark);
                // Tentacle tip bead
                CreatePrimitive(PrimitiveType.Sphere, "TentacleTip" + i, blade.transform,
                    new Vector3(0f, 0.85f, 0f), Quaternion.identity,
                    new Vector3(0.9f, 0.9f, 0.9f),
                    metalRim);
            }

            // Crystal inlays rotating around the bow ring: Gold / Ruby / Emerald / Void / Prismatic.
            Color[] gemCycle = { goldInlay, rubyInlay, emeraldInlay, voidInlay, prismaticInlay, goldInlay, emeraldInlay, rubyInlay };
            int inlayCount = gemCycle.Length;
            for (int i = 0; i < inlayCount; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / inlayCount;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                var worldPos = new Vector3(ca * bowRadius * 0.72f, sa * bowRadius * 0.72f, bowZ + bowRadius * 0.16f);
                var gem = CreatePrimitive(PrimitiveType.Cube, "GemInlay" + i, transform,
                    worldPos,
                    Quaternion.AngleAxis(a * Mathf.Rad2Deg + 22f, Vector3.forward),
                    new Vector3(bowRadius * 0.24f, bowRadius * 0.18f, bowRadius * 0.14f),
                    gemCycle[i]);
                MakeEmissive(gem, gemCycle[i], 2.4f);
                gemRenderers.Add(gem.GetComponent<Renderer>());
            }

            // Central Prismatic eye — glowing core in the bow's center.
            var eye = CreatePrimitive(PrimitiveType.Sphere, "PrismaticEye", transform,
                new Vector3(0f, 0f, bowZ + bowRadius * 0.08f),
                Quaternion.identity,
                new Vector3(bowRadius * 0.45f, bowRadius * 0.45f, bowRadius * 0.45f),
                prismaticInlay);
            MakeEmissive(eye, prismaticInlay, 3.5f);
            gemRenderers.Add(eye.GetComponent<Renderer>());

            // --- Teeth (bit) ---
            float teethZ = shaftLen * 0.5f + teethLen * 0.5f;
            var teethRoot = new GameObject("TeethRoot");
            teethRoot.transform.SetParent(transform, false);
            teethRoot.transform.localPosition = new Vector3(0f, 0f, shaftLen * 0.5f);

            // Three descending rectangular teeth plates (classic key bit profile), each with jagged crystal nubs.
            float[] plateOffsets = { 0.18f, 0.5f, 0.78f };
            float[] plateHeights = { 0.9f, 1.3f, 0.8f };
            for (int i = 0; i < plateOffsets.Length; i++)
            {
                float z = plateOffsets[i] * teethLen;
                var plate = CreatePrimitive(PrimitiveType.Cube, "ToothPlate" + i, teethRoot.transform,
                    new Vector3(0f, -shaftRadius * plateHeights[i] * 1.6f, z),
                    Quaternion.identity,
                    new Vector3(shaftRadius * 2.6f, shaftRadius * plateHeights[i] * 3.2f, teethLen * 0.22f),
                    metalDark);
                // Edge rim
                CreatePrimitive(PrimitiveType.Cube, "ToothEdge" + i, plate.transform,
                    new Vector3(0f, -0.48f, 0f),
                    Quaternion.identity,
                    new Vector3(1.05f, 0.1f, 1.08f),
                    metalRim);
                // Jagged crystal nub on the lower outer edge of the plate.
                var nubColor = i == 0 ? goldInlay : i == 1 ? rubyInlay : emeraldInlay;
                var nub = CreatePrimitive(PrimitiveType.Cube, "CrystalNub" + i, plate.transform,
                    new Vector3(0.65f, -0.35f, 0f),
                    Quaternion.AngleAxis(25f, Vector3.forward),
                    new Vector3(0.45f, 0.35f, 0.9f),
                    nubColor);
                MakeEmissive(nub, nubColor, 1.8f);
                gemRenderers.Add(nub.GetComponent<Renderer>());
            }

            // Spearhead crystal tip at the very end.
            var tip = CreatePrimitive(PrimitiveType.Cube, "BitTip", teethRoot.transform,
                new Vector3(0f, 0f, teethLen + shaftRadius * 0.4f),
                Quaternion.AngleAxis(45f, Vector3.forward),
                new Vector3(shaftRadius * 1.6f, shaftRadius * 1.6f, shaftRadius * 1.6f),
                prismaticInlay);
            MakeEmissive(tip, prismaticInlay, 2.2f);
            gemRenderers.Add(tip.GetComponent<Renderer>());

            EnsureBounds();
        }

        /// <summary>Spawns a primitive child with a solid tint + tidy transform.</summary>
        private static GameObject CreatePrimitive(PrimitiveType type, string name, Transform parent,
            Vector3 localPosition, Quaternion localRotation, Vector3 localScale, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            // Primitives arrive with a MeshCollider or box collider that we don't want on inert decor —
            // the root key already has a collider via HandGrabbable's setup.
            var ownCollider = go.GetComponent<Collider>();
            if (ownCollider != null) Destroy(ownCollider);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = localScale;
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                var mat = new Material(r.sharedMaterial != null ? r.sharedMaterial.shader : Shader.Find("Standard"));
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
                mat.color = color;
                r.sharedMaterial = mat;
            }
            return go;
        }

        /// <summary>Marks a primitive's material as emissive with a tinted glow (crystal inlays).</summary>
        private static void MakeEmissive(GameObject go, Color color, float strength)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null || r.sharedMaterial == null) return;
            var mat = r.sharedMaterial;
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", color * strength);
            mat.EnableKeyword("_EMISSION");
        }

        /// <summary>Ensures the root has a rigidbody-friendly collider that covers the whole built mesh.</summary>
        private void EnsureBounds()
        {
            if (GetComponent<Collider>() != null) return;
            var box = gameObject.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = new Vector3(bowRadius * 2.4f, bowRadius * 2.4f, overallLength);
        }
    }
}
