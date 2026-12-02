namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// Runtime fallback: makes sure a <see cref="MinecartRailSystem"/> exists at scene start so the legacy zipline /
    /// shaft lift logic switches off even when the scene wasn't re-authored to host the rails explicitly. A manually
    /// placed MinecartRailSystem in the scene always wins; this one is only created if none is found.
    /// </summary>
    public static class MinecartRailBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void OnSceneLoaded()
        {
            if (MinecartRailSystem.Instance != null) return;
            if (Object.FindFirstObjectByType<MinecartRailSystem>() != null) return;
            var go = new GameObject("Minecart Rail System (Runtime)");
            go.AddComponent<MinecartRailSystem>();
        }
    }
}
