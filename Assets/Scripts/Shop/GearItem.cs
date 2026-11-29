namespace GarMonkz.Shop
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// Physical gear bought at the Tech Shop (pickaxes, backpacks, headlamps). Only exists once dispensed: a copy that
    /// was not dropped out of the chute removes itself on start. Keeps a registry so the shop can tell whether an
    /// owned item is still lying around (or held) before offering a free re-dispense.
    /// </summary>
    public abstract class GearItem : HandGrabbable
    {
        private static readonly List<GearItem> all = new List<GearItem>();
        public static IReadOnlyList<GearItem> All => all;

        /// <summary>Tier / level of this item (1-based).</summary>
        public abstract int Level { get; }

        protected virtual void OnEnable() { if (!all.Contains(this)) all.Add(this); }
        protected virtual void OnDisable() => all.Remove(this);

        protected virtual void Start()
        {
            if (GetComponent<DispensedItem>() == null) Destroy(gameObject); // never given for free / pre-placed
        }

        /// <summary>True if a live item of type T with that level exists (in the world or in a hand).</summary>
        public static bool Exists<T>(int level) where T : GearItem
        {
            foreach (var g in all) if (g is T && g != null && g.Level == level) return true;
            return false;
        }

        /// <summary>Lets go, then removes the item (it was put on / used up).</summary>
        protected void Consume()
        {
            Detach();
            all.Remove(this);
            Destroy(gameObject);
        }
    }
}
