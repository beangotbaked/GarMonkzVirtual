namespace GarMonkz.KingOfTheHill
{
    using System.Reflection;
    using GarMonkz.Overworld;
    using UnityEngine;

    /// <summary>
    /// Finds the first sealed <see cref="OverworldPortal"/> in the scene that has no destination (one of the
    /// "???" placeholder archways committed in Main.unity) and claims it for King of the Hill: unlocks it,
    /// retargets it to the arena spawn pad, renames the sign to KING OF THE HILL and tints the swirl.
    ///
    /// The runtime bootstrapper spawns one of these as a <see cref="MonoBehaviour"/>; Awake picks the portal
    /// once the <see cref="KingOfTheHillArena"/> is up, then the component self-destructs.
    /// </summary>
    public class KothPortalActivator : MonoBehaviour
    {
        private static readonly Color KothFlash = new Color(1f, 0.65f, 0.15f);
        private float nextTry;

        private void Update()
        {
            if (Time.time < nextTry) return;
            nextTry = Time.time + 0.5f;

            var arena = KingOfTheHillArena.Instance;
            var system = KingOfTheHillSystem.Instance;
            if (arena == null || system == null) return;
            if (arena.SpawnPad == null) return;

            // Pick a sealed portal with no destination. If every portal is already wired, pick a sealed one
            // regardless (so we never silently do nothing on a hand-authored scene).
            var portals = Object.FindObjectsByType<OverworldPortal>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (portals == null || portals.Length == 0) return;

            OverworldPortal picked = null;
            foreach (var p in portals)
            {
                if (p == null) continue;
                if (!p.Locked) continue;
                if (p.Destination != null) continue;
                picked = p; break;
            }
            if (picked == null)
            {
                foreach (var p in portals)
                {
                    if (p == null) continue;
                    if (p.Locked) { picked = p; break; }
                }
            }
            if (picked == null) { Destroy(gameObject); return; }

            AdoptPortal(picked, system.StagingSpawnPosition);
            TintArch(picked, KothFlash);
            Debug.Log("[KothPortalActivator] Adopted portal '" + picked.name + "' for King of the Hill.");
            Destroy(gameObject);
        }

        private static void AdoptPortal(OverworldPortal p, Vector3 target)
        {
            var dest = new GameObject("KOTH Portal Destination");
            dest.transform.position = target;
            // Parent under the arena so the destination follows if the arena is ever rebuilt.
            if (KingOfTheHillArena.Instance != null) dest.transform.SetParent(KingOfTheHillArena.Instance.transform, worldPositionStays: true);

            var t = typeof(OverworldPortal);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            SetField(t, p, "locked", false, flags);
            SetField(t, p, "destination", dest.transform, flags);
            SetField(t, p, "destinationName", "KING OF THE HILL", flags);
            SetField(t, p, "flashColor", KothFlash, flags);

            // Re-run Awake's audio setup so the hum starts (the portal was built in a locked state).
            var awake = t.GetMethod("Awake", flags);
            if (awake != null) awake.Invoke(p, null);
        }

        private static void TintArch(OverworldPortal p, Color c)
        {
            // Tint every Renderer under the portal that looks like a swirl/accent (any MeshRenderer whose
            // material has an _EmissionColor) toward the KOTH accent. Stone/base materials without emission
            // are left alone so the arch still reads as stone.
            foreach (var r in p.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r.sharedMaterial == null) continue;
                var m = r.sharedMaterial;
                if (!m.HasProperty("_EmissionColor")) continue;
                var instance = new Material(m);
                instance.SetColor("_EmissionColor", c * 2.2f);
                instance.EnableKeyword("_EMISSION");
                if (instance.HasProperty("_BaseColor")) instance.SetColor("_BaseColor", c * 0.8f);
                if (instance.HasProperty("_Color"))     instance.SetColor("_Color",     c * 0.8f);
                r.sharedMaterial = instance;
            }
        }

        private static void SetField(System.Type t, object instance, string name, object value, BindingFlags flags)
        {
            var f = t.GetField(name, flags);
            if (f != null) f.SetValue(instance, value);
        }
    }
}
