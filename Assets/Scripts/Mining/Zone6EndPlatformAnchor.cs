namespace GarMonkz.Mining
{
    using System.Reflection;
    using UnityEngine;

    /// <summary>
    /// Marks the final platform at the end of Zone 6. Drop this on that platform's root Transform; the chained
    /// <see cref="KrakenCavesDoor"/> will anchor itself below the platform and open a traversable approach tunnel
    /// down to its padlock. Works for a scene that was originally authored without the platform reference wired up.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    public class Zone6EndPlatformAnchor : MonoBehaviour
    {
        public static Zone6EndPlatformAnchor Instance { get; private set; }

        private void Awake()
        {
            if (Instance == null) Instance = this;
            // Run the hookup here too so a door whose Start() is already queued still sees the platform.
            Hookup();
        }

        private void Start()
        {
            Hookup();
        }

        private void Hookup()
        {
            // Point every KrakenCavesDoor in the scene at this platform if they don't already have one.
            var doors = Object.FindObjectsByType<KrakenCavesDoor>(FindObjectsSortMode.None);
            if (doors == null) return;
            var field = typeof(KrakenCavesDoor).GetField("zone6EndPlatform",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) return;
            foreach (var door in doors)
            {
                if (door == null) continue;
                var current = field.GetValue(door) as Transform;
                if (current == null) field.SetValue(door, transform);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
