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
    /// The runtime bootstrapper spawns one of these as a <see cref="MonoBehaviour"/>; Update picks the portal
    /// once the <see cref="KingOfTheHillArena"/> is up, then the component self-destructs. If the active scene
    /// has no sealed/unused portal at all, we build a brand-new KOTH arch from primitives at a known Overworld
    /// location so the arena is always reachable.
    /// </summary>
    public class KothPortalActivator : MonoBehaviour
    {
        private static readonly Color KothFlash = new Color(1f, 0.65f, 0.15f);
        private static readonly Color KothGold  = new Color(1f, 0.82f, 0.22f);
        private static readonly Color KothCyan  = new Color(0.25f, 0.85f, 1f);
        /// <summary>Fallback location for the self-built KOTH arch if no sealed Overworld portal was found.</summary>
        private static readonly Vector3 FallbackPortalPosition = new Vector3(-6f, 0.1f, 14f);

        private float nextTry;
        private float waitedSince;
        /// <summary>After this many seconds of no portal being adoptable we build our own.</summary>
        private const float BuildFallbackAfterSeconds = 3f;

        private void Update()
        {
            if (Time.time < nextTry) return;
            nextTry = Time.time + 0.5f;

            var arena = KingOfTheHillArena.Instance;
            var system = KingOfTheHillSystem.Instance;
            if (arena == null || system == null) return;
            if (arena.SpawnPad == null) return;

            if (waitedSince <= 0f) waitedSince = Time.time;

            // Pick a sealed portal with no destination. If every portal is already wired, pick a sealed one
            // regardless (so we never silently do nothing on a hand-authored scene).
            var portals = Object.FindObjectsByType<OverworldPortal>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            OverworldPortal picked = null;
            if (portals != null)
            {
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
            }

            if (picked == null)
            {
                // No existing sealed portal yet — give the scene a few seconds to finish building itself,
                // then stand up a dedicated KOTH arch so the arena is always reachable.
                if (Time.time - waitedSince < BuildFallbackAfterSeconds) return;
                picked = BuildFallbackPortal();
                if (picked == null) { Destroy(gameObject); return; }
                Debug.Log("[KothPortalActivator] No sealed Overworld portal found; built a fallback KOTH arch at " + FallbackPortalPosition + ".");
            }

            AdoptPortal(picked, system.StagingSpawnPosition);
            TintArch(picked, KothFlash);
            DressForKoth(picked);
            Debug.Log("[KothPortalActivator] Adopted portal '" + picked.name + "' for King of the Hill.");
            Destroy(gameObject);
        }

        /// <summary>Visually marks any portal adopted (or built) for King of the Hill: a glowing
        /// gold-and-cyan crown-shaped frame, an animated particle swirl centered on the archway, and
        /// a clearly readable floating "KING OF THE HILL" sign above it.</summary>
        private static void DressForKoth(OverworldPortal portal)
        {
            var root = portal.transform;

            // Crown emblem above the arch.
            var crownRoot = new GameObject("KOTH Crown");
            crownRoot.transform.SetParent(root, false);
            crownRoot.transform.localPosition = new Vector3(0f, 2.65f, 0f);

            // Base band.
            MakeEmissivePrim(PrimitiveType.Cylinder, crownRoot.transform,
                new Vector3(0f, 0f, 0f), Quaternion.identity,
                new Vector3(0.55f, 0.08f, 0.55f), KothGold, 1.4f);

            // Spikes.
            for (int i = 0; i < 5; i++)
            {
                float a = (i / 5f) * Mathf.PI * 2f;
                MakeEmissivePrim(PrimitiveType.Cube, crownRoot.transform,
                    new Vector3(Mathf.Cos(a) * 0.3f, 0.22f, Mathf.Sin(a) * 0.3f),
                    Quaternion.LookRotation(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a))),
                    new Vector3(0.1f, 0.4f, 0.1f), KothGold, 1.4f);
            }
            // Central gem (cyan accent).
            MakeEmissivePrim(PrimitiveType.Sphere, crownRoot.transform,
                new Vector3(0f, 0.22f, 0.0f), Quaternion.identity,
                new Vector3(0.22f, 0.22f, 0.22f), KothCyan, 2.0f);

            // Floating "KING OF THE HILL" sign.
            var signRoot = new GameObject("KOTH Floating Sign");
            signRoot.transform.SetParent(root, false);
            signRoot.transform.localPosition = new Vector3(0f, 3.5f, 0f);
            MakeEmissivePrim(PrimitiveType.Cube, signRoot.transform,
                Vector3.zero, Quaternion.identity,
                new Vector3(4.5f, 0.9f, 0.15f), new Color(0.08f, 0.10f, 0.14f), 0.4f);
            var titleGo = new GameObject("Title");
            titleGo.transform.SetParent(signRoot.transform, false);
            titleGo.transform.localPosition = new Vector3(0f, 0f, -0.12f);
            var tm = titleGo.AddComponent<TextMesh>();
            tm.text = "KING OF THE HILL";
            tm.characterSize = 0.14f;
            tm.fontSize = 72;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = KothGold;

            // Animated particle swirl — a small gold+cyan particle system centered on the arch.
            var psGo = new GameObject("KOTH Swirl Particles");
            psGo.transform.SetParent(root, false);
            psGo.transform.localPosition = new Vector3(0f, 1.1f, 0f);
            var ps = psGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = 1.4f;
            main.startSpeed = 0.6f;
            main.startSize = 0.08f;
            main.startColor = new ParticleSystem.MinMaxGradient(KothGold, KothCyan);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 128;
            var emission = ps.emission;
            emission.rateOverTime = 40f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Donut;
            shape.radius = 0.9f;
            shape.donutRadius = 0.1f;
            var vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.orbitalY = new ParticleSystem.MinMaxCurve(90f);
            var psr = psGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                var pm = new Material(Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Standard"));
                psr.sharedMaterial = pm;
            }
        }

        private static void MakeEmissivePrim(PrimitiveType type, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Color color, float emission)
        {
            var g = GameObject.CreatePrimitive(type);
            g.name = type + "_dress";
            var col = g.GetComponent<Collider>(); if (col != null) Destroy(col);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localRotation = rot; g.transform.localScale = scale;
            var r = g.GetComponent<Renderer>();
            if (r != null)
            {
                var m = new Material(r.sharedMaterial != null ? r.sharedMaterial.shader : Shader.Find("Standard"));
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
                if (m.HasProperty("_Color"))     m.SetColor("_Color",     color);
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", color * emission);
                m.EnableKeyword("_EMISSION");
                m.color = color; r.sharedMaterial = m;
            }
        }

        /// <summary>Builds a bare-bones stone archway with a <see cref="OverworldPortal"/> on it, placed in
        /// the Overworld. Returned ready for <see cref="AdoptPortal"/> to flip it on and retarget it.</summary>
        private static OverworldPortal BuildFallbackPortal()
        {
            var root = new GameObject("KOTH Overworld Portal (Fallback)");
            root.transform.position = FallbackPortalPosition;
            // Face the player-spawn (world origin), with a slight tilt up for silhouette.
            var fwd = Vector3.zero - FallbackPortalPosition; fwd.y = 0f;
            root.transform.rotation = fwd.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(fwd.normalized, Vector3.up)
                : Quaternion.identity;

            // Trigger box for OverworldPortal + the OverworldPortal itself (locked until AdoptPortal runs).
            var box = root.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(2.2f, 2.8f, 1.2f);
            box.center = new Vector3(0f, 1.4f, 0f);
            var portal = root.AddComponent<OverworldPortal>();
            var pt = typeof(OverworldPortal);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            // Seal it up front so the trigger never fires before AdoptPortal retargets it.
            SetField(pt, portal, "locked", true, flags);

            // Stone arch: two side pillars + a lintel + an emissive swirl disc.
            Stone(root.transform, new Vector3(-1.0f, 1.1f, 0f), new Vector3(0.28f, 2.2f, 0.4f), new Color(0.35f, 0.37f, 0.44f));
            Stone(root.transform, new Vector3( 1.0f, 1.1f, 0f), new Vector3(0.28f, 2.2f, 0.4f), new Color(0.35f, 0.37f, 0.44f));
            Stone(root.transform, new Vector3( 0.0f, 2.3f, 0f), new Vector3(2.4f, 0.28f, 0.4f), new Color(0.35f, 0.37f, 0.44f));

            // Swirl disc — tinted later by TintArch to the KOTH accent.
            var swirl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            var sc = swirl.GetComponent<Collider>(); if (sc != null) Destroy(sc);
            swirl.name = "Swirl";
            swirl.transform.SetParent(root.transform, false);
            swirl.transform.localPosition = new Vector3(0f, 1.1f, 0f);
            swirl.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            swirl.transform.localScale = new Vector3(1.6f, 0.08f, 1.6f);
            var sr = swirl.GetComponent<Renderer>();
            if (sr != null)
            {
                var mat = new Material(sr.sharedMaterial != null ? sr.sharedMaterial.shader : Shader.Find("Standard"));
                var tint = KothFlash;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
                if (mat.HasProperty("_Color"))     mat.SetColor("_Color",     tint);
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", tint * 1.8f);
                mat.EnableKeyword("_EMISSION");
                mat.color = tint;
                sr.sharedMaterial = mat;
            }

            // Expose the swirl to OverworldPortal's rotation driver.
            SetField(pt, portal, "swirlLayers", new Transform[] { swirl.transform }, flags);

            // Audio source so the portal hum comes to life once the portal is unlocked.
            var audio = root.AddComponent<AudioSource>();
            audio.spatialBlend = 1f;
            audio.volume = 0.35f;
            audio.loop = true;
            audio.playOnAwake = false;
            SetField(pt, portal, "humSource", audio, flags);

            return portal;
        }

        private static void Stone(Transform parent, Vector3 pos, Vector3 scale, Color c)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = "ArchStone";
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            var r = g.GetComponent<Renderer>();
            if (r != null)
            {
                var m = new Material(r.sharedMaterial != null ? r.sharedMaterial.shader : Shader.Find("Standard"));
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Color"))     m.SetColor("_Color",     c);
                m.color = c;
                r.sharedMaterial = m;
            }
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
