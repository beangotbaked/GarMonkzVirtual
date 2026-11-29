namespace GarMonkz.Mining
{
    using UnityEngine;

    public static class LocalPlayerUtil
    {
        /// <summary>True if the collider belongs to the local Gorilla rig (head/body, a hand follower, the pickaxe or the backpack).</summary>
        public static bool IsLocalPlayer(Collider c)
        {
            if (c.GetComponentInParent<GorillaHand>() != null || c.GetComponentInParent<BackpackInventory>() != null)
            {
                return true;
            }

            return c.attachedRigidbody != null && c.attachedRigidbody.GetComponent<GorillaLocomotion.Player>() != null;
        }
    }
}
