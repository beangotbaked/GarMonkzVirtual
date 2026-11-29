namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>Anything a PickaxeMiner can hit (ore nodes, breakable gates, ...).</summary>
    public interface IMineable
    {
        /// <summary>
        /// Called when the pickaxe head is swung into this object.
        /// Returns true if the hit did damage (the miner plays its hit sound/haptic); false if it was rejected.
        /// </summary>
        bool ReceiveHit(int damage, int pickaxeTier, Vector3 hitPoint);
    }
}
