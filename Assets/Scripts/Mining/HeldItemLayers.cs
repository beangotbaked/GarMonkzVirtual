namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// While an item is held it rides on the hand, so its solid colliders must not be climbable: otherwise the Gorilla
    /// locomotion sphere casts (which ignore Physics.IgnoreCollision) push the hands / head off the item you are holding.
    /// Moves the item's colliders onto "Ignore Raycast" (never in locomotionEnabledLayers) and restores them on release.
    /// </summary>
    public static class HeldItemLayers
    {
        private static int heldLayer = -1;
        public static int HeldLayer => heldLayer >= 0 ? heldLayer : (heldLayer = Mathf.Max(0, LayerMask.NameToLayer("Ignore Raycast")));

        /// <summary>Remembers each collider's layer (once) and moves it to the held layer.</summary>
        public static void Hold(Collider[] colliders, ref int[] originalLayers)
        {
            if (colliders == null) return;
            if (originalLayers == null || originalLayers.Length != colliders.Length)
            {
                originalLayers = new int[colliders.Length];
                for (int i = 0; i < colliders.Length; i++) originalLayers[i] = colliders[i] != null ? colliders[i].gameObject.layer : 0;
            }
            foreach (var c in colliders) if (c != null) c.gameObject.layer = HeldLayer;
        }

        /// <summary>Puts every collider back on the layer it had before <see cref="Hold"/>.</summary>
        public static void Restore(Collider[] colliders, ref int[] originalLayers)
        {
            if (colliders == null || originalLayers == null) return;
            for (int i = 0; i < colliders.Length && i < originalLayers.Length; i++)
                if (colliders[i] != null) colliders[i].gameObject.layer = originalLayers[i];
            originalLayers = null;
        }
    }
}
