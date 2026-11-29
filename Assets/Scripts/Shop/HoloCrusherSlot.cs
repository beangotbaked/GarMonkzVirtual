namespace GarMonkz.Shop
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// The OMNI watch's virtual Geode Crusher: a holographic slot beside the wrist. Raw ore / crystals dropped in are
    /// crushed and refined (same x2.5 value ingots / cut gems as the Hub's Geode Crusher & Forge); each refined piece
    /// materializes floating above the slot so it can be grabbed straight away.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class HoloCrusherSlot : MonoBehaviour
    {
        [Tooltip("Refined prefab per raw ChunkType (index = raw type), copied from the Geode Crusher & Forge.")]
        [SerializeField] private OreChunk[] refinedPrefabs;
        [SerializeField] private Transform output;
        [SerializeField] private Transform spinner;
        [SerializeField] private float processSeconds = 1.2f;
        [SerializeField] private int maxQueue = 8;

        private readonly Queue<ChunkType> queue = new Queue<ChunkType>();
        private float doneAt;
        private bool busy;
        private float lastDeny;

        public bool IsBusy => busy;
        public int Queued => queue.Count;
        public int TotalRefined { get; private set; }
        public string LastRefined { get; private set; } = "";

        private void OnTriggerEnter(Collider other)
        {
            var chunk = other.GetComponentInParent<OreChunk>();
            if (chunk == null || chunk.IsConsumed) return;
            if (ChunkInfo.IsRefined(chunk.Type) || queue.Count >= maxQueue || Prefab(chunk.Type) == null)
            {
                if (Time.time - lastDeny > 0.8f)
                {
                    lastDeny = Time.time;
                    MiningFeedback.Play(MiningSound.Deny, transform.position, 0.5f);
                    FloatingPopup.Show(ChunkInfo.IsRefined(chunk.Type) ? "Already refined!" : "Crusher full!", transform.position + Vector3.up * 0.1f, new Color(1f, 0.5f, 0.4f), 0.04f, 1.2f);
                }
                return;
            }
            var holder = chunk.Holder;
            queue.Enqueue(chunk.Type);
            chunk.Consume();
            if (holder != null) holder.Pulse(0.35f, 0.08f);
            MiningFeedback.Play(MiningSound.Crack, transform.position, 0.6f, 1.2f);
            CaveGlowFX.Sparks(transform.position, CaveGlowFX.ColorFor(queue.Peek()), 10);
        }

        private OreChunk Prefab(ChunkType raw) => refinedPrefabs != null && (int)raw < refinedPrefabs.Length ? refinedPrefabs[(int)raw] : null;

        private void Update()
        {
            if (spinner != null) spinner.Rotate(0f, (busy ? 720f : 45f) * Time.deltaTime, 0f, Space.Self);
            if (!busy && queue.Count > 0) { busy = true; doneAt = Time.time + processSeconds; MiningFeedback.Play(MiningSound.Furnace, transform.position, 0.5f); }
            if (busy && Time.time >= doneAt)
            {
                busy = false;
                var raw = queue.Dequeue();
                var prefab = Prefab(raw);
                if (prefab == null) return;
                var at = output != null ? output.position : transform.position + Vector3.up * 0.12f;
                var refined = Instantiate(prefab, at, Random.rotation);
                PortalHover.Add(refined.gameObject, 40f);
                TotalRefined++;
                LastRefined = ChunkInfo.DisplayName(ChunkInfo.Refined(raw));
                MiningFeedback.Play(MiningSound.Chime, at, 0.6f, 1.3f);
                CaveGlowFX.Burst(at, CaveGlowFX.ColorFor(raw), 16, 0f);
                var economy = PlayerEconomyManager.Instance;
                FloatingPopup.Show(LastRefined + "\n<size=70%>x" + ChunkInfo.RefinedMultiplier.ToString("0.#") + " value" + (economy != null ? " · $" + economy.PriceOf(ChunkInfo.Refined(raw)) : "") + "</size>",
                    at + Vector3.up * 0.1f, new Color(1f, 0.8f, 0.4f), 0.04f, 1.6f);
            }
        }
    }
}
