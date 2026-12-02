namespace GarMonkz.Cosmetics
{
    using UnityEngine;

    /// <summary>
    /// At scene start, finds exactly ONE of the Cosmetic Outpost's extra floating islands and places the
    /// <see cref="FloatingIslandThrone"/> on it. Guarantees no other island gets a chair (singleton check) and keeps
    /// the throne reachable by the boardwalks the outpost already builds between islands.
    ///
    /// Attach this to any persistent GameObject in the Outpost scene — it has no inspector requirements.
    /// </summary>
    public class OutpostThroneBootstrap : MonoBehaviour
    {
        [Header("Island targeting")]
        [Tooltip("Name of the island transform to seat the throne on. Must be one of the three EXTRA islands, not the Main Island.")]
        [SerializeField] private string islandName = "Oak Knoll (North)";

        [Tooltip("Fallback island names tried in order if the first one is missing.")]
        [SerializeField] private string[] fallbackIslands = { "Lantern Isle (East)", "Blossom Isle (West)" };

        [Tooltip("Island name(s) that must NEVER receive a chair (the Main Island is the gazebo / mirror / panel hub).")]
        [SerializeField] private string[] forbiddenIslands = { "Main Island" };

        [Header("Placement")]
        [Tooltip("Local-space offset above the island root at which the throne is placed.")]
        [SerializeField] private Vector3 placementOffset = new Vector3(0f, 0.2f, 0f);

        [Tooltip("Facing direction of the throne: 0 = +Z, 90 = +X, etc. (yaw degrees, local to the island).")]
        [SerializeField] private float facingYaw = 180f;

        [Tooltip("Scale applied to the FloatingIslandThrone root.")]
        [SerializeField] private float throneScale = 1.0f;

        private void Start()
        {
            if (FloatingIslandThrone.Instance != null) return; // already placed by the scene

            var island = FindIsland();
            if (island == null)
            {
                Debug.LogWarning("[OutpostThroneBootstrap] No eligible extra floating island found; skipping throne.", this);
                return;
            }

            var go = new GameObject("Floating Island Throne");
            go.transform.SetParent(island, false);
            go.transform.localPosition = placementOffset;
            go.transform.localRotation = Quaternion.AngleAxis(facingYaw, Vector3.up);
            go.transform.localScale = Vector3.one * throneScale;
            go.AddComponent<FloatingIslandThrone>();
        }

        /// <summary>Returns the first allowed island (by name) that exists in the scene. Never returns a forbidden one.</summary>
        private Transform FindIsland()
        {
            if (IsAllowed(islandName))
            {
                var t = FindByName(islandName);
                if (t != null) return t;
            }
            if (fallbackIslands != null)
            {
                foreach (var name in fallbackIslands)
                {
                    if (!IsAllowed(name)) continue;
                    var t = FindByName(name);
                    if (t != null) return t;
                }
            }
            return null;
        }

        private bool IsAllowed(string name)
        {
            if (forbiddenIslands == null) return true;
            foreach (var b in forbiddenIslands)
                if (!string.IsNullOrEmpty(b) && string.Equals(b, name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
            return true;
        }

        private static Transform FindByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t != null && t.name == name) return t;
            return null;
        }
    }
}
