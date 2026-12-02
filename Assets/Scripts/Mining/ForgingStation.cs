namespace GarMonkz.Mining
{
    using System;
    using System.Collections.Generic;
    using System.Text;
    using GarMonkz.Shop;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// A single recipe for the <see cref="ForgingStation"/>: how many of which raw ores must be melted in the
    /// crucible and what to dispense after the three anvil strikes.
    /// </summary>
    [Serializable]
    public class ForgingRecipe
    {
        /// <summary>Public-facing name shown on the anvil hologram (e.g. "Prismatic Pickaxe", "Ruby Headlamp Lv 2").</summary>
        public string displayName = "Forged Item";
        /// <summary>Human-readable flavour line under the title.</summary>
        public string description = "Melt the ores. Strike 3 times.";
        /// <summary>Raw ore types that must be dropped into the crucible, with counts.</summary>
        public ChunkType[] oreTypes = new[] { ChunkType.Ore };
        public int[] oreCounts = new[] { 3 };
        /// <summary>Hex colour of the hot-blank glow (hex string "#RRGGBB" or "#RRGGBBAA").</summary>
        public Color blankColor = new Color(1f, 0.55f, 0.18f);
        /// <summary>Invoked once the player has struck the blank <see cref="ForgingStation.StrikesRequired"/> times.</summary>
        public Action OnComplete;
        /// <summary>Invoked if the player cancels the recipe before finishing.</summary>
        public Action OnCancel;

        public int TotalOreCount
        {
            get { int n = 0; foreach (var c in oreCounts) n += c; return n; }
        }

        /// <summary>True once every required ore slot has been filled.</summary>
        public bool IsComplete(int[] currentCounts)
        {
            if (currentCounts == null || currentCounts.Length != oreCounts.Length) return false;
            for (int i = 0; i < oreCounts.Length; i++)
                if (currentCounts[i] < oreCounts[i]) return false;
            return true;
        }
    }

    /// <summary>
    /// Physical Smelting Crucible &amp; Anvil Forging Mini-Game beside the in-mine shop counter. Replaces the
    /// instant-click crafting flow for ore-forged pickaxes, material headlamps, and the Ore-Forged Kraken Key:
    ///   1. Shop panel selects a recipe and hands it off via <see cref="BeginRecipe"/>.
    ///   2. Player drops/tosses the required raw ore chunks into the glowing crucible (the trigger consumes them).
    ///   3. When every slot is filled the crucible flares and a glowing hot blank materialises on the anvil.
    ///   4. Player strikes the hot blank 3 times with their held pickaxe (sparks + clang + haptics on each hit).
    ///   5. The station invokes the recipe's OnComplete callback (the shop then dispenses the finished item).
    ///
    /// Attach this to the station's root; it procedurally assembles crucible, anvil, hologram, and child triggers at
    /// Awake so the station can be dropped in-scene without authored meshes.
    /// </summary>
    public class ForgingStation : MonoBehaviour
    {
        public const int StrikesRequired = 3;

        public static ForgingStation Instance { get; private set; }

        [Header("Dimensions")]
        [SerializeField] private float crucibleRadius = 0.55f;
        [SerializeField] private float anvilLength = 1.2f;
        [SerializeField] private float anvilHeight = 0.9f;

        [Header("Colors")]
        [SerializeField] private Color stone  = new Color(0.22f, 0.22f, 0.24f);
        [SerializeField] private Color metal  = new Color(0.34f, 0.32f, 0.34f);
        [SerializeField] private Color molten = new Color(1f, 0.5f, 0.12f);
        [SerializeField] private Color holoColor = new Color(0.35f, 0.9f, 1f);

        [Header("Timing")]
        [Tooltip("Seconds between the crucible filling up and the hot blank appearing on the anvil.")]
        [SerializeField] private float meltDelay = 1.4f;
        [Tooltip("Strike cooldown so a single pickaxe swing doesn't register twice.")]
        [SerializeField] private float strikeCooldown = 0.3f;

        // --- runtime ---
        private ForgingRecipe recipe;
        private int[] oreProgress;     // chunks dropped so far per required slot
        private int strikesLanded;
        private float nextStrikeTime;
        private State state;
        private Transform crucibleVisual;
        private Transform anvilVisual;
        private Transform anvilBlank;
        private Transform holoRoot;
        private TMP_Text holoTitle;
        private TMP_Text holoDetails;
        private TMP_Text holoStatus;
        private Light moltenLight;
        private Renderer crucibleGlow;
        private readonly List<Renderer> blankRenderers = new List<Renderer>();
        private MaterialPropertyBlock block;
        private ForgingCrucible crucible;
        private ForgingAnvil anvil;

        public State CurrentState => state;
        public ForgingRecipe ActiveRecipe => recipe;
        public int StrikesLanded => strikesLanded;
        public bool IsBusy => state != State.Idle;

        public enum State { Idle, AwaitingOres, Melting, HotBlank, Done }

        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        // -------------------------------------------------------------------- lifecycle
        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            block = new MaterialPropertyBlock();
            BuildStation();
            UpdateHologram();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            PulseVisuals();
        }

        // -------------------------------------------------------------------- public API
        /// <summary>Start a forging recipe. Returns false if a recipe is already running.</summary>
        public bool BeginRecipe(ForgingRecipe r)
        {
            if (r == null || r.oreTypes == null || r.oreCounts == null || r.oreTypes.Length != r.oreCounts.Length) return false;
            if (state != State.Idle) return false;
            recipe = r;
            oreProgress = new int[r.oreTypes.Length];
            strikesLanded = 0;
            state = State.AwaitingOres;
            SetBlankVisible(false);
            MiningFeedback.Play(MiningSound.Chime, transform.position, 0.6f, 1.3f);
            UpdateHologram();
            return true;
        }

        /// <summary>Cancels any in-progress recipe and resets the station to Idle.</summary>
        public void Cancel()
        {
            if (recipe != null) recipe.OnCancel?.Invoke();
            recipe = null;
            oreProgress = null;
            strikesLanded = 0;
            state = State.Idle;
            SetBlankVisible(false);
            UpdateHologram();
        }

        /// <summary>Called by <see cref="ForgingCrucible"/> when a chunk lands in the molten bowl.</summary>
        public bool AcceptCrucibleChunk(OreChunk chunk)
        {
            if (chunk == null || chunk.IsConsumed) return false;
            if (state != State.AwaitingOres || recipe == null) return false;

            // Match against a required slot that still has room.
            int idx = -1;
            for (int i = 0; i < recipe.oreTypes.Length; i++)
            {
                if (recipe.oreTypes[i] != ChunkInfo.Raw(chunk.Type)) continue;
                if (oreProgress[i] >= recipe.oreCounts[i]) continue;
                idx = i;
                break;
            }
            if (idx < 0) return false; // wrong ore type (or already full for that slot)

            oreProgress[idx]++;
            chunk.Consume();
            MiningFeedback.Play(MiningSound.Sizzle, crucibleVisual.position, 0.8f);
            MiningFeedback.HapticBoth(0.35f, 0.08f);
            CaveGlowFX.Burst(crucibleVisual.position + Vector3.up * 0.1f, molten, 14, 1.4f);
            UpdateHologram();

            if (recipe.IsComplete(oreProgress))
            {
                state = State.Melting;
                MiningFeedback.Play(MiningSound.Furnace, crucibleVisual.position, 1f);
                Invoke(nameof(SpawnBlank), meltDelay);
            }
            return true;
        }

        private void SpawnBlank()
        {
            if (state != State.Melting || recipe == null) return;
            state = State.HotBlank;
            SetBlankVisible(true);
            PaintBlank(recipe.blankColor);
            MiningFeedback.Play(MiningSound.Chime, anvilVisual.position, 0.9f, 1.4f);
            MiningFeedback.HapticBoth(0.5f, 0.12f);
            UpdateHologram();
        }

        /// <summary>Called by <see cref="ForgingAnvil"/> when a pickaxe swing lands on the hot blank.</summary>
        public bool AcceptAnvilStrike(int pickaxeTier, Vector3 hitPoint)
        {
            if (state != State.HotBlank || recipe == null) return false;
            if (Time.time < nextStrikeTime) return false;
            nextStrikeTime = Time.time + strikeCooldown;

            strikesLanded++;
            MiningFeedback.Play(MiningSound.Hit, hitPoint, 0.9f, 0.85f + 0.15f * strikesLanded);
            MiningFeedback.Play(MiningSound.Shatter, hitPoint, 0.35f, 1.6f);
            MiningFeedback.HapticBoth(0.95f, 0.14f);
            if (PickaxeImpactVFX.Instance != null)
                PickaxeImpactVFX.EmitAt(hitPoint, PickaxeImpactVFX.Surface.Ore, recipe.blankColor, 22);
            else
                CaveGlowFX.Sparks(hitPoint, recipe.blankColor, 22);

            // Shape transformation: squash the blank progressively taller and thinner on each strike.
            if (anvilBlank != null)
            {
                var s = anvilBlank.localScale;
                float k = Mathf.Clamp01(strikesLanded / (float)StrikesRequired);
                anvilBlank.localScale = Vector3.Lerp(new Vector3(0.22f, 0.22f, 0.22f),
                                                    new Vector3(0.32f, 0.08f, 0.32f), k);
                PaintBlank(Color.Lerp(recipe.blankColor, Color.white, k * 0.4f));
            }

            UpdateHologram();

            if (strikesLanded >= StrikesRequired) FinishForge();
            return true;
        }

        private void FinishForge()
        {
            state = State.Done;
            MiningFeedback.Play(MiningSound.Upgrade, anvilVisual.position, 1f);
            MiningFeedback.Play(MiningSound.Chime, anvilVisual.position, 0.9f, 1.6f);
            MiningFeedback.HapticBoth(1f, 0.2f);
            CaveGlowFX.Burst(anvilVisual.position + Vector3.up * 0.5f, recipe.blankColor, 32, 2.5f);
            FloatingPopup.Show("<color=#FFD700>" + recipe.displayName + " forged!</color>",
                anvilVisual.position + Vector3.up * 0.8f, new Color(1f, 0.85f, 0.3f), 0.08f, 2.5f);

            var done = recipe.OnComplete;
            recipe = null;
            oreProgress = null;
            SetBlankVisible(false);
            done?.Invoke();
            state = State.Idle;
            UpdateHologram();
        }

        // -------------------------------------------------------------------- holo display
        private void UpdateHologram()
        {
            if (holoTitle == null) return;
            if (state == State.Idle || recipe == null)
            {
                holoTitle.text = "<color=#7FDBFF>CRUCIBLE + ANVIL</color>";
                holoDetails.text = "Select an item at the Tech Shop to begin forging.";
                holoStatus.text = "";
                return;
            }
            holoTitle.text = "<color=#FFE07A>" + recipe.displayName + "</color>";

            var sb = new StringBuilder();
            sb.Append("<size=85%>").Append(recipe.description).Append("</size>\n<size=75%>");
            for (int i = 0; i < recipe.oreTypes.Length; i++)
            {
                int got = oreProgress != null && i < oreProgress.Length ? oreProgress[i] : 0;
                int need = recipe.oreCounts[i];
                bool done = got >= need;
                sb.Append(done ? "<color=#7CFC00>✓ " : "<color=#FF8A7A>✗ ");
                sb.Append(ChunkInfo.DisplayName(recipe.oreTypes[i]));
                sb.Append("  ").Append(got).Append(" / ").Append(need);
                sb.Append("</color>");
                if (i < recipe.oreTypes.Length - 1) sb.Append("     ");
            }
            sb.Append("</size>");
            holoDetails.text = sb.ToString();

            switch (state)
            {
                case State.AwaitingOres:
                    holoStatus.text = "<color=#7FDBFF>Drop the required ores into the crucible.</color>"; break;
                case State.Melting:
                    holoStatus.text = "<color=#FFD36A>Melting ores... stand back.</color>"; break;
                case State.HotBlank:
                    holoStatus.text = "<color=#FF9A4D>Strike the hot blank " + (StrikesRequired - strikesLanded) + " more time" +
                                      (StrikesRequired - strikesLanded == 1 ? "" : "s") + " with your pickaxe!</color>"; break;
                case State.Done:
                    holoStatus.text = "<color=#7CFC00>Forged!</color>"; break;
                default:
                    holoStatus.text = ""; break;
            }
        }

        private void PulseVisuals()
        {
            if (crucibleGlow != null)
            {
                crucibleGlow.GetPropertyBlock(block);
                float t = state == State.AwaitingOres ? 0.7f : state == State.Melting ? 1.8f : 1.1f;
                var c = molten * (t + 0.35f * Mathf.Sin(Time.time * 4.5f));
                block.SetColor(EmissionId, c);
                crucibleGlow.SetPropertyBlock(block);
            }
            if (moltenLight != null)
            {
                moltenLight.intensity = state == State.Melting ? 3.2f + 0.8f * Mathf.Sin(Time.time * 6f)
                    : state == State.HotBlank ? 2.2f : 1.4f;
            }
            if (state == State.HotBlank && blankRenderers.Count > 0 && recipe != null)
            {
                float k = 1f + 0.4f * Mathf.Sin(Time.time * 5f);
                foreach (var r in blankRenderers)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(block);
                    block.SetColor(EmissionId, recipe.blankColor * (2f * k));
                    r.SetPropertyBlock(block);
                }
            }
        }

        private void PaintBlank(Color c)
        {
            foreach (var r in blankRenderers)
            {
                if (r == null || r.sharedMaterial == null) continue;
                r.sharedMaterial.color = c;
                if (r.sharedMaterial.HasProperty(BaseColorId)) r.sharedMaterial.SetColor(BaseColorId, c);
                if (r.sharedMaterial.HasProperty(EmissionId)) r.sharedMaterial.SetColor(EmissionId, c * 2.2f);
                r.sharedMaterial.EnableKeyword("_EMISSION");
            }
        }

        private void SetBlankVisible(bool visible)
        {
            if (anvilBlank != null) anvilBlank.gameObject.SetActive(visible);
        }

        // -------------------------------------------------------------------- construction
        private void BuildStation()
        {
            // Crucible: fat stone bowl with a glowing molten interior at head height, slightly off to the player's left.
            crucibleVisual = new GameObject("Crucible").transform;
            crucibleVisual.SetParent(transform, false);
            crucibleVisual.localPosition = new Vector3(-0.7f, 0.9f, 0f);

            // Base pillar
            MakePrimitive(PrimitiveType.Cylinder, "CruciblePillar", crucibleVisual,
                new Vector3(0f, -0.9f, 0f), Quaternion.identity,
                new Vector3(0.6f, 0.9f, 0.6f), stone * 0.8f);
            // Rim (torus approximation — a wide short cylinder minus an inner one, simulated with just two discs here).
            MakePrimitive(PrimitiveType.Cylinder, "CrucibleOuter", crucibleVisual,
                Vector3.zero, Quaternion.identity,
                new Vector3(crucibleRadius * 2f, 0.3f, crucibleRadius * 2f), stone);
            // Inner molten pool
            var pool = MakePrimitive(PrimitiveType.Cylinder, "MoltenPool", crucibleVisual,
                new Vector3(0f, 0.12f, 0f), Quaternion.identity,
                new Vector3(crucibleRadius * 1.5f, 0.12f, crucibleRadius * 1.5f), molten);
            MakeEmissive(pool, molten, 2.2f);
            crucibleGlow = pool.GetComponent<Renderer>();
            // Molten light
            var lightGo = new GameObject("MoltenLight");
            lightGo.transform.SetParent(crucibleVisual, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.4f, 0f);
            moltenLight = lightGo.AddComponent<Light>();
            moltenLight.type = LightType.Point;
            moltenLight.color = molten;
            moltenLight.range = 4.5f;
            moltenLight.intensity = 1.6f;

            // Crucible trigger — chunks landing inside call back into the station.
            var crucibleTriggerGo = new GameObject("CrucibleTrigger");
            crucibleTriggerGo.transform.SetParent(crucibleVisual, false);
            crucibleTriggerGo.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            var crucibleCol = crucibleTriggerGo.AddComponent<SphereCollider>();
            crucibleCol.isTrigger = true;
            crucibleCol.radius = crucibleRadius * 0.9f;
            crucible = crucibleTriggerGo.AddComponent<ForgingCrucible>();
            crucible.station = this;

            // Anvil
            anvilVisual = new GameObject("Anvil").transform;
            anvilVisual.SetParent(transform, false);
            anvilVisual.localPosition = new Vector3(0.7f, anvilHeight * 0.5f, 0f);

            // Anvil body: a stylized hourglass base + wide top.
            MakePrimitive(PrimitiveType.Cube, "AnvilBase", anvilVisual,
                new Vector3(0f, -0.35f, 0f), Quaternion.identity,
                new Vector3(0.65f, 0.3f, 0.5f), stone * 0.9f);
            MakePrimitive(PrimitiveType.Cube, "AnvilNeck", anvilVisual,
                new Vector3(0f, -0.1f, 0f), Quaternion.identity,
                new Vector3(0.4f, 0.3f, 0.35f), metal);
            var top = MakePrimitive(PrimitiveType.Cube, "AnvilTop", anvilVisual,
                new Vector3(0f, 0.2f, 0f), Quaternion.identity,
                new Vector3(anvilLength, 0.2f, 0.5f), metal, keepCollider: true);
            // Anvil horn (pointed end)
            MakePrimitive(PrimitiveType.Cube, "AnvilHorn", top.transform,
                new Vector3(0.65f, 0f, 0f), Quaternion.AngleAxis(0f, Vector3.up),
                new Vector3(0.6f, 0.9f, 0.5f), metal);

            // Strike zone — the forgeable top-plate collider (keeps its box), tagged so PickaxeMiner hits route here.
            anvil = top.AddComponent<ForgingAnvil>();
            anvil.station = this;

            // Hot blank sits on top of the anvil face.
            anvilBlank = new GameObject("HotBlank").transform;
            anvilBlank.SetParent(anvilVisual, false);
            anvilBlank.localPosition = new Vector3(-0.15f, 0.35f, 0f);
            anvilBlank.localScale = new Vector3(0.22f, 0.22f, 0.22f);
            var blank = MakePrimitive(PrimitiveType.Cube, "BlankMesh", anvilBlank,
                Vector3.zero, Quaternion.identity, Vector3.one, molten);
            MakeEmissive(blank, molten, 2.4f);
            blankRenderers.Add(blank.GetComponent<Renderer>());
            // Sparks halo
            var halo = MakePrimitive(PrimitiveType.Sphere, "BlankHalo", anvilBlank,
                Vector3.zero, Quaternion.identity, new Vector3(1.4f, 0.3f, 1.4f), new Color(molten.r, molten.g, molten.b, 0.4f));
            MakeEmissive(halo, molten, 1.6f);
            blankRenderers.Add(halo.GetComponent<Renderer>());
            anvilBlank.gameObject.SetActive(false);

            // Hologram above the anvil
            holoRoot = new GameObject("Hologram").transform;
            holoRoot.SetParent(transform, false);
            holoRoot.localPosition = new Vector3(0f, anvilHeight + 1.1f, -0.1f);

            var titleGo = new GameObject("Title");
            titleGo.transform.SetParent(holoRoot, false);
            holoTitle = titleGo.AddComponent<TextMeshPro>();
            holoTitle.fontSize = 1.1f;
            holoTitle.alignment = TextAlignmentOptions.Center;
            holoTitle.fontStyle = FontStyles.Bold;
            holoTitle.color = holoColor;
            holoTitle.textWrappingMode = TextWrappingModes.NoWrap;

            var detailsGo = new GameObject("Details");
            detailsGo.transform.SetParent(holoRoot, false);
            detailsGo.transform.localPosition = new Vector3(0f, -0.2f, 0f);
            holoDetails = detailsGo.AddComponent<TextMeshPro>();
            holoDetails.fontSize = 0.6f;
            holoDetails.alignment = TextAlignmentOptions.Center;
            holoDetails.color = Color.white;

            var statusGo = new GameObject("Status");
            statusGo.transform.SetParent(holoRoot, false);
            statusGo.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            holoStatus = statusGo.AddComponent<TextMeshPro>();
            holoStatus.fontSize = 0.65f;
            holoStatus.alignment = TextAlignmentOptions.Center;
            holoStatus.fontStyle = FontStyles.Bold;
            holoStatus.color = Color.white;
        }

        private static GameObject MakePrimitive(PrimitiveType type, string name, Transform parent,
            Vector3 localPos, Quaternion localRot, Vector3 localScale, Color color, bool keepCollider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (!keepCollider)
            {
                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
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

        private static void MakeEmissive(GameObject go, Color color, float strength)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null || r.sharedMaterial == null) return;
            var mat = r.sharedMaterial;
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", color * strength);
            mat.EnableKeyword("_EMISSION");
        }
    }

    /// <summary>Crucible trigger: ore chunks that enter are forwarded to the owning <see cref="ForgingStation"/>.</summary>
    [RequireComponent(typeof(Collider))]
    public class ForgingCrucible : MonoBehaviour
    {
        [NonSerialized] public ForgingStation station;

        private void OnTriggerEnter(Collider other)
        {
            if (station == null) return;
            var chunk = other.GetComponentInParent<OreChunk>();
            if (chunk == null) return;
            // Let the station decide whether the chunk matches the active recipe; wrong-type chunks bounce off.
            if (!station.AcceptCrucibleChunk(chunk))
            {
                MiningFeedback.Play(MiningSound.Deny, transform.position, 0.4f);
            }
        }
    }

    /// <summary>Anvil strike zone: pickaxe swings into the top plate are forwarded as strikes to the station.</summary>
    public class ForgingAnvil : MonoBehaviour, IMineable
    {
        [NonSerialized] public ForgingStation station;

        bool IMineable.ReceiveHit(int damage, int pickaxeTier, Vector3 hitPoint)
        {
            if (station == null) return false;
            return station.AcceptAnvilStrike(pickaxeTier, hitPoint);
        }
    }
}
