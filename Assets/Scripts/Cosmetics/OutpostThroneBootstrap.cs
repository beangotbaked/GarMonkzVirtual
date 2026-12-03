namespace GarMonkz.Cosmetics
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// At scene start, finds exactly ONE of the Cosmetic Outpost's extra floating islands and places the
    /// <see cref="FloatingIslandThrone"/> on it. Guarantees no other island gets a chair (singleton check) and keeps
    /// the throne reachable by the boardwalks the outpost already builds between islands.
    ///
    /// Robustness:
    ///   - The eligible island is looked up by (a) an exact name from <see cref="islandName"/> /
    ///     <see cref="fallbackIslands"/>, then (b) a loose "contains Island (except forbidden)" sweep near the
    ///     known Cosmetics Outpost coordinates — so a scene that was never re-authored with the expected names
    ///     still gets a chair.
    ///   - Once an island transform is picked, a downward raycast from well above it finds the true top surface
    ///     of its mesh colliders and the chair is seated flush there. If no collider is found we fall back to the
    ///     renderer bounds so the chair never floats or clips inside the island.
    ///   - If no island at all is reachable, a dedicated 6 m floating disc is built at the Cosmetics Outpost
    ///     fallback coordinates and the chair is placed on top of it, so the feature is never silently missing.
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

        [Tooltip("Substring hints used by the loose island sweep when none of the expected names match.")]
        [SerializeField] private string[] looseIslandHints = { "Island", "Isle", "Knoll" };

        [Header("Placement")]
        [Tooltip("Local-space offset above the island root at which the throne is placed (used only when no top surface can be raycast).")]
        [SerializeField] private Vector3 placementOffset = new Vector3(0f, 0.2f, 0f);

        [Tooltip("Facing direction of the throne: 0 = +Z, 90 = +X, etc. (yaw degrees, local to the island).")]
        [SerializeField] private float facingYaw = 180f;

        [Tooltip("Scale applied to the FloatingIslandThrone root.")]
        [SerializeField] private float throneScale = 1.0f;

        [Tooltip("World-space coordinates to build a fallback floating island at if no island is reachable (mirrors TeleportDestinationAnchor.FallbackFor for CosmeticsOutpost).")]
        [SerializeField] private Vector3 fallbackIslandPosition = new Vector3(45f, 4f, 0f);

        private void Start()
        {
            if (FloatingIslandThrone.Instance != null) return; // already placed by the scene

            var island = FindIsland();
            if (island == null)
            {
                island = BuildFallbackIsland();
                Debug.LogWarning("[OutpostThroneBootstrap] No eligible floating island found; built a fallback island at " + fallbackIslandPosition + ".", this);
            }

            PlaceThroneFlush(island);
        }

        /// <summary>Returns the first allowed island (by name or loose hint) that exists in the scene. Never returns a forbidden one.</summary>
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

            // Loose sweep — look for any transform whose name contains one of the hints and isn't forbidden.
            // Pick the one closest to the known Cosmetics Outpost coordinates so we don't grab an unrelated
            // object called "Island" from somewhere else in the world.
            Transform best = null;
            float bestDist = float.MaxValue;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t == null) continue;
                var nm = t.name;
                if (string.IsNullOrEmpty(nm)) continue;
                if (!IsAllowed(nm)) continue;
                if (!NameMatchesHint(nm)) continue;
                float d = (t.position - fallbackIslandPosition).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = t; }
            }
            return best;
        }

        private bool NameMatchesHint(string nm)
        {
            if (looseIslandHints == null) return false;
            foreach (var h in looseIslandHints)
            {
                if (string.IsNullOrEmpty(h)) continue;
                if (nm.IndexOf(h, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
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

        /// <summary>Seats the throne flush on the top surface of <paramref name="island"/>'s geometry.
        /// Uses a downward raycast against the island's own colliders first, then falls back to combined
        /// renderer bounds so the chair always sits flat on the island floor and never hovers.</summary>
        private void PlaceThroneFlush(Transform island)
        {
            var go = new GameObject("Floating Island Throne");
            go.transform.SetParent(island, worldPositionStays: false);
            go.transform.localRotation = Quaternion.AngleAxis(facingYaw, Vector3.up);
            go.transform.localScale = Vector3.one * throneScale;

            // Resolve the world-space top surface of the island.
            Vector3 topWorld;
            if (TryRaycastTop(island, out topWorld))
            {
                go.transform.position = topWorld;
            }
            else if (TryBoundsTop(island, out topWorld))
            {
                go.transform.position = topWorld;
            }
            else
            {
                // Last resort: honour the inspector offset above the island root.
                go.transform.localPosition = placementOffset;
            }

            go.AddComponent<FloatingIslandThrone>();
        }

        private static bool TryRaycastTop(Transform island, out Vector3 point)
        {
            point = default;
            // Scan every collider under the island and pick the one with the highest top, so the chair never
            // falls through into a sub-mesh underneath.
            var cols = island.GetComponentsInChildren<Collider>(includeInactive: true);
            if (cols == null || cols.Length == 0) return false;
            float bestY = float.NegativeInfinity;
            Vector3 best = default;
            var origin = island.position + Vector3.up * 50f;
            foreach (var c in cols)
            {
                if (c == null) continue;
                // Raycast straight down against this specific collider (so we don't hit scene geometry above it).
                var ray = new Ray(origin, Vector3.down);
                if (c.Raycast(ray, out var hit, 200f))
                {
                    if (hit.point.y > bestY) { bestY = hit.point.y; best = hit.point; }
                }
            }
            if (!float.IsNegativeInfinity(bestY)) { point = best; return true; }
            return false;
        }

        private static bool TryBoundsTop(Transform island, out Vector3 point)
        {
            point = default;
            var renderers = island.GetComponentsInChildren<Renderer>(includeInactive: true);
            if (renderers == null || renderers.Length == 0) return false;
            bool haveBounds = false;
            Bounds union = default;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                if (!haveBounds) { union = r.bounds; haveBounds = true; }
                else union.Encapsulate(r.bounds);
            }
            if (!haveBounds) return false;
            point = new Vector3(island.position.x, union.max.y, island.position.z);
            return true;
        }

        /// <summary>Builds a flat floating island disc with a solid walkable collider and returns its transform.
        /// Used as a last-resort anchor so the Cosmetics Outpost throne is always present on Quest builds.</summary>
        private Transform BuildFallbackIsland()
        {
            var root = new GameObject("CosmeticsOutpost Fallback Island");
            root.transform.position = fallbackIslandPosition;

            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "IslandTop";
            disc.transform.SetParent(root.transform, false);
            disc.transform.localPosition = new Vector3(0f, 0f, 0f);
            disc.transform.localScale = new Vector3(6f, 0.4f, 6f);
            var r = disc.GetComponent<Renderer>();
            if (r != null)
            {
                var m = new Material(r.sharedMaterial != null ? r.sharedMaterial.shader : Shader.Find("Standard"));
                var grass = new Color(0.36f, 0.58f, 0.3f);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", grass);
                if (m.HasProperty("_Color"))     m.SetColor("_Color",     grass);
                m.color = grass;
                r.sharedMaterial = m;
            }

            // Rocky underside so the island reads as "floating" from below.
            var under = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            under.name = "IslandUnderside";
            var uc = under.GetComponent<Collider>(); if (uc != null) Destroy(uc);
            under.transform.SetParent(root.transform, false);
            under.transform.localPosition = new Vector3(0f, -0.9f, 0f);
            under.transform.localScale = new Vector3(5.6f, 2.0f, 5.6f);
            var ur = under.GetComponent<Renderer>();
            if (ur != null)
            {
                var m = new Material(ur.sharedMaterial != null ? ur.sharedMaterial.shader : Shader.Find("Standard"));
                var rock = new Color(0.32f, 0.3f, 0.28f);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", rock);
                if (m.HasProperty("_Color"))     m.SetColor("_Color",     rock);
                m.color = rock;
                ur.sharedMaterial = m;
            }

            return root.transform;
        }
    }
}
