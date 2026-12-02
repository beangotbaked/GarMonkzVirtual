namespace GarMonkz.Cosmetics
{
    /// <summary>
    /// Tiny static flag the local player sets while they are seated on a social fixture (the outpost throne for now).
    /// <see cref="GarMonkz.Networking.NetworkGorillaAppearance"/> mirrors it onto the networked avatar so every other
    /// client can tell the player is sitting without the throne itself needing to be a network object.
    /// </summary>
    public static class LocalSeatState
    {
        /// <summary>True while the local player is seated on the Cosmetic Outpost throne.</summary>
        public static bool SeatedOnOutpostThrone;
    }
}
