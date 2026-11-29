namespace GarMonkz.Shop
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// A touchable area on a world-space panel: a thin trigger slab in front of a UI element that tracks which
    /// PokeTips (Gorilla fingertips) are touching it. Panels poll IsPoked / Active each frame.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class PokeZone : MonoBehaviour
    {
        private readonly List<PokeTip> tips = new List<PokeTip>();

        /// <summary>The first fingertip currently touching this zone, or null.</summary>
        public PokeTip Active
        {
            get
            {
                tips.RemoveAll(t => t == null || !t.isActiveAndEnabled);
                return tips.Count > 0 ? tips[0] : null;
            }
        }

        public bool IsPoked => Active != null;

        private BoxCollider box;

        private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        /// <summary>
        /// True if a world point is inside the touch slab. Trigger exits arrive up to one physics step late, so use this
        /// to ignore fingertip positions reported after the finger has already left.
        /// </summary>
        public bool ContainsPoint(Vector3 world)
        {
            if (box == null) box = GetComponent<BoxCollider>();
            var local = transform.InverseTransformPoint(world) - box.center;
            var half = box.size * 0.5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z;
        }

        private void OnTriggerEnter(Collider other)
        {
            var tip = other.GetComponent<PokeTip>();
            if (tip != null && !tips.Contains(tip)) tips.Add(tip);
        }

        private void OnTriggerExit(Collider other)
        {
            var tip = other.GetComponent<PokeTip>();
            if (tip != null) tips.Remove(tip);
        }

        private void OnDisable() => tips.Clear();

        /// <summary>Test / scripting hook: treat a tip as touching (or not touching) this zone.</summary>
        public void SimulatePoke(PokeTip tip, bool touching)
        {
            if (touching) { if (!tips.Contains(tip)) tips.Add(tip); }
            else tips.Remove(tip);
        }
    }
}
