namespace GarMonkz.Survival
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Hazard volume (lava, void...). Deals damage per second to the local player while any part of the rig
    /// (head, body, hands, pickaxe, backpack) is inside its trigger. Keep it on a non-locomotion layer (Ignore Raycast).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class DamageZone : MonoBehaviour
    {
        [SerializeField] private float damagePerSecond = 25f;
        [SerializeField] private string hazardName = "Lava";

        private readonly HashSet<Collider> inside = new HashSet<Collider>();
        private readonly List<Collider> stale = new List<Collider>();

        public string HazardName => hazardName;
        public bool PlayerInside => inside.Count > 0;

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (LocalPlayerUtil.IsLocalPlayer(other)) inside.Add(other);
        }

        private void OnTriggerExit(Collider other)
        {
            inside.Remove(other);
        }

        private void OnDisable()
        {
            inside.Clear();
        }

        private void Update()
        {
            stale.Clear();
            foreach (var c in inside) if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) stale.Add(c);
            foreach (var c in stale) inside.Remove(c);

            if (inside.Count > 0 && PlayerHealth.Local != null)
            {
                PlayerHealth.Local.TakeDamage(damagePerSecond * Time.deltaTime);
            }
        }
    }
}
