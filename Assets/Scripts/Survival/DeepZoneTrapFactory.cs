namespace GarMonkz.Survival
{
    using System.Collections.Generic;
    using GarMonkz.Mining;
    using UnityEngine;

    /// <summary>
    /// Builds <see cref="DeepZoneTrap"/> instances procedurally from Unity primitives — no prefab needed. Each
    /// factory call returns a ready-to-play trap GameObject rooted at <paramref name="worldPosition"/>; the trap's
    /// visual body is always a child of that root so the motion drives the body while the root stays put. Every
    /// trap is depth-anchored (its retracted rest sits a hair below the floor, not above it) so lava pistons,
    /// spike logs and crystal saws emerge seamlessly from the rock face.
    ///
    /// Zones 4-6 and the Kraken Caves consume this factory through <see cref="ScatterInBounds"/>, which randomly
    /// picks trap kinds and drops them around a cuboid region. The number and density are tuned per caller.
    /// </summary>
    public static class DeepZoneTrapFactory
    {
        private static readonly Color MagmaEmissive   = new Color(1.0f, 0.42f, 0.10f);
        private static readonly Color CrystalEmissive = new Color(0.55f, 0.95f, 1.00f);
        private static readonly Color SpikeTint       = new Color(0.22f, 0.22f, 0.26f);

        // ---------------------------------------------------- public API

        /// <summary>
        /// Scatters <paramref name="count"/> deep-zone traps randomly inside a cuboid defined by
        /// <paramref name="worldCenter"/> + <paramref name="size"/>. Each trap is dropped to the nearest static
        /// surface below it (so spike logs hang just above a shelf, saws stand on the floor, magma crushers
        /// emerge from the rock). <paramref name="parent"/> can be any Transform — a null parent leaves the
        /// traps rooted at the scene root.
        /// </summary>
        public static int ScatterInBounds(Vector3 worldCenter, Vector3 size, int count, System.Random rng, Transform parent = null, float minSpacing = 3.5f)
        {
            if (count <= 0) return 0;
            int placed = 0;
            var picked = new List<Vector3>(count);
            int attempts = count * 8;
            for (int i = 0; i < attempts && placed < count; i++)
            {
                float x = ((float)rng.NextDouble() - 0.5f) * (size.x - 4f);
                float z = ((float)rng.NextDouble() - 0.5f) * (size.z - 4f);
                float yStart = worldCenter.y + size.y * 0.5f - 0.5f;
                var probeFrom = new Vector3(worldCenter.x + x, yStart, worldCenter.z + z);
                if (!Physics.Raycast(probeFrom, Vector3.down, out var hit, size.y + 4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                var pos = hit.point;
                bool tooClose = false;
                foreach (var p in picked) if ((p - pos).sqrMagnitude < minSpacing * minSpacing) { tooClose = true; break; }
                if (tooClose) continue;
                picked.Add(pos);

                var kind = (DeepZoneTrapKind)(rng.Next(0, 3));
                float yaw = (float)rng.NextDouble() * 360f;
                BuildAt(kind, pos, Quaternion.Euler(0f, yaw, 0f), parent);
                placed++;
            }
            return placed;
        }

        /// <summary>Builds a single trap at <paramref name="worldPosition"/> with the given facing.</summary>
        public static DeepZoneTrap BuildAt(DeepZoneTrapKind kind, Vector3 worldPosition, Quaternion rotation, Transform parent)
        {
            var root = new GameObject("DeepZoneTrap_" + kind);
            root.transform.SetParent(parent, worldPositionStays: false);
            root.transform.SetPositionAndRotation(worldPosition, rotation);

            switch (kind)
            {
                case DeepZoneTrapKind.RotatingSpikeLog:  return BuildSpikeLog(root);
                case DeepZoneTrapKind.SpinningCrystalSaw: return BuildCrystalSaw(root);
                case DeepZoneTrapKind.PistonMagmaCrusher: default: return BuildPistonCrusher(root);
            }
        }

        // ---------------------------------------------------- builders

        private static DeepZoneTrap BuildSpikeLog(GameObject root)
        {
            // The log hangs above the floor with its pivot centred, so even when it spins the barrel doesn't
            // clip into the rock. We lift the pivot by ~logLength*0.5 + a small margin.
            const float length = 2.6f;
            const float radius = 0.36f;

            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, radius + 0.4f, 0f);

            // Barrel
            var barrel = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            barrel.name = "Barrel";
            barrel.transform.SetParent(body.transform, false);
            barrel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f); // lie on its side (local Y → world X)
            barrel.transform.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);
            PaintUnlit(barrel, SpikeTint, Color.black);

            // Spikes studding the barrel.
            int rings = 5;
            int perRing = 6;
            for (int r = 0; r < rings; r++)
            {
                float u = (r + 0.5f) / rings;
                float localAlongAxis = Mathf.Lerp(-length * 0.5f + 0.2f, length * 0.5f - 0.2f, u);
                for (int s = 0; s < perRing; s++)
                {
                    float ang = (s / (float)perRing) * Mathf.PI * 2f + r * 0.4f;
                    var spike = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    spike.name = "Spike";
                    spike.transform.SetParent(body.transform, false);
                    // Place around the barrel's local X axis (the barrel's long axis is world X after the 90° roll above,
                    // but we place spikes in the body's local space so they orbit with the spin).
                    var dir = new Vector3(0f, Mathf.Sin(ang), Mathf.Cos(ang));
                    spike.transform.localPosition = new Vector3(localAlongAxis, 0f, 0f) + dir * radius * 0.9f;
                    spike.transform.localRotation = Quaternion.LookRotation(dir, Vector3.up);
                    spike.transform.localScale = new Vector3(0.08f, 0.08f, 0.45f);
                    PaintUnlit(spike, Color.black, new Color(0.15f, 0.15f, 0.18f));
                }
            }

            MakeDamageColliders(body);

            var trap = root.AddComponent<DeepZoneTrap>();
            ConfigureCommon(trap, DeepZoneTrapKind.RotatingSpikeLog, body.transform);
            ConfigureRotationAxis(trap, Vector3.right, 140f);
            return trap;
        }

        private static DeepZoneTrap BuildCrystalSaw(GameObject root)
        {
            const float discRadius = 0.85f;
            const float thickness = 0.10f;

            // Mounting stub sunk into the floor + visible post.
            var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.name = "Post";
            post.transform.SetParent(root.transform, false);
            post.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            post.transform.localScale = new Vector3(0.18f, 0.5f, 0.18f);
            PaintUnlit(post, new Color(0.18f, 0.18f, 0.2f), Color.black);
            Object.Destroy(post.GetComponent<Collider>()); // visual only

            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 1.0f, 0f);
            // Rotate the body 90° around world X so its local Y axis points along world Z. That turns the
            // flat cylinder into a vertical saw blade standing up, and lets the trap spin around its own
            // local Y like a circular saw rather than rolling like a wheel.
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // The disc itself.
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "Disc";
            disc.transform.SetParent(body.transform, false);
            disc.transform.localScale = new Vector3(discRadius * 2f, thickness, discRadius * 2f);
            PaintUnlit(disc, new Color(0.65f, 0.85f, 1f), CrystalEmissive);

            // Teeth around the edge (in body-local XZ, i.e. the disc's own plane).
            int teeth = 14;
            for (int i = 0; i < teeth; i++)
            {
                float ang = (i / (float)teeth) * Mathf.PI * 2f;
                var tooth = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tooth.name = "Tooth";
                tooth.transform.SetParent(body.transform, false);
                var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                tooth.transform.localPosition = dir * (discRadius + 0.05f);
                tooth.transform.localRotation = Quaternion.LookRotation(dir, Vector3.up);
                tooth.transform.localScale = new Vector3(0.12f, thickness, 0.28f);
                PaintUnlit(tooth, new Color(0.95f, 1f, 1f), CrystalEmissive);
            }

            MakeDamageColliders(body);

            var trap = root.AddComponent<DeepZoneTrap>();
            ConfigureCommon(trap, DeepZoneTrapKind.SpinningCrystalSaw, body.transform);
            // Spin around the body's local Y — after the body's 90° X roll that axis is world Z, so the
            // saw blade spins on its own axis like a real circular saw instead of rolling.
            ConfigureRotationAxis(trap, Vector3.up, 420f);
            return trap;
        }

        private static DeepZoneTrap BuildPistonCrusher(GameObject root)
        {
            const float pistonRadius = 0.55f;
            const float pistonHeight = 1.4f;

            // A hollow stone collar sitting flush with the floor so the piston emerges straight out of the rock.
            var collar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            collar.name = "FloorCollar";
            collar.transform.SetParent(root.transform, false);
            collar.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            collar.transform.localScale = new Vector3(pistonRadius * 2.4f, 0.08f, pistonRadius * 2.4f);
            PaintUnlit(collar, new Color(0.22f, 0.18f, 0.18f), new Color(0.4f, 0.1f, 0.0f));
            Object.Destroy(collar.GetComponent<Collider>()); // decoration only

            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            // The rest position is BELOW the collar — the trap script moves it up through the collar each stroke.
            body.transform.localPosition = new Vector3(0f, -pistonHeight * 0.5f, 0f);

            // Lower lava core.
            var core = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            core.name = "Core";
            core.transform.SetParent(body.transform, false);
            core.transform.localPosition = Vector3.zero;
            core.transform.localScale = new Vector3(pistonRadius * 1.6f, pistonHeight * 0.5f, pistonRadius * 1.6f);
            PaintUnlit(core, new Color(1f, 0.5f, 0.15f), MagmaEmissive);

            // Upper stone cap (the crushing head).
            var cap = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cap.name = "Head";
            cap.transform.SetParent(body.transform, false);
            cap.transform.localPosition = new Vector3(0f, pistonHeight * 0.5f - 0.1f, 0f);
            cap.transform.localScale = new Vector3(pistonRadius * 2.3f, 0.35f, pistonRadius * 2.3f);
            PaintUnlit(cap, new Color(0.24f, 0.22f, 0.22f), new Color(0.6f, 0.15f, 0.05f));

            MakeDamageColliders(body);

            var trap = root.AddComponent<DeepZoneTrap>();
            ConfigureCommon(trap, DeepZoneTrapKind.PistonMagmaCrusher, body.transform);
            // Piston axis = local Up; stroke = pistonHeight; retracted rest below the floor.
            ConfigurePiston(trap, Vector3.up, pistonHeight * 1.1f, Random.Range(2.4f, 3.6f), Random.Range(0f, 1f), -pistonHeight);
            return trap;
        }

        // ---------------------------------------------------- shared helpers

        private static void MakeDamageColliders(GameObject body)
        {
            foreach (var c in body.GetComponentsInChildren<Collider>(true))
            {
                if (c == null) continue;
                c.isTrigger = true;
                var relay = c.gameObject.GetComponent<DeepZoneTrapRelay>();
                if (relay == null) relay = c.gameObject.AddComponent<DeepZoneTrapRelay>();
                // Owner wired after the DeepZoneTrap is added (ConfigureCommon takes care of it).
            }
        }

        private static void ConfigureCommon(DeepZoneTrap trap, DeepZoneTrapKind kind, Transform body)
        {
            // Private serialized fields are not for the outside world — we set them with reflection so the factory
            // can build a trap without exposing every tuning knob as a public property. This keeps DeepZoneTrap's
            // inspector exactly the same as an authored prefab's.
            SetField(trap, "kind", kind);
            SetField(trap, "bodyTransform", body);

            // Collect damage colliders from the body for the trap's inspector-visible slot.
            var cols = body.GetComponentsInChildren<Collider>(true);
            SetField(trap, "damageColliders", cols);
            foreach (var c in cols)
            {
                var relay = c.gameObject.GetComponent<DeepZoneTrapRelay>();
                if (relay != null) relay.Owner = trap;
            }
        }

        private static void ConfigureRotationAxis(DeepZoneTrap trap, Vector3 axis, float degreesPerSecond)
        {
            SetField(trap, "rotationAxis", axis);
            SetField(trap, "degreesPerSecond", degreesPerSecond);
        }

        private static void ConfigurePiston(DeepZoneTrap trap, Vector3 axis, float stroke, float period, float phase, float restLocalY)
        {
            SetField(trap, "pistonAxis", axis);
            SetField(trap, "pistonStroke", stroke);
            SetField(trap, "pistonPeriod", period);
            SetField(trap, "pistonPhase", phase);
            SetField(trap, "restLocalY", restLocalY);
        }

        private static void SetField(object target, string name, object value)
        {
            var f = target.GetType().GetField(name,
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Public);
            if (f != null) f.SetValue(target, value);
        }

        // Shared unlit material so each trap doesn't allocate its own (and so colours work on Quest without lights).
        private static Material unlitShared;
        private static Material UnlitShared
        {
            get
            {
                if (unlitShared == null)
                {
                    // Try URP Unlit first (this project uses URP on Quest), then plain Unlit/Color, then the
                    // default Standard. Shader.Find can return null in a built player if a shader isn't
                    // included — but on URP + Standard builds at least one of these is guaranteed.
                    var shader = Shader.Find("Universal Render Pipeline/Unlit")
                              ?? Shader.Find("Unlit/Color")
                              ?? Shader.Find("Standard");
                    if (shader != null) unlitShared = new Material(shader);
                }
                return unlitShared;
            }
        }

        private static void PaintUnlit(GameObject go, Color color, Color emissive)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            var mat = UnlitShared;
            if (mat != null) r.sharedMaterial = mat;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            if (emissive.maxColorComponent > 0.0001f)
            {
                block.SetColor("_EmissionColor", emissive);
            }
            r.SetPropertyBlock(block);
        }
    }
}
