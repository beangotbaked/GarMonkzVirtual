namespace GarMonkz.Shop
{
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// The boxed-up OMNI-TECH WRIST STATION as it drops out of the shop chute. Grab it and bring it to your LEFT wrist
    /// (holding it in the right hand, or dropping it onto the left wrist) and it snaps on as the holographic wrist watch.
    /// </summary>
    public class WatchItem : GearItem
    {
        [SerializeField] private float snapDistance = 0.16f;
        [SerializeField] private Renderer[] glowRenderers;

        private MaterialPropertyBlock block;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        public override int Level => 1;

        protected override void Awake()
        {
            base.Awake();
            block = new MaterialPropertyBlock();
        }

        private void Update()
        {
            if (glowRenderers != null)
                foreach (var r in glowRenderers)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(block);
                    block.SetColor(EmissionId, new Color(0.25f, 0.95f, 1f) * (1.4f + 0.6f * Mathf.Sin(Time.time * 3f)));
                    r.SetPropertyBlock(block);
                }
            if (IsHeld && Holder.IsRightHand && NearLeftWrist()) Wear();
        }

        protected override void OnReleased()
        {
            if (NearLeftWrist()) Wear();
        }

        private bool NearLeftWrist()
        {
            var station = OmniWatchStation.Local;
            return station != null && (transform.position - station.WristPosition).sqrMagnitude < snapDistance * snapDistance;
        }

        private void Wear()
        {
            var station = OmniWatchStation.Local;
            if (station == null) return;
            var hand = Holder;
            if (hand != null) hand.Pulse(0.6f, 0.15f);
            Consume();
            station.PutOn();
        }
    }
}
