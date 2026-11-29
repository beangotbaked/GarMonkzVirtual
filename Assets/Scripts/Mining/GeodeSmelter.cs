namespace GarMonkz.Mining
{
    using System.Collections;
    using System.Collections.Generic;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// Hub Geode Crusher &amp; Smelting Forge (next to the Sell Bin).
    /// Drop raw ore / crystals / rare shards into the glowing intake hopper - or hold them and press the REFINE button
    /// with your other hand - and the machine crushes and smelts the batch for <see cref="processSeconds"/> seconds
    /// (rumble, sparks, furnace roar, shaking body, spinning grinder), then spits refined Ingots / Cut Gems down its
    /// output chute. Refined chunks sell for <see cref="ChunkInfo.RefinedMultiplier"/>x their raw value.
    /// Chunks that arrive mid-batch wait for the next one; already-refined chunks are bounced back out.
    /// </summary>
    public class GeodeSmelter : MonoBehaviour
    {
        [Header("Parts")]
        [Tooltip("Trigger volume inside the hopper mouth.")]
        [SerializeField] private Collider hopperTrigger;
        [Tooltip("Point deep in the hopper that accepted chunks are pulled into.")]
        [SerializeField] private Transform intakePoint;
        [SerializeField] private Transform grinder;
        [SerializeField] private Transform body;
        [SerializeField] private Transform chuteSpawn;
        [SerializeField] private Vector3 chuteVelocity = new Vector3(-0.8f, -0.4f, 0f);
        [SerializeField] private Light furnaceLight;
        [SerializeField] private Renderer hopperGlow;
        [SerializeField] private ParticleSystem sparks;
        [SerializeField] private AudioSource furnaceAudio;
        [SerializeField] private TMP_Text display;
        [SerializeField] private PhysicalButton refineButton;

        [Header("Output")]
        [Tooltip("Refined chunk prefab per raw ChunkType (index = raw type: Ore, Crystal, Emerald, Ruby, Void, Prismatic, Golden Shard, Rift Core).")]
        [SerializeField] private OreChunk[] refinedPrefabs = new OreChunk[ChunkInfo.RawCount];

        [Header("Tuning")]
        [SerializeField] private float processSeconds = 5f;
        [SerializeField] private int maxBatch = 12;
        [SerializeField] private float idleGrinderSpeed = 25f;
        [SerializeField] private float busyGrinderSpeed = 540f;

        private readonly List<ChunkType> queue = new List<ChunkType>();
        private readonly HashSet<OreChunk> pulling = new HashSet<OreChunk>();
        private Vector3 bodyRest;
        private float grinderSpeed;
        private float busyUntil;
        private string lastResult = "";
        private float resultUntil;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private MaterialPropertyBlock block;

        public bool IsBusy { get; private set; }
        public int Queued => queue.Count;
        public int TotalRefined { get; private set; }
        public float BusyRemaining => IsBusy ? Mathf.Max(0f, busyUntil - Time.time) : 0f;

        private void Awake()
        {
            if (body != null) bodyRest = body.localPosition;
            if (refineButton != null) refineButton.onPressed.AddListener(RefineHeld);
            if (furnaceAudio != null) { furnaceAudio.clip = MiningFeedback.GetClip(MiningSound.Furnace); furnaceAudio.loop = true; furnaceAudio.playOnAwake = false; }
            block = new MaterialPropertyBlock();
            UpdateDisplay();
        }

        // ---------------- input ----------------

        private void OnTriggerStay(Collider other)
        {
            var chunk = other.GetComponentInParent<OreChunk>();
            if (chunk == null || chunk.IsConsumed || chunk.IsHeld || chunk.IsAbsorbing || pulling.Contains(chunk)) return;
            if (ChunkInfo.IsRefined(chunk.Type)) { Bounce(chunk); return; }
            StartCoroutine(PullIn(chunk));
        }

        /// <summary>REFINE button: smelts whatever raw chunks the player's hands are holding.</summary>
        public void RefineHeld()
        {
            int taken = 0;
            foreach (var hand in FindObjectsByType<GorillaHand>(FindObjectsSortMode.None))
            {
                var chunk = hand.HeldChunk;
                if (chunk == null || chunk.IsConsumed || ChunkInfo.IsRefined(chunk.Type)) continue;
                StartCoroutine(PullIn(chunk));
                taken++;
            }
            if (taken == 0)
            {
                MiningFeedback.Play(MiningSound.Deny, transform.position, 0.5f);
                Flash("<color=#FF8A7A>Hold raw ore or crystals,\nthen press REFINE</color>");
            }
        }

        /// <summary>Feeds a chunk type straight in (tests / scripting).</summary>
        public void Feed(ChunkType rawType)
        {
            if (ChunkInfo.IsRefined(rawType)) return;
            queue.Add(rawType);
            UpdateDisplay();
        }

        private IEnumerator PullIn(OreChunk chunk)
        {
            pulling.Add(chunk);
            chunk.BeginAbsorb();
            var from = chunk.transform.position; var to = intakePoint != null ? intakePoint.position : transform.position;
            var s0 = chunk.transform.localScale;
            for (float t = 0f; t < 1f && chunk != null; t += Time.deltaTime / 0.35f)
            {
                chunk.transform.position = Vector3.Lerp(from, to, t * t);
                chunk.transform.localScale = s0 * (1f - 0.6f * t);
                yield return null;
            }
            if (chunk != null)
            {
                queue.Add(chunk.Type);
                pulling.Remove(chunk);
                chunk.Consume();
            }
            MiningFeedback.Play(MiningSound.Crack, to, 0.45f);
            UpdateDisplay();
        }

        private void Bounce(OreChunk chunk)
        {
            var rb = chunk.GetComponent<Rigidbody>();
            if (rb != null) rb.linearVelocity = Vector3.up * 2.2f + transform.right * -0.8f;
            if (Time.time > resultUntil - 2f) { MiningFeedback.Play(MiningSound.Deny, chunk.transform.position, 0.4f); Flash("<color=#FFC34D>Already refined -\nsell it at the bin!</color>"); }
        }

        // ---------------- processing ----------------

        private void Update()
        {
            if (!IsBusy && queue.Count > 0) StartCoroutine(Process());

            grinderSpeed = Mathf.MoveTowards(grinderSpeed, IsBusy ? busyGrinderSpeed : idleGrinderSpeed, Time.deltaTime * 600f);
            if (grinder != null) grinder.Rotate(0f, 0f, grinderSpeed * Time.deltaTime, Space.Self);

            if (body != null) body.localPosition = IsBusy ? bodyRest + Random.insideUnitSphere * 0.006f : bodyRest;
            if (furnaceLight != null)
                furnaceLight.intensity = IsBusy ? 2.6f + Mathf.PerlinNoise(Time.time * 9f, 0f) * 2.4f : 0.9f + 0.2f * Mathf.Sin(Time.time * 2f);
            if (hopperGlow != null)
            {
                float g = IsBusy ? 2.2f + Mathf.Sin(Time.time * 12f) * 0.8f : 1.2f + 0.3f * Mathf.Sin(Time.time * 2.4f);
                hopperGlow.GetPropertyBlock(block);
                block.SetColor(EmissionId, new Color(1f, 0.55f, 0.15f) * g);
                hopperGlow.SetPropertyBlock(block);
            }
            if (IsBusy || Time.time < resultUntil + 0.1f) UpdateDisplay();
        }

        private IEnumerator Process()
        {
            IsBusy = true;
            int n = Mathf.Min(maxBatch, queue.Count);
            var batch = queue.GetRange(0, n);
            queue.RemoveRange(0, n);
            busyUntil = Time.time + processSeconds;

            if (furnaceAudio != null) { furnaceAudio.volume = 0f; furnaceAudio.Play(); }
            MiningFeedback.Play(MiningSound.Clunk, transform.position, 0.9f);
            float nextHaptic = 0f;
            while (Time.time < busyUntil)
            {
                float k = 1f - (busyUntil - Time.time) / processSeconds;
                if (furnaceAudio != null) { furnaceAudio.volume = Mathf.Min(0.75f, furnaceAudio.volume + Time.deltaTime * 2f); furnaceAudio.pitch = 0.85f + 0.3f * k; }
                if (sparks != null && Random.value < Time.deltaTime * 14f) sparks.Emit(Random.Range(4, 10));
                if (Time.time >= nextHaptic)
                {
                    nextHaptic = Time.time + 0.25f;
                    var p = GorillaLocomotion.Player.Instance;
                    if (p != null && Vector3.Distance(p.headCollider.transform.position, transform.position) < 2.5f) MiningFeedback.HapticBoth(0.15f, 0.12f);
                }
                yield return null;
            }
            if (furnaceAudio != null) furnaceAudio.Stop();

            // Spit the refined goods out of the chute one by one.
            int value = 0;
            var econ = PlayerEconomyManager.Instance;
            var counts = new Dictionary<ChunkType, int>();
            foreach (var raw in batch)
            {
                var refined = ChunkInfo.Refined(raw);
                var prefab = refinedPrefabs != null && (int)raw < refinedPrefabs.Length ? refinedPrefabs[(int)raw] : null;
                if (prefab != null && chuteSpawn != null)
                {
                    var item = Instantiate(prefab, chuteSpawn.position + Random.insideUnitSphere * 0.02f, Random.rotation);
                    var rb = item.GetComponent<Rigidbody>();
                    if (rb != null) { rb.linearVelocity = chuteSpawn.TransformDirection(chuteVelocity); rb.angularVelocity = Random.insideUnitSphere * 4f; }
                }
                if (econ != null) value += econ.PriceOf(refined);
                counts[refined] = counts.TryGetValue(refined, out var c) ? c + 1 : 1;
                if (sparks != null) sparks.Emit(12);
                MiningFeedback.Play(MiningSound.Clunk, chuteSpawn != null ? chuteSpawn.position : transform.position, 0.6f);
                yield return new WaitForSeconds(0.22f);
            }
            TotalRefined += batch.Count;
            MiningFeedback.Play(MiningSound.Upgrade, transform.position, 0.8f);
            var sb = new System.Text.StringBuilder("<color=#FFC34D>REFINED!</color>\n<size=60%>");
            foreach (var kv in counts) sb.Append(kv.Value).Append("x ").Append(ChunkInfo.DisplayName(kv.Key)).Append("  ");
            sb.Append("\nworth <color=#7CFC00>$").Append(value.ToString("N0")).Append("</color> at the Sell Bin</size>");
            Flash(sb.ToString(), 4f);
            IsBusy = false;
        }

        // ---------------- display ----------------

        private void Flash(string text, float seconds = 2.5f)
        {
            lastResult = text;
            resultUntil = Time.time + seconds;
            UpdateDisplay();
        }

        private void UpdateDisplay()
        {
            if (display == null) return;
            if (IsBusy)
                display.text = "<color=#FF9A3C>CRUSHING & SMELTING</color>\n<size=70%>" + Mathf.CeilToInt(BusyRemaining) + " s" + (queue.Count > 0 ? "  ·  " + queue.Count + " queued" : "") + "</size>";
            else if (Time.time < resultUntil)
                display.text = lastResult;
            else
                display.text = "<color=#FFC34D>GEODE CRUSHER & FORGE</color>\n<size=58%>Drop raw ore / crystals in the hopper\nor hold them + press REFINE  ·  <color=#7CFC00>x" + ChunkInfo.RefinedMultiplier.ToString("0.#") + " value</color></size>";
        }
    }
}
