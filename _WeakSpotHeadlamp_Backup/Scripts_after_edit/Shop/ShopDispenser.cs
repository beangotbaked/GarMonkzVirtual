namespace GarMonkz.Shop
{
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// The UpgradeMachine's dispensing chute: bought physical items spawn at the top of the chute and drop down into
    /// the output tray, with a mechanical clunk and a light flash.
    /// </summary>
    public class ShopDispenser : MonoBehaviour
    {
        [Tooltip("Where items appear (top of the chute, inside the machine).")]
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private Light flashLight;
        [SerializeField] private float flashIntensity = 3f;
        [SerializeField] private float flashSeconds = 0.6f;

        private float flash;

        public Transform SpawnPoint => spawnPoint;
        public int DispensedCount { get; private set; }

        public GameObject Dispense(GameObject prefab)
        {
            if (prefab == null || spawnPoint == null) return null;
            var rot = spawnPoint.rotation * Quaternion.Euler(0f, Random.Range(-15f, 15f), 0f);
            var item = Instantiate(prefab, spawnPoint.position, rot);
            var rb = item.GetComponent<Rigidbody>();
            if (rb != null) rb.linearVelocity = Vector3.down * 0.4f;
            MiningFeedback.Play(MiningSound.Clunk, spawnPoint.position, 0.9f);
            flash = 1f;
            DispensedCount++;
            return item;
        }

        /// <summary>Clunk + light flash without dispensing anything (e.g. confirming an upgrade purchase).</summary>
        public void Flash()
        {
            MiningFeedback.Play(MiningSound.Clunk, spawnPoint != null ? spawnPoint.position : transform.position, 0.7f);
            flash = 1f;
        }

        private void Update()
        {
            if (flashLight == null) return;
            flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime / flashSeconds);
            flashLight.enabled = flash > 0.001f;
            flashLight.intensity = flashIntensity * flash;
        }
    }
}
