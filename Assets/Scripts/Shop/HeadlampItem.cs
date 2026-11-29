namespace GarMonkz.Shop
{
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// A physical Miner's Headlamp from the dispenser. Grab it and hold it up to your head to strap it on (the lamp
    /// you were wearing comes off and drops as its own item).
    /// </summary>
    public class HeadlampItem : GearItem
    {
        [SerializeField, Min(1)] private int level = 1;
        [SerializeField] private Renderer lens;
        [SerializeField] private float wearDistance = 0.26f;

        private float nextTry;
        private MaterialPropertyBlock block;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        public override int Level => level;

        protected override void Awake()
        {
            base.Awake();
            SetLevel(level);
        }

        public void SetLevel(int value)
        {
            level = Mathf.Clamp(value, 1, HeadlampController.MaxLevel);
            if (lens != null)
            {
                block ??= new MaterialPropertyBlock();
                lens.GetPropertyBlock(block);
                block.SetColor(EmissionId, new Color(1f, 0.92f, 0.7f) * (0.6f + level * 0.7f));
                lens.SetPropertyBlock(block);
            }
            gameObject.name = "Headlamp Lv" + level;
        }

        private void Update()
        {
            if (!IsHeld) return;
            var p = GorillaLocomotion.Player.Instance;
            if (p == null) return;
            if ((transform.position - p.headCollider.transform.position).sqrMagnitude < wearDistance * wearDistance) TryWear();
        }

        private void TryWear()
        {
            if (Time.time < nextTry) return;
            nextTry = Time.time + 0.6f;
            var lamp = HeadlampController.Instance;
            if (lamp == null) return;
            if (lamp.Level == level)
            {
                FloatingPopup.Show("Already wearing Lv" + level, transform.position + Vector3.up * 0.12f, new Color(1f, 0.9f, 0.6f), 0.05f, 1.2f);
                return;
            }
            if (!lamp.TryWear(level, out int previous)) return;

            var hand = Holder;
            var head = lamp.transform;
            var velocity = hand != null ? hand.Velocity * 0.5f : Vector3.zero;
            if (hand != null) hand.Pulse(0.5f, 0.12f);
            Consume();
            MiningFeedback.Play(MiningSound.Upgrade, head.position, 0.8f);
            MiningFeedback.Play(MiningSound.Click, head.position, 0.6f);
            FloatingPopup.Show("Headlamp Lv" + level + " equipped!", head.position + head.forward * 0.6f + Vector3.up * 0.1f, new Color(1f, 0.93f, 0.6f), 0.05f, 1.6f);
            if (previous >= 1 && ShopDispenser.Instance != null)
                ShopDispenser.Instance.DropLooseHeadlamp(previous, head.position + head.forward * 0.25f - Vector3.up * 0.1f, velocity);
        }
    }
}
