namespace GarMonkz.Mining
{
    using TMPro;
    using UnityEngine;

    /// <summary>
    /// The local player's backpack. Its trigger zone (behind the shoulder) stores any OreChunk brought or dropped
    /// into it, up to the PlayerEconomyManager capacity, with a pop sound + haptic, and drives a floating "2 / 3" counter.
    /// The backpack mesh only shows once a backpack has been bought (level 1+).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class BackpackInventory : MonoBehaviour
    {
        [Tooltip("Visible backpack model, shown from backpack level 1.")]
        [SerializeField] private GameObject backpackMesh;

        [Tooltip("Floating counter text, e.g. \"2 / 3\".")]
        [SerializeField] private TMP_Text counterText;

        [Tooltip("Counter root that turns to face the player's head.")]
        [SerializeField] private Transform counterRoot;

        [SerializeField] private Color normalColor = new Color(1f, 0.92f, 0.6f);
        [SerializeField] private Color fullColor = new Color(1f, 0.35f, 0.3f);
        [SerializeField] private float fullFlashSeconds = 1.2f;

        private PlayerEconomyManager economy;
        private Transform viewer;
        private float flashUntil;
        private float lastDenyTime = float.NegativeInfinity;

        private void Start()
        {
            economy = PlayerEconomyManager.Instance;
            var player = GorillaLocomotion.Player.Instance != null ? GorillaLocomotion.Player.Instance : FindFirstObjectByType<GorillaLocomotion.Player>();
            viewer = player != null ? player.headCollider.transform : null;

            if (economy == null)
            {
                Debug.LogWarning("[BackpackInventory] No PlayerEconomyManager in the scene.", this);
                return;
            }

            economy.Changed += Refresh;
            Refresh();
        }

        private void OnDestroy()
        {
            if (economy != null)
            {
                economy.Changed -= Refresh;
            }
        }

        private void LateUpdate()
        {
            if (counterRoot != null && viewer != null)
            {
                var toCounter = counterRoot.position - viewer.position;
                if (toCounter.sqrMagnitude > 0.0001f)
                {
                    counterRoot.rotation = Quaternion.LookRotation(toCounter, Vector3.up);
                }
            }

            if (flashUntil > 0f && Time.time > flashUntil)
            {
                flashUntil = 0f;
                Refresh();
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (economy == null)
            {
                return;
            }

            var chunk = other.GetComponentInParent<OreChunk>();
            if (chunk == null || chunk.IsConsumed)
            {
                return;
            }

            var holder = chunk.Holder;
            if (economy.TryStore(chunk.Type))
            {
                chunk.Consume();
                MiningFeedback.Play(MiningSound.Pop, transform.position, 0.7f);
                if (holder != null) holder.Pulse(0.45f, 0.06f);
                else MiningFeedback.HapticBoth(0.3f, 0.05f);
            }
            else
            {
                flashUntil = Time.time + fullFlashSeconds;
                Refresh();
                if (Time.time - lastDenyTime > 0.5f)
                {
                    lastDenyTime = Time.time;
                    MiningFeedback.Play(MiningSound.Deny, transform.position, 0.5f);
                    if (holder != null) holder.Pulse(0.15f, 0.12f);
                }
            }
        }

        private void Refresh()
        {
            if (economy == null)
            {
                return;
            }

            if (backpackMesh != null && backpackMesh.activeSelf != economy.HasBackpack)
            {
                backpackMesh.SetActive(economy.HasBackpack);
            }

            if (counterText != null)
            {
                bool flashing = flashUntil > 0f;
                counterText.text = flashing ? "BAG FULL\n" + economy.BagCount + " / " + economy.BagCapacity
                                            : economy.BagCount + " / " + economy.BagCapacity;
                counterText.color = flashing || economy.IsBagFull ? fullColor : normalColor;
            }
        }
    }
}
