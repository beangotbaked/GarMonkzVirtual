namespace GarMonkz.Mining
{
    /// <summary>
    /// Where the big pieces of the world sit. The mines (Hub, Workshop, Zones 1-6, the lift and Great Shaft) were moved
    /// 1500 m straight down, well past the camera's 1000 m view distance, so they can never be seen from the Sky Pillar
    /// or the Cosmetics Outpost. Between the outdoor areas and the mines there's nothing but empty void.
    /// </summary>
    public static class WorldLayout
    {
        /// <summary>How far the whole mine system was moved (world Y).</summary>
        public const float MinesOffsetY = -1500f;
        /// <summary>Highest point of the mines after the move (with margin). Anything between here and the outdoor
        /// areas has fallen into the void.</summary>
        public const float MinesTopY = MinesOffsetY + 80f;

        /// <summary>True if <paramref name="y"/> is below <paramref name="outdoorFloorY"/> but still above the mines,
        /// i.e. something fell off an outdoor area into the empty space between the worlds.</summary>
        public static bool InVoid(float y, float outdoorFloorY) => y < outdoorFloorY && y > MinesTopY;
    }
}
