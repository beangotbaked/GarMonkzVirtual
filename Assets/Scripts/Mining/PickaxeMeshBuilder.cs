namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// Procedural GILLA / Gorilla Tag-style pickaxe mesh builder. Generates thick, stylized,
    /// multi-part geometry at runtime for all 7 tiers (Wooden → Prismatic). Attach to the
    /// pickaxe root alongside PickaxeVisual; PickaxeVisual.Apply(tier) calls Rebuild(tier)
    /// automatically when this is present.
    ///
    /// Design brief: thick and sturdy in the CENTER (chunky hub + beefy collar), tapering
    /// SMOOTHLY on BOTH sides into sharp, multi-faceted crystal/metal spike tips.
    ///
    /// Parts (spawned as named child GameObjects):
    ///   _Handle  — bezier-curved cylinder, mid-grip bulge for Gorilla hand ergonomics
    ///   _Head    — chunky double-sided head: front spike + back spike, each progressively
    ///              tapered through three rings into a drooped faceted tip
    ///   _Hub     — fat cylindrical hub wrapping the handle at the head attachment
    ///   _Collar  — thick torus eye-socket ring
    ///   _Pommel  — rounded dome butt-cap
    ///   _GripN   — raised leather wrap strips spiraling along grip zone (T2+)
    ///   _RivetN  — small dome rivets around the collar (T2+)
    ///   _TipAnchor — empty transform at the front tip position (runtime-updated); the pickaxe's
    ///              PickaxeMiner trigger collider is auto-aligned to it after every Rebuild.
    /// </summary>
    [DisallowMultipleComponent]
    public class PickaxeMeshBuilder : MonoBehaviour
    {
        // -----------------------------------------------------------------------------------------
        // Tier configurations
        // -----------------------------------------------------------------------------------------

        [System.Serializable]
        public class TierConfig
        {
            public float handleLength   = 0.55f;
            public float handleRadius   = 0.036f;  // thicker for Gorilla hand grip
            public float handleCurve    = 0.040f;  // X-axis bow at mid-point
            public float gripBulge      = 0.18f;   // extra radius fraction at mid-grip
            public float headTotalLen   = 0.44f;   // spike-to-spike span (both sides)
            public float frontFraction  = 0.56f;   // of headTotalLen that is the front spike
            public float hubHeight      = 0.11f;   // thick chunky center hub
            public float hubRadius      = 0.058f;  // beefy — bigger than collar
            public float collarRadius   = 0.046f;
            public float collarTube     = 0.018f;  // thicker torus
            public int   rivetCount     = 0;
            public int   gripTurns      = 0;

            // Spike taper (shared front/back). Larger spikeBaseRadius = chunkier shoulders.
            public float spikeBaseRadius = 0.062f;
            public float spikeMidFactor  = 0.52f;
            public float spikeTipFactor  = 0.14f;
            public float tipDroop        = 0.006f;

            public Color headAlbedo     = new Color(0.60f, 0.60f, 0.62f);
            public Color handleAlbedo   = new Color(0.45f, 0.30f, 0.15f);
            public Color collarAlbedo   = new Color(0.52f, 0.52f, 0.54f);
            public Color gripAlbedo     = new Color(0.22f, 0.14f, 0.09f);
            public float headMetallic   = 0.85f;
            public float headSmooth     = 0.55f;
            public Color headEmission   = default;
            public float emissionMult   = 0f;
            public Color edgeWear       = new Color(0.85f, 0.84f, 0.82f);
        }

        // Built-in defaults — override via inspector if needed.
        private static readonly TierConfig[] DefaultTiers =
        {
            // T1 Wooden — chunky unadorned iron pick
            new TierConfig {
                handleLength=0.54f, handleRadius=0.038f, handleCurve=0.028f, gripBulge=0.20f,
                headTotalLen=0.42f, frontFraction=0.56f,
                hubHeight=0.14f, hubRadius=0.072f,
                collarRadius=0.056f, collarTube=0.022f,
                spikeBaseRadius=0.072f, spikeMidFactor=0.46f, spikeTipFactor=0.09f, tipDroop=0.008f,
                rivetCount=0, gripTurns=0,
                headAlbedo=new Color(0.52f,0.50f,0.48f), handleAlbedo=new Color(0.52f,0.35f,0.17f),
                collarAlbedo=new Color(0.50f,0.48f,0.46f), gripAlbedo=new Color(0.30f,0.19f,0.08f),
                headMetallic=0.70f, headSmooth=0.32f, headEmission=default, emissionMult=0f,
                edgeWear=new Color(0.78f,0.76f,0.74f) },
            // T2 Metal — forged iron, chunky, 4 rivets
            new TierConfig {
                handleLength=0.55f, handleRadius=0.038f, handleCurve=0.036f, gripBulge=0.20f,
                headTotalLen=0.44f, frontFraction=0.56f,
                hubHeight=0.15f, hubRadius=0.076f,
                collarRadius=0.059f, collarTube=0.023f,
                spikeBaseRadius=0.078f, spikeMidFactor=0.45f, spikeTipFactor=0.08f, tipDroop=0.008f,
                rivetCount=4, gripTurns=3,
                headAlbedo=new Color(0.60f,0.60f,0.62f), handleAlbedo=new Color(0.45f,0.30f,0.15f),
                collarAlbedo=new Color(0.56f,0.56f,0.58f), gripAlbedo=new Color(0.22f,0.14f,0.09f),
                headMetallic=0.88f, headSmooth=0.54f, headEmission=default, emissionMult=0f,
                edgeWear=new Color(0.85f,0.84f,0.82f) },
            // T3 Gold — polished gold, 6 rivets, chunkier
            new TierConfig {
                handleLength=0.56f, handleRadius=0.037f, handleCurve=0.038f, gripBulge=0.22f,
                headTotalLen=0.46f, frontFraction=0.57f,
                hubHeight=0.16f, hubRadius=0.080f,
                collarRadius=0.062f, collarTube=0.024f,
                spikeBaseRadius=0.084f, spikeMidFactor=0.44f, spikeTipFactor=0.08f, tipDroop=0.008f,
                rivetCount=6, gripTurns=4,
                headAlbedo=new Color(0.90f,0.75f,0.25f), handleAlbedo=new Color(0.47f,0.32f,0.14f),
                collarAlbedo=new Color(0.88f,0.72f,0.22f), gripAlbedo=new Color(0.20f,0.13f,0.07f),
                headMetallic=0.92f, headSmooth=0.68f,
                headEmission=new Color(0.6f,0.45f,0.0f), emissionMult=0.4f,
                edgeWear=new Color(1.0f,0.92f,0.65f) },
            // T4 Emerald — crystalline faceted
            new TierConfig {
                handleLength=0.57f, handleRadius=0.036f, handleCurve=0.040f, gripBulge=0.22f,
                headTotalLen=0.48f, frontFraction=0.58f,
                hubHeight=0.17f, hubRadius=0.084f,
                collarRadius=0.066f, collarTube=0.025f,
                spikeBaseRadius=0.090f, spikeMidFactor=0.43f, spikeTipFactor=0.07f, tipDroop=0.007f,
                rivetCount=6, gripTurns=5,
                headAlbedo=new Color(0.20f,0.55f,0.30f), handleAlbedo=new Color(0.35f,0.24f,0.12f),
                collarAlbedo=new Color(0.18f,0.52f,0.28f), gripAlbedo=new Color(0.17f,0.11f,0.07f),
                headMetallic=0.90f, headSmooth=0.72f,
                headEmission=new Color(0.0f,0.8f,0.3f), emissionMult=0.6f,
                edgeWear=new Color(0.4f,1.0f,0.5f) },
            // T5 Amethyst / Ruby — stronger faceted crystal spikes
            new TierConfig {
                handleLength=0.58f, handleRadius=0.036f, handleCurve=0.042f, gripBulge=0.24f,
                headTotalLen=0.50f, frontFraction=0.58f,
                hubHeight=0.18f, hubRadius=0.088f,
                collarRadius=0.070f, collarTube=0.026f,
                spikeBaseRadius=0.096f, spikeMidFactor=0.42f, spikeTipFactor=0.07f, tipDroop=0.007f,
                rivetCount=8, gripTurns=5,
                headAlbedo=new Color(0.45f,0.25f,0.70f), handleAlbedo=new Color(0.30f,0.19f,0.11f),
                collarAlbedo=new Color(0.42f,0.22f,0.68f), gripAlbedo=new Color(0.16f,0.10f,0.07f),
                headMetallic=0.92f, headSmooth=0.75f,
                headEmission=new Color(0.6f,0.1f,1.0f), emissionMult=0.8f,
                edgeWear=new Color(0.8f,0.5f,1.0f) },
            // T6 Void — near-black with blue edge-glow
            new TierConfig {
                handleLength=0.59f, handleRadius=0.035f, handleCurve=0.046f, gripBulge=0.25f,
                headTotalLen=0.52f, frontFraction=0.58f,
                hubHeight=0.19f, hubRadius=0.092f,
                collarRadius=0.074f, collarTube=0.027f,
                spikeBaseRadius=0.102f, spikeMidFactor=0.41f, spikeTipFactor=0.065f, tipDroop=0.007f,
                rivetCount=8, gripTurns=6,
                headAlbedo=new Color(0.08f,0.08f,0.12f), handleAlbedo=new Color(0.14f,0.10f,0.11f),
                collarAlbedo=new Color(0.06f,0.06f,0.10f), gripAlbedo=new Color(0.10f,0.08f,0.09f),
                headMetallic=0.95f, headSmooth=0.80f,
                headEmission=new Color(0.1f,0.2f,1.0f), emissionMult=1.2f,
                edgeWear=new Color(0.3f,0.5f,1.0f) },
            // T7 Prismatic — iridescent chrome, longest + sharpest
            new TierConfig {
                handleLength=0.60f, handleRadius=0.035f, handleCurve=0.048f, gripBulge=0.26f,
                headTotalLen=0.54f, frontFraction=0.58f,
                hubHeight=0.20f, hubRadius=0.096f,
                collarRadius=0.078f, collarTube=0.028f,
                spikeBaseRadius=0.108f, spikeMidFactor=0.40f, spikeTipFactor=0.055f, tipDroop=0.007f,
                rivetCount=10, gripTurns=6,
                headAlbedo=new Color(0.75f,0.75f,0.80f), handleAlbedo=new Color(0.20f,0.15f,0.17f),
                collarAlbedo=new Color(0.70f,0.70f,0.76f), gripAlbedo=new Color(0.12f,0.10f,0.11f),
                headMetallic=0.98f, headSmooth=0.90f,
                headEmission=new Color(0.8f,0.4f,1.0f), emissionMult=1.8f,
                edgeWear=new Color(1.0f,0.9f,1.0f) },
        };

        // -----------------------------------------------------------------------------------------
        // State
        // -----------------------------------------------------------------------------------------

        private Transform partHandle, partHead, partHub, partCollar, partPommel, partTipAnchor;
        private readonly List<Transform> partGripStrips = new List<Transform>();
        private readonly List<Transform> partRivets     = new List<Transform>();

        private Material matHead, matHandle, matCollar, matGrip;

        private static readonly int IdBase    = Shader.PropertyToID("_BaseColor");
        private static readonly int IdBaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int IdMetal   = Shader.PropertyToID("_Metallic");
        private static readonly int IdSmooth  = Shader.PropertyToID("_Smoothness");
        private static readonly int IdEmit    = Shader.PropertyToID("_EmissionColor");

        public int CurrentTier { get; private set; }

        /// <summary>World-local position of the front spike tip (used to re-align the mining collider).</summary>
        public Vector3 FrontTipLocal { get; private set; }

        /// <summary>World-local position of the back spike tip.</summary>
        public Vector3 BackTipLocal { get; private set; }

        // forge skin override (null = no skin active)
        private Color? forgeSkinColor;
        private float  forgeSkinMetallic;
        private float  forgeSkinSmooth;

        // -----------------------------------------------------------------------------------------
        // Public API
        // -----------------------------------------------------------------------------------------

        public void Rebuild(int tier)
        {
            CurrentTier = tier;
            int idx = Mathf.Clamp(tier - 1, 0, DefaultTiers.Length - 1);
            var cfg = DefaultTiers[idx];
            EnsureMaterials(cfg);
            EnsureParts(cfg);
            BuildHandle(cfg);
            BuildHub(cfg);
            BuildHead(cfg);
            BuildCollar(cfg);
            BuildPommel(cfg);
            RebuildGripTape(cfg);
            RebuildRivets(cfg);
            UpdateTipAnchor(cfg);
            AlignMinerCollider(cfg);
            ApplyForgeSkinOverride();
        }

        /// <summary>Sets a forge-material colour override on the metallic parts (head, hub, collar, rivets, pommel).</summary>
        public void SetForgeSkin(Color color, float metallic, float smooth)
        {
            forgeSkinColor    = color;
            forgeSkinMetallic = metallic;
            forgeSkinSmooth   = smooth;
            ApplyForgeSkinOverride();
        }

        /// <summary>Removes the forge skin override and reverts to the tier's default material.</summary>
        public void ClearForgeSkin()
        {
            forgeSkinColor = null;
            ApplyForgeSkinOverride();
        }

        private void ApplyForgeSkinOverride()
        {
            if (!forgeSkinColor.HasValue) return;

            var block = new MaterialPropertyBlock();
            block.SetColor(IdBase,   forgeSkinColor.Value);
            block.SetFloat(IdMetal,  forgeSkinMetallic);
            block.SetFloat(IdSmooth, forgeSkinSmooth);

            ApplyBlockToChildren(block, "_Head");
            ApplyBlockToChildren(block, "_Hub");
            ApplyBlockToChildren(block, "_Collar");
            ApplyBlockToChildren(block, "_Pommel");

            // rivets — iterate until no more _RivetN children
            int i = 0;
            while (true)
            {
                var t = transform.Find("_Rivet" + i);
                if (t == null) break;
                if (t.TryGetComponent<Renderer>(out var r)) r.SetPropertyBlock(block);
                i++;
            }
        }

        private void ApplyBlockToChildren(MaterialPropertyBlock block, string partName)
        {
            var t = transform.Find(partName);
            if (t != null && t.TryGetComponent<Renderer>(out var r)) r.SetPropertyBlock(block);
        }

        // -----------------------------------------------------------------------------------------
        // Materials & textures
        // -----------------------------------------------------------------------------------------

        private void EnsureMaterials(TierConfig cfg)
        {
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (matHead   == null) { matHead   = new Material(sh) { name = "PickHead" };   }
            if (matHandle == null) { matHandle = new Material(sh) { name = "PickHandle" }; }
            if (matCollar == null) { matCollar = new Material(sh) { name = "PickCollar" }; }
            if (matGrip   == null) { matGrip   = new Material(sh) { name = "PickGrip" };   }

            ApplyMat(matHead,   cfg.headAlbedo,   cfg.headMetallic, cfg.headSmooth,
                     cfg.headEmission * cfg.emissionMult,
                     GenMetalTex(128, cfg.headAlbedo, cfg.edgeWear, 55));
            ApplyMat(matHandle, cfg.handleAlbedo, 0.0f, 0.28f, Color.black,
                     GenWoodTex(128, cfg.handleAlbedo));
            ApplyMat(matCollar, cfg.collarAlbedo, cfg.headMetallic, cfg.headSmooth * 0.9f,
                     cfg.headEmission * (cfg.emissionMult * 0.5f), null);
            ApplyMat(matGrip,   cfg.gripAlbedo,   0.1f, 0.22f, Color.black,
                     GenLeatherTex(64, cfg.gripAlbedo));
        }

        private void ApplyMat(Material m, Color albedo, float metallic, float smooth, Color emission, Texture2D tex)
        {
            m.SetColor(IdBase, albedo);
            m.SetFloat(IdMetal, metallic);
            m.SetFloat(IdSmooth, smooth);
            if (emission.maxColorComponent > 0.01f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor(IdEmit, emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                m.DisableKeyword("_EMISSION");
            }
            if (tex != null) m.SetTexture(IdBaseMap, tex);
        }

        private static Texture2D GenMetalTex(int sz, Color baseColor, Color edgeWear, int scratches)
        {
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            var px  = new Color32[sz * sz];
            var b32 = (Color32)baseColor;
            for (int i = 0; i < px.Length; i++) px[i] = b32;

            var rng = new System.Random(7);
            for (int i = 0; i < px.Length; i++)
            {
                float n = (float)rng.NextDouble() * 0.10f - 0.05f;
                px[i].r = ClampByte(px[i].r + (int)(n * 255));
                px[i].g = ClampByte(px[i].g + (int)(n * 255));
                px[i].b = ClampByte(px[i].b + (int)(n * 255));
            }
            var sw = (Color32)Color.Lerp(edgeWear, Color.white, 0.3f);
            for (int s = 0; s < scratches; s++)
            {
                int y0 = rng.Next(sz), x0 = rng.Next(sz / 3);
                int len = rng.Next(sz / 5, sz / 2);
                float alpha = (float)rng.NextDouble() * 0.5f + 0.12f;
                for (int x = x0; x < x0 + len && x < sz; x++)
                {
                    int idx = y0 * sz + x;
                    px[idx].r = BlendByte(px[idx].r, sw.r, alpha);
                    px[idx].g = BlendByte(px[idx].g, sw.g, alpha);
                    px[idx].b = BlendByte(px[idx].b, sw.b, alpha);
                }
            }
            // edge-wear gradient brightens near U=0 and U=1 (both spike tips)
            var ew32 = (Color32)edgeWear;
            for (int x = 0; x < sz; x++)
            {
                float u = (float)x / sz;
                float edge = Mathf.Pow(1f - u, 4f) + Mathf.Pow(u, 4f);
                edge = Mathf.Clamp01(edge * 2.5f);
                for (int y = 0; y < sz; y++)
                {
                    int idx = y * sz + x;
                    px[idx].r = BlendByte(px[idx].r, ew32.r, edge);
                    px[idx].g = BlendByte(px[idx].g, ew32.g, edge);
                    px[idx].b = BlendByte(px[idx].b, ew32.b, edge);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            tex.wrapMode = TextureWrapMode.Repeat;
            return tex;
        }

        private static Texture2D GenWoodTex(int sz, Color baseColor)
        {
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            var px  = new Color32[sz * sz];
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float grain  = Mathf.PerlinNoise(x * 0.20f, y * 1.5f);
                    float grain2 = Mathf.PerlinNoise(x * 0.65f + 50f, y * 2.9f + 30f) * 0.28f;
                    float ring   = Mathf.Sin(x * 0.95f + Mathf.PerlinNoise(y * 0.05f, 0f) * 11f) * 0.5f + 0.5f;
                    float comb   = Mathf.Clamp01(grain + grain2 - 0.38f);
                    var   c      = Color.Lerp(baseColor * 0.68f, baseColor * 1.22f, Mathf.Lerp(comb, ring, 0.38f));
                    px[y * sz + x] = (Color32)c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            tex.wrapMode = TextureWrapMode.Repeat;
            return tex;
        }

        private static Texture2D GenLeatherTex(int sz, Color baseColor)
        {
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            var px  = new Color32[sz * sz];
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float ridge = Mathf.Abs(Mathf.Sin(y * Mathf.PI * 0.6f));
                    float pore  = Mathf.PerlinNoise(x * 0.9f, y * 0.9f) * 0.18f;
                    var c = Color.Lerp(baseColor * 0.72f, baseColor * 1.18f, Mathf.Clamp01(ridge + pore));
                    px[y * sz + x] = (Color32)c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            tex.wrapMode = TextureWrapMode.Repeat;
            return tex;
        }

        private static byte ClampByte(int v) => (byte)Mathf.Clamp(v, 0, 255);
        private static byte BlendByte(byte src, byte dst, float t)
            => ClampByte(src + (int)((dst - src) * t));

        // -----------------------------------------------------------------------------------------
        // Part management
        // -----------------------------------------------------------------------------------------

        private void EnsureParts(TierConfig cfg)
        {
            partHandle    = GetOrMakePart("_Handle");
            partHead      = GetOrMakePart("_Head");
            partHub       = GetOrMakePart("_Hub");
            partCollar    = GetOrMakePart("_Collar");
            partPommel    = GetOrMakePart("_Pommel");
            partTipAnchor = GetOrMakePart("_TipAnchor");
            SetupRenderer(partHandle, matHandle);
            SetupRenderer(partHead,   matHead);
            SetupRenderer(partHub,    matCollar);
            SetupRenderer(partCollar, matCollar);
            SetupRenderer(partPommel, matCollar);
            // TipAnchor is a transform-only node (no renderer, no collider).
            if (partTipAnchor.TryGetComponent<MeshRenderer>(out var tr)) Destroy(tr);
            if (partTipAnchor.TryGetComponent<MeshFilter>(out var tf))   Destroy(tf);
        }

        private Transform GetOrMakePart(string partName)
        {
            var t = transform.Find(partName);
            if (t != null) return t;
            var go = new GameObject(partName);
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        private static void SetupRenderer(Transform t, Material mat)
        {
            if (!t.TryGetComponent<MeshFilter>(out _))  t.gameObject.AddComponent<MeshFilter>();
            if (!t.TryGetComponent<MeshRenderer>(out var mr))
                mr = t.gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows    = false;
        }

        // -----------------------------------------------------------------------------------------
        // Handle — bezier-curved cylinder with ergonomic mid-grip bulge
        // -----------------------------------------------------------------------------------------

        private void BuildHandle(TierConfig cfg)
        {
            const int sides = 10, rings = 22;
            float r = cfg.handleRadius, L = cfg.handleLength, bow = cfg.handleCurve;

            var p0 = Vector3.zero;
            var p1 = new Vector3(bow, 0f, L * 0.5f);
            var p2 = new Vector3(0f,  0f, L);

            var verts = new List<Vector3>();
            var tris  = new List<int>();
            var uvs   = new List<Vector2>();
            var norms = new List<Vector3>();

            int prevRing = -1;
            for (int seg = 0; seg <= rings; seg++)
            {
                float t = seg / (float)rings;
                var pos = QuadBez(p0, p1, p2, t);
                var tan = QuadBezTan(p0, p1, p2, t).normalized;
                var right = Vector3.Cross(tan, Vector3.up);
                if (right.sqrMagnitude < 0.0001f) right = Vector3.Cross(tan, Vector3.forward);
                right.Normalize();
                var up = Vector3.Cross(right, tan).normalized;

                // mid-grip bulge: smooth bell centered at t=0.45, width 0.3
                float grip = Mathf.Exp(-Mathf.Pow((t - 0.45f) / 0.22f, 2f));
                float cr = r * (1f + grip * cfg.gripBulge);

                int thisRing = verts.Count;
                for (int s = 0; s < sides; s++)
                {
                    float angle = 2f * Mathf.PI * s / sides;
                    var   dir   = Mathf.Cos(angle) * right + Mathf.Sin(angle) * up;
                    verts.Add(pos + dir * cr);
                    uvs.Add(new Vector2((float)s / sides, t * L * 2f));
                    norms.Add(dir);
                }
                if (prevRing >= 0) StitchRings(tris, prevRing, thisRing, sides);
                prevRing = thisRing;
            }
            CapRing(verts, tris, uvs, norms, 0,        sides, true);
            CapRing(verts, tris, uvs, norms, prevRing, sides, false);

            ApplyMesh(partHandle, verts, tris, uvs, norms, "Handle");
        }

        // -----------------------------------------------------------------------------------------
        // Hub — chunky cylindrical block wrapping the handle at the head attachment
        // -----------------------------------------------------------------------------------------

        private void BuildHub(TierConfig cfg)
        {
            const int sides = 14; // bumped from 12 → 14 for a smoother chunky silhouette
            float R = cfg.hubRadius;
            float H = cfg.hubHeight;

            var verts = new List<Vector3>();
            var tris  = new List<int>();
            var uvs   = new List<Vector2>();
            var norms = new List<Vector3>();

            // Hub is a thick, reinforced, beveled central collar/socket gripping the shaft.
            // Extra bevel rings give it a chunky forged look that reads from a distance.
            // Local axis convention: X = handle length axis, so hub is a disc sliced in X-axis.
            float halfH = H * 0.5f;

            // Seven rings: deep base-bevel, back bevel, main body (with flared raised band),
            // front bevel, front taper — the raised band sells the "reinforced" silhouette.
            int ringA = AddHubRing(verts, uvs, norms, -halfH,              R * 0.82f, sides, 0.00f);
            int ringB = AddHubRing(verts, uvs, norms, -halfH * 0.80f,      R * 0.95f, sides, 0.18f);
            int ringC = AddHubRing(verts, uvs, norms, -halfH * 0.40f,      R * 1.03f, sides, 0.36f); // raised reinforcement band
            int ringD = AddHubRing(verts, uvs, norms,  0f,                 R * 1.06f, sides, 0.50f); // peak
            int ringE = AddHubRing(verts, uvs, norms,  halfH * 0.40f,      R * 1.03f, sides, 0.64f);
            int ringF = AddHubRing(verts, uvs, norms,  halfH * 0.80f,      R * 0.95f, sides, 0.82f);
            int ringG = AddHubRing(verts, uvs, norms,  halfH,              R * 0.82f, sides, 1.00f);
            StitchRings(tris, ringA, ringB, sides);
            StitchRings(tris, ringB, ringC, sides);
            StitchRings(tris, ringC, ringD, sides);
            StitchRings(tris, ringD, ringE, sides);
            StitchRings(tris, ringE, ringF, sides);
            StitchRings(tris, ringF, ringG, sides);
            // Ends are covered by the collar + spike bases — no cap needed, but add minimal end caps for safety.
            CapRingX(verts, tris, uvs, norms, ringA, sides, true,  -halfH);
            CapRingX(verts, tris, uvs, norms, ringG, sides, false,  halfH);

            // Position: hub sits centred on the head attachment end of the handle, on axis.
            partHub.localPosition = new Vector3(0f, cfg.handleRadius * 0.45f, cfg.handleLength);
            partHub.localRotation = Quaternion.identity;

            ApplyMesh(partHub, verts, tris, uvs, norms, "Hub");
        }

        private static int AddHubRing(List<Vector3> verts, List<Vector2> uvs, List<Vector3> norms,
                                      float x, float r, int sides, float v)
        {
            int ring = verts.Count;
            for (int s = 0; s < sides; s++)
            {
                float a = 2f * Mathf.PI * s / sides;
                var dir = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a));
                verts.Add(new Vector3(x, dir.y * r, dir.z * r));
                uvs.Add(new Vector2((float)s / sides, v));
                norms.Add(dir);
            }
            return ring;
        }

        private static void CapRingX(List<Vector3> verts, List<int> tris, List<Vector2> uvs,
                                     List<Vector3> norms, int ringStart, int sides, bool minusX, float x)
        {
            int ci = verts.Count;
            verts.Add(new Vector3(x, 0f, 0f));
            uvs.Add(new Vector2(0.5f, 0.5f));
            norms.Add(minusX ? Vector3.left : Vector3.right);
            for (int s = 0; s < sides; s++)
            {
                if (minusX) { tris.Add(ci); tris.Add(ringStart + (s + 1) % sides); tris.Add(ringStart + s); }
                else        { tris.Add(ci); tris.Add(ringStart + s); tris.Add(ringStart + (s + 1) % sides); }
            }
        }

        // -----------------------------------------------------------------------------------------
        // Head — chunky double-sided: front spike + back spike, both progressively tapered
        // -----------------------------------------------------------------------------------------

        private void BuildHead(TierConfig cfg)
        {
            var verts = new List<Vector3>();
            var tris  = new List<int>();
            var uvs   = new List<Vector2>();
            var norms = new List<Vector3>();

            float frontLen = cfg.headTotalLen * cfg.frontFraction;
            float backLen  = cfg.headTotalLen * (1f - cfg.frontFraction);

            // Spike shoulder starts just past the hub's outer radius.
            float shoulderX = cfg.hubRadius * 0.85f;

            // Front spike (positive X), with downward droop.
            BuildSpike(verts, tris, uvs, norms,
                       baseX:      shoulderX,
                       tipX:       shoulderX + frontLen,
                       baseR:      cfg.spikeBaseRadius,
                       midFactor:  cfg.spikeMidFactor,
                       tipFactor:  cfg.spikeTipFactor,
                       droopY:    -cfg.tipDroop,
                       sign:       1f);

            // Back spike (negative X), mirrored, slightly shorter. Sharpens the "pick" silhouette.
            BuildSpike(verts, tris, uvs, norms,
                       baseX:     -shoulderX,
                       tipX:      -(shoulderX + backLen),
                       baseR:      cfg.spikeBaseRadius * 0.95f,
                       midFactor:  cfg.spikeMidFactor,
                       tipFactor:  cfg.spikeTipFactor * 1.1f,
                       droopY:    -cfg.tipDroop * 0.65f,
                       sign:      -1f);

            // Position head: eye sits at handle's eye end, slightly above axis.
            partHead.localPosition = new Vector3(0f, cfg.handleRadius * 0.45f, cfg.handleLength);
            partHead.localRotation = Quaternion.identity;

            ApplyMesh(partHead, verts, tris, uvs, norms, "Head");

            // Record tip anchors (local to this component's transform, matching partHead local).
            FrontTipLocal = partHead.localPosition + new Vector3(shoulderX + frontLen, -cfg.tipDroop, 0f);
            BackTipLocal  = partHead.localPosition + new Vector3(-(shoulderX + backLen), -cfg.tipDroop * 0.65f, 0f);
        }

        /// <summary>
        /// Builds one super-detailed faceted tapered spike. 10-sided with alternating facet radii for a
        /// multi-faceted crystalline/razor look, multiple progressive bevel rings that step smoothly
        /// from the chunky reinforced shoulder down to the razor-sharp tip.
        /// </summary>
        private static void BuildSpike(List<Vector3> verts, List<int> tris, List<Vector2> uvs,
                                       List<Vector3> norms,
                                       float baseX, float tipX, float baseR,
                                       float midFactor, float tipFactor,
                                       float droopY, float sign)
        {
            const int sides = 10; // bumped from 8 → 10 for crisper multi-faceted silhouette

            // Base ring (chunky reinforced shoulder) — flat facets for the gripping collar/socket feel
            int baseRing = AddFacetedRing(verts, uvs, norms, baseX, baseR, 0f, 0.0f, sides, 0.00f);
            // Reinforcement ring — a subtle outward bulge just past the base for the beveled collar
            float reinfX = Mathf.Lerp(baseX, tipX, 0.05f);
            float reinfR = baseR * 1.04f; // slight outward step: the bevel reads as a reinforced band
            int reinfRing = AddFacetedRing(verts, uvs, norms, reinfX, reinfR, droopY * 0.02f, 0.25f, sides, 0.05f);
            // First bevel inward — the start of the taper into the spike proper
            float bevelX = Mathf.Lerp(baseX, tipX, 0.16f);
            float bevelR = baseR * 0.86f;
            int bevelRing = AddFacetedRing(verts, uvs, norms, bevelX, bevelR, droopY * 0.08f, 0.88f, sides, 0.16f);
            // Early-mid (shoulder-to-shaft transition)
            float earlyX = Mathf.Lerp(baseX, tipX, 0.32f);
            float earlyR = baseR * Mathf.Lerp(0.86f, midFactor, 0.5f);
            int earlyRing = AddFacetedRing(verts, uvs, norms, earlyX, earlyR, droopY * 0.18f, 0.85f, sides, 0.32f);
            // Mid ring
            float midX = Mathf.Lerp(baseX, tipX, 0.52f);
            float midR  = baseR * midFactor;
            int midRing  = AddFacetedRing(verts, uvs, norms, midX, midR, droopY * 0.34f, 0.80f, sides, 0.52f);
            // Late taper — the razor beginnings
            float lateX = Mathf.Lerp(baseX, tipX, 0.78f);
            float lateR = baseR * Mathf.Lerp(midFactor, tipFactor, 0.60f);
            int lateRing = AddFacetedRing(verts, uvs, norms, lateX, lateR, droopY * 0.66f, 0.68f, sides, 0.78f);
            // Near-tip razor ring: strong facet alternation for a razor/prismatic edge
            float nearX = Mathf.Lerp(baseX, tipX, 0.93f);
            float nearR = baseR * tipFactor;
            int nearRing = AddFacetedRing(verts, uvs, norms, nearX, nearR, droopY * 0.88f, 0.42f, sides, 0.93f);

            StitchRings(tris, baseRing,  reinfRing, sides);
            StitchRings(tris, reinfRing, bevelRing, sides);
            StitchRings(tris, bevelRing, earlyRing, sides);
            StitchRings(tris, earlyRing, midRing,   sides);
            StitchRings(tris, midRing,   lateRing,  sides);
            StitchRings(tris, lateRing,  nearRing,  sides);

            // Tip vertex (slight downward droop) — the razor-sharp spiky point itself.
            int tipIdx = verts.Count;
            verts.Add(new Vector3(tipX, droopY, 0f));
            uvs.Add(new Vector2(0.5f, 1f));
            norms.Add(new Vector3(sign, 0f, 0f));
            for (int s = 0; s < sides; s++)
            {
                tris.Add(nearRing + s);
                tris.Add(tipIdx);
                tris.Add(nearRing + (s + 1) % sides);
            }

            // Base cap is hidden by the hub, so no cap is written.
        }

        private static int AddFacetedRing(List<Vector3> verts, List<Vector2> uvs, List<Vector3> norms,
                                          float x, float r, float yOff, float facetEvenMul, int sides, float v)
        {
            int ring = verts.Count;
            for (int s = 0; s < sides; s++)
            {
                float a = 2f * Mathf.PI * s / sides;
                // Alternate radius on even/odd slots for a crystalline faceted look.
                float rr = r * (s % 2 == 0 ? 1f : Mathf.Lerp(0.60f, 1f, facetEvenMul));
                var pos = new Vector3(x, Mathf.Sin(a) * rr + yOff, Mathf.Cos(a) * rr);
                verts.Add(pos);
                uvs.Add(new Vector2((float)s / sides, v));
                // Normal has outward radial component + slight X-forward bias to catch highlights on taper.
                var n = new Vector3(0.2f, Mathf.Sin(a), Mathf.Cos(a)).normalized;
                norms.Add(n);
            }
            return ring;
        }

        // -----------------------------------------------------------------------------------------
        // Collar — thick torus eye-socket ring
        // -----------------------------------------------------------------------------------------

        private void BuildCollar(TierConfig cfg)
        {
            const int torusSides = 18, tubeSides = 12;
            float R = cfg.collarRadius, r = cfg.collarTube;

            var verts = new List<Vector3>();
            var tris  = new List<int>();
            var uvs   = new List<Vector2>();
            var norms = new List<Vector3>();

            for (int t = 0; t < torusSides; t++)
            {
                float phi = 2f * Mathf.PI * t / torusSides;
                for (int s = 0; s < tubeSides; s++)
                {
                    float theta = 2f * Mathf.PI * s / tubeSides;
                    float x = (R + r * Mathf.Cos(theta)) * Mathf.Cos(phi);
                    float y = (R + r * Mathf.Cos(theta)) * Mathf.Sin(phi);
                    float z = r * Mathf.Sin(theta);
                    verts.Add(new Vector3(x, y, z));
                    uvs.Add(new Vector2((float)t / torusSides, (float)s / tubeSides));
                    norms.Add(new Vector3(Mathf.Cos(theta) * Mathf.Cos(phi),
                                          Mathf.Cos(theta) * Mathf.Sin(phi),
                                          Mathf.Sin(theta)));
                }
            }
            for (int t = 0; t < torusSides; t++)
            {
                int tn = (t + 1) % torusSides;
                for (int s = 0; s < tubeSides; s++)
                {
                    int sn = (s + 1) % tubeSides;
                    int a = t  * tubeSides + s,  b = t  * tubeSides + sn;
                    int c = tn * tubeSides + s,  d = tn * tubeSides + sn;
                    tris.Add(a); tris.Add(b); tris.Add(d);
                    tris.Add(a); tris.Add(d); tris.Add(c);
                }
            }

            partCollar.localPosition  = new Vector3(0f, cfg.handleRadius * 0.4f, cfg.handleLength);
            partCollar.localEulerAngles = new Vector3(90f, 0f, 0f);

            ApplyMesh(partCollar, verts, tris, uvs, norms, "Collar");
        }

        // -----------------------------------------------------------------------------------------
        // Pommel — rounded dome butt-cap
        // -----------------------------------------------------------------------------------------

        private void BuildPommel(TierConfig cfg)
        {
            const int sides = 10, rings = 5;
            float r = cfg.handleRadius * 1.55f;

            var verts = new List<Vector3>();
            var tris  = new List<int>();
            var uvs   = new List<Vector2>();
            var norms = new List<Vector3>();

            int tipIdx = 0;
            verts.Add(new Vector3(0f, -r, 0f));
            uvs.Add(new Vector2(0.5f, 0f));
            norms.Add(Vector3.down);

            int prevRing = -1;
            for (int ring = 1; ring <= rings; ring++)
            {
                float phi  = Mathf.PI * 0.5f * ring / rings;
                float y    = -r * Mathf.Cos(phi);
                float rr   = r * Mathf.Sin(phi);
                int thisRing = verts.Count;
                for (int s = 0; s < sides; s++)
                {
                    float a  = 2f * Mathf.PI * s / sides;
                    var   n  = new Vector3(Mathf.Cos(a) * Mathf.Sin(phi), -Mathf.Cos(phi), Mathf.Sin(a) * Mathf.Sin(phi));
                    verts.Add(new Vector3(Mathf.Cos(a) * rr, y, Mathf.Sin(a) * rr));
                    uvs.Add(new Vector2((float)s / sides, (float)ring / rings));
                    norms.Add(n);
                }
                if (ring == 1)
                {
                    for (int s = 0; s < sides; s++)
                    {
                        tris.Add(0);
                        tris.Add(thisRing + s);
                        tris.Add(thisRing + (s + 1) % sides);
                    }
                }
                else
                {
                    StitchRings(tris, prevRing, thisRing, sides);
                }
                prevRing = thisRing;
            }

            partPommel.localPosition = Vector3.zero;
            partPommel.localRotation = Quaternion.identity;

            ApplyMesh(partPommel, verts, tris, uvs, norms, "Pommel");
        }

        // -----------------------------------------------------------------------------------------
        // Grip tape — raised leather strips spiraling around grip zone
        // -----------------------------------------------------------------------------------------

        private void RebuildGripTape(TierConfig cfg)
        {
            foreach (var s in partGripStrips) if (s != null) DestroyImmediate(s.gameObject);
            partGripStrips.Clear();

            int turns = cfg.gripTurns;
            if (turns <= 0) return;

            float L    = cfg.handleLength;
            float r    = cfg.handleRadius;
            float gS   = L * 0.20f, gE = L * 0.72f, gLen = gE - gS;
            float bow  = cfg.handleCurve;
            var   p0   = Vector3.zero;
            var   p1   = new Vector3(bow, 0f, L * 0.5f);
            var   p2   = new Vector3(0f,  0f, L);

            int   total = turns * 2;
            float sw    = (gLen / total) * 0.60f;
            float thick = r * 0.11f;                // raised slightly more for Gorilla hand tactile feel
            const int stripSides = 6, segs = 4;

            for (int i = 0; i < total; i++)
            {
                float t0 = (gS + (float)i / total * gLen) / L;
                float t1 = t0 + (sw / L);

                var go = new GameObject("_Grip" + i);
                go.transform.SetParent(transform, false);
                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = matGrip;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows    = false;
                partGripStrips.Add(go.transform);

                var verts = new List<Vector3>();
                var ttrss = new List<int>();
                var uuvs  = new List<Vector2>();
                var nnorms= new List<Vector3>();

                int prevRing = -1;
                for (int seg = 0; seg <= segs; seg++)
                {
                    float t = Mathf.Lerp(t0, t1, seg / (float)segs);
                    var pos = QuadBez(p0, p1, p2, t);
                    var tan = QuadBezTan(p0, p1, p2, t).normalized;
                    var ri  = Vector3.Cross(tan, Vector3.up).normalized;
                    if (ri.sqrMagnitude < 0.0001f) ri = Vector3.Cross(tan, Vector3.forward).normalized;
                    var up  = Vector3.Cross(ri, tan).normalized;
                    // Match the bulged grip-zone radius: same bell curve as BuildHandle.
                    float grip = Mathf.Exp(-Mathf.Pow((t - 0.45f) / 0.22f, 2f));
                    float cr = r * (1f + grip * cfg.gripBulge) + thick;

                    int ring = verts.Count;
                    for (int s = 0; s < stripSides; s++)
                    {
                        float a   = 2f * Mathf.PI * s / stripSides;
                        var   dir = Mathf.Cos(a) * ri + Mathf.Sin(a) * up;
                        verts.Add(pos + dir * cr);
                        uuvs.Add(new Vector2((float)s / stripSides, t * 10f));
                        nnorms.Add(dir);
                    }
                    if (prevRing >= 0) StitchRings(ttrss, prevRing, ring, stripSides);
                    prevRing = ring;
                }

                var mesh = new Mesh { name = "GripStrip" + i };
                mesh.SetVertices(verts);
                mesh.SetTriangles(ttrss, 0);
                mesh.SetUVs(0, uuvs);
                mesh.SetNormals(nnorms);
                mesh.RecalculateBounds();
                mf.sharedMesh = mesh;
            }
        }

        // -----------------------------------------------------------------------------------------
        // Rivets — small dome rivets around the collar
        // -----------------------------------------------------------------------------------------

        private void RebuildRivets(TierConfig cfg)
        {
            foreach (var rv in partRivets) if (rv != null) DestroyImmediate(rv.gameObject);
            partRivets.Clear();

            int count = cfg.rivetCount;
            if (count <= 0) return;

            float collarZ = cfg.handleLength;
            float collarR = cfg.collarRadius;
            float yOff    = cfg.handleRadius * 0.4f;

            var rivetMesh = BuildRivetMesh(cfg.collarTube * 0.60f);

            for (int i = 0; i < count; i++)
            {
                float angle = 2f * Mathf.PI * i / count;
                var pos = new Vector3(Mathf.Cos(angle) * collarR, Mathf.Sin(angle) * collarR + yOff, collarZ);

                var go = new GameObject("_Rivet" + i);
                go.transform.SetParent(transform, false);
                go.transform.localPosition = pos;
                go.transform.localRotation = Quaternion.FromToRotation(Vector3.up,
                    new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f));
                partRivets.Add(go.transform);

                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mf.sharedMesh = rivetMesh;
                mr.sharedMaterial = matCollar;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows    = false;
            }
        }

        private static Mesh BuildRivetMesh(float r)
        {
            const int sides = 8, rings = 4;
            var verts = new List<Vector3>();
            var tris  = new List<int>();
            var uvs   = new List<Vector2>();
            var norms = new List<Vector3>();

            verts.Add(new Vector3(0f, r, 0f));
            uvs.Add(new Vector2(0.5f, 1f));
            norms.Add(Vector3.up);

            int prev = -1;
            for (int ring = 1; ring <= rings; ring++)
            {
                float phi  = Mathf.PI * 0.5f * ring / rings;
                float y    = r * Mathf.Cos(phi);
                float rr   = r * Mathf.Sin(phi);
                int thisRing = verts.Count;
                for (int s = 0; s < sides; s++)
                {
                    float a = 2f * Mathf.PI * s / sides;
                    norms.Add(new Vector3(Mathf.Cos(a) * Mathf.Sin(phi), Mathf.Cos(phi), Mathf.Sin(a) * Mathf.Sin(phi)));
                    verts.Add(new Vector3(Mathf.Cos(a) * rr, y, Mathf.Sin(a) * rr));
                    uvs.Add(new Vector2((float)s / sides, (float)ring / rings));
                }
                if (ring == 1)
                    for (int s = 0; s < sides; s++) { tris.Add(0); tris.Add(thisRing + s); tris.Add(thisRing + (s + 1) % sides); }
                else
                    StitchRings(tris, prev, thisRing, sides);
                prev = thisRing;
            }
            var m = new Mesh { name = "RivetDome" };
            m.SetVertices(verts); m.SetTriangles(tris, 0); m.SetUVs(0, uvs); m.SetNormals(norms);
            m.RecalculateBounds();
            return m;
        }

        // -----------------------------------------------------------------------------------------
        // Tip anchor + mining-collider auto-alignment
        // -----------------------------------------------------------------------------------------

        private void UpdateTipAnchor(TierConfig cfg)
        {
            if (partTipAnchor == null) return;
            partTipAnchor.localPosition = FrontTipLocal;
            partTipAnchor.localRotation = Quaternion.identity;
        }

        /// <summary>
        /// Keep the PickaxeMiner's trigger collider snapped to the new front-tip position so hits
        /// read accurately against the newly tapered spike. We only move the local-space OFFSET —
        /// the GameObject's own transform position/rotation (used by other systems like VFX) is
        /// left unchanged.
        /// </summary>
        private void AlignMinerCollider(TierConfig cfg)
        {
            // Find the PickaxeMiner in parents or children (it's typically on a sibling child).
            var miner = GetComponentInParent<PickaxeMiner>() ?? GetComponentInChildren<PickaxeMiner>(true);
            if (miner == null) return;

            // The tip's position in the pickaxe root's local space:
            Vector3 tipRootLocal = FrontTipLocal;

            // Convert to the miner-collider transform's local space.
            Vector3 tipWorld      = transform.TransformPoint(tipRootLocal);
            Vector3 tipMinerLocal = miner.transform.InverseTransformPoint(tipWorld);

            if (miner.TryGetComponent<BoxCollider>(out var box))
            {
                box.isTrigger = true;
                // Keep its size, just re-centre it onto the new tip.
                box.center = tipMinerLocal;
            }
            else if (miner.TryGetComponent<SphereCollider>(out var sphere))
            {
                sphere.isTrigger = true;
                sphere.center = tipMinerLocal;
                // Set radius to about a third of the spike's base radius for a crisp tip hit.
                if (sphere.radius < 0.001f) sphere.radius = cfg.spikeBaseRadius * 0.35f;
            }
            else if (miner.TryGetComponent<CapsuleCollider>(out var capsule))
            {
                capsule.isTrigger = true;
                capsule.center = tipMinerLocal;
            }
        }

        // -----------------------------------------------------------------------------------------
        // Mesh helpers
        // -----------------------------------------------------------------------------------------

        private static void StitchRings(List<int> tris, int r1, int r2, int sides)
        {
            for (int s = 0; s < sides; s++)
            {
                int a = r1 + s, b = r1 + (s + 1) % sides;
                int c = r2 + s, d = r2 + (s + 1) % sides;
                tris.Add(a); tris.Add(c); tris.Add(d);
                tris.Add(a); tris.Add(d); tris.Add(b);
            }
        }

        private static void CapRing(List<Vector3> verts, List<int> tris, List<Vector2> uvs,
                                    List<Vector3> norms, int ringStart, int sides, bool flip)
        {
            var center = Vector3.zero;
            for (int s = 0; s < sides; s++) center += verts[ringStart + s];
            center /= sides;
            int ci = verts.Count;
            var n = flip ? Vector3.back : Vector3.forward;
            verts.Add(center); uvs.Add(new Vector2(0.5f, 0.5f)); norms.Add(n);
            for (int s = 0; s < sides; s++)
            {
                if (flip) { tris.Add(ci); tris.Add(ringStart + (s + 1) % sides); tris.Add(ringStart + s); }
                else      { tris.Add(ci); tris.Add(ringStart + s); tris.Add(ringStart + (s + 1) % sides); }
            }
        }

        private static void ApplyMesh(Transform t, List<Vector3> verts, List<int> tris,
                                      List<Vector2> uvs, List<Vector3> norms, string meshName)
        {
            var mf = t.GetComponent<MeshFilter>();
            if (mf == null) return;
            var mesh = mf.sharedMesh != null ? mf.sharedMesh : new Mesh();
            mesh.name = meshName;
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.SetUVs(0, uvs);
            if (norms.Count == verts.Count) mesh.SetNormals(norms);
            else                            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mf.sharedMesh = mesh;
        }

        // -----------------------------------------------------------------------------------------
        // Math helpers
        // -----------------------------------------------------------------------------------------

        private static Vector3 QuadBez(Vector3 p0, Vector3 p1, Vector3 p2, float t)
        {
            float u = 1f - t;
            return u * u * p0 + 2f * u * t * p1 + t * t * p2;
        }

        private static Vector3 QuadBezTan(Vector3 p0, Vector3 p1, Vector3 p2, float t)
            => 2f * (1f - t) * (p1 - p0) + 2f * t * (p2 - p1);

        // Returns smooth 0→1 ramp from [start] to [start+width].
        private static float SmoothRange(float t, float start, float width)
            => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - start) / Mathf.Max(0.0001f, width)));
    }
}
