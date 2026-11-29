namespace GarMonkz.Shop
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// The Storage Locker's glowing deposit tray. Any pickaxe, gear, gadget or mined ore/crystal that is let go inside
    /// it (dropped or released by the hand) is locked into the <see cref="StorageLocker"/> with a mechanical lock
    /// sound, a glow pulse and a "+1 ... stored" popup. Items only being held over the tray are left alone.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class DepositSlot : MonoBehaviour
    {
        [SerializeField] private StorageLocker locker;
        [SerializeField] private Renderer[] glowRenderers;
        [SerializeField] private Light glowLight;
        [SerializeField] private TMP_Text countText;
        [SerializeField] private Color glowColor = new Color(0.25f, 1f, 0.75f);

        private readonly HashSet<int> handled = new HashSet<int>();
        private readonly Dictionary<int, float> refusedAt = new Dictionary<int, float>();
        private MaterialPropertyBlock block;
        private float pulse;
        private int shownTotal = -1;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        public int Deposits { get; private set; }

        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        private void Awake()
        {
            if (locker == null) locker = GetComponentInParent<StorageLocker>();
            block = new MaterialPropertyBlock();
        }

        private void OnTriggerEnter(Collider other) => TryTake(other);
        private void OnTriggerStay(Collider other) => TryTake(other);

        private void TryTake(Collider other)
        {
            if (locker == null) return;
            var item = other.GetComponentInParent<IHandGrabbable>() as MonoBehaviour;
            if (item == null) return;
            if (item is HandGrabbable g && g.IsHeld) return;                 // still in a hand: wait until it's let go
            if (item is OreChunk c && (c.IsHeld || c.IsConsumed)) return;
            int id = item.GetInstanceID();
            if (handled.Contains(id)) return;
            if (refusedAt.TryGetValue(id, out float t) && Time.time - t < 1.5f) return;

            if (!StorageLocker.Identify(item.gameObject, out _, out _, out string refuse))
            {
                refusedAt[id] = Time.time;
                if (refuse != null)
                {
                    MiningFeedback.Play(MiningSound.Deny, transform.position, 0.6f);
                    FloatingPopup.Show(refuse, transform.position + Vector3.up * 0.35f, new Color(1f, 0.45f, 0.35f), 0.05f, 1.6f);
                }
                return;
            }

            var at = item.transform.position;
            handled.Add(id);
            if (!locker.TryDeposit(item.gameObject, out var entry, out _)) { handled.Remove(id); return; }
            Deposits++;
            pulse = 1f;
            // mechanical lock: heavy clunk + low latch click
            MiningFeedback.Play(MiningSound.Clunk, at, 0.9f, 0.8f);
            MiningFeedback.Play(MiningSound.Click, at, 0.7f, 0.6f);
            MiningFeedback.HapticBoth(0.3f, 0.08f);
            FloatingPopup.Show("+1 " + StorageLocker.DisplayName(entry) + " stored\n<size=70%>x" + entry.count + " in locker</size>",
                transform.position + Vector3.up * 0.4f, glowColor, 0.05f, 1.6f);
        }

        private void Update()
        {
            pulse = Mathf.MoveTowards(pulse, 0f, Time.deltaTime * 1.8f);
            float idle = 0.75f + 0.25f * Mathf.Sin(Time.time * 2.2f);
            var c = glowColor * Mathf.Lerp(idle * 1.4f, 4f, pulse);
            if (glowRenderers != null)
                foreach (var r in glowRenderers)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(block); block.SetColor(EmissionId, c); r.SetPropertyBlock(block);
                }
            if (glowLight != null) glowLight.intensity = Mathf.Lerp(0.6f, 2.5f, pulse) * idle;

            int total = locker != null ? locker.TotalItems : 0;
            if (countText != null && total != shownTotal)
            {
                shownTotal = total;
                countText.text = "DEPOSIT\n<size=55%>" + total + " item" + (total == 1 ? "" : "s") + " in locker</size>";
            }
        }
    }
}
