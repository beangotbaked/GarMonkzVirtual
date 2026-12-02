namespace GarMonkz.Shop
{
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Secret reward item unlocked after completing all 6 Zone Mining Mastery quotas.
    /// Pick it up from the Tech Shop chute, then hold it to your head to wear it.
    /// Once worn it is consumed (vanishes from hand) and Night Vision activates for Zones 1-5.
    /// </summary>
    public class NightVisionGoggles : GearItem
    {
        private const string KeyOwned = "GarMonkz.NightVision.Owned";
        private const string KeyWorn  = "GarMonkz.NightVision.Worn";

        public static bool IsOwned => PlayerPrefs.GetInt(KeyOwned, 0) == 1;
        public static bool IsWorn  => PlayerPrefs.GetInt(KeyWorn,  0) == 1;

        public static void SetOwned() { PlayerPrefs.SetInt(KeyOwned, 1); PlayerPrefs.Save(); }
        public static void SetWorn(bool worn) { PlayerPrefs.SetInt(KeyWorn, worn ? 1 : 0); PlayerPrefs.Save(); }

        [SerializeField, Min(1)] private int level = 1;
        [SerializeField] private float wearDistance = 0.28f;

        private float nextTry;

        public override int Level => level;

        protected override void Awake()
        {
            base.Awake();
            gameObject.name = "Night Vision Goggles";
        }

        private void Update()
        {
            if (!IsHeld) return;
            var p = GorillaLocomotion.Player.Instance;
            if (p == null) return;
            if ((transform.position - p.headCollider.transform.position).sqrMagnitude
                < wearDistance * wearDistance)
            {
                TryWear();
            }
        }

        private void TryWear()
        {
            if (Time.time < nextTry) return;
            nextTry = Time.time + 0.6f;

            SetOwned();
            SetWorn(true);

            if (NightVisionEffect.Instance != null)
                NightVisionEffect.Instance.SetActive(true);

            if (Holder != null) Holder.Pulse(0.6f, 0.18f);

            var headPos = GorillaLocomotion.Player.Instance != null
                ? GorillaLocomotion.Player.Instance.headCollider.transform.position
                : transform.position;

            MiningFeedback.Play(MiningSound.Upgrade, headPos, 0.85f);
            MiningFeedback.Play(MiningSound.Chime,   headPos, 0.7f);
            FloatingPopup.Show(
                "<color=#3FFF58>NIGHT VISION: ON</color>\nZones 1-5 illuminated",
                headPos + Vector3.up * 0.18f,
                new Color(0.25f, 1f, 0.35f), 0.07f, 2.2f);

            Consume();
        }
    }
}
