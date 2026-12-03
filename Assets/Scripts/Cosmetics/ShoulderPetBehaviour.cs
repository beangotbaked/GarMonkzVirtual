namespace GarMonkz.Cosmetics
{
    using UnityEngine;

    /// <summary>
    /// Procedural shoulder pet that perches on the player avatar's right shoulder. Builds its own
    /// geometry at runtime (no prefab needed) for two pet types: Mini Crystal Golem and Baby Kraken.
    /// Runs lively idle animations: gentle bobbing/breathing, head-look-around, and an excited burst
    /// when the player launches upward (jump) or when <see cref="TriggerMineReaction"/> is called
    /// from a mining hit. Networked avatars share the same code path — the pet ID is replicated by
    /// <see cref="GarMonkz.Networking.NetworkGorillaAppearance"/> so all clients see your pet.
    /// </summary>
    public class ShoulderPetBehaviour : MonoBehaviour
    {
        public enum PetType { None = 0, CrystalGolem = 1, BabyKraken = 2 }

        /// <summary>
        /// Layer to apply to all pet renderers. Set by GorillaAvatarVisual before calling SetPet so the
        /// local-avatar path keeps the pet on the LocalAvatar layer (mirror-only, never blocks VR camera).
        /// </summary>
        public int targetLayer = 0;

        private PetType currentType = PetType.None;
        private Transform petRoot;
        private Transform petHead;
        private Light petGlow;

        // Procedural animation state
        private float bobPhase;
        private float lookPhase;
        private float excitedTimer;

        // Jump detection
        private Rigidbody playerBody;
        private float lastYVel;
        private bool playerBodySearched;

        // Static mine-reaction signal (any script can call TriggerMineReaction)
        private static bool s_mineReactionPending;
        public static void TriggerMineReaction() => s_mineReactionPending = true;

        // ------------------------------------------------------------------ public API

        public void SetPet(int id)
        {
            var type = (PetType)Mathf.Clamp(id, 0, 2);
            if (type == currentType) return;
            currentType = type;

            if (petRoot != null) { Destroy(petRoot.gameObject); petRoot = null; petHead = null; petGlow = null; }

            gameObject.SetActive(type != PetType.None);
            if (type == PetType.None) return;

            petRoot = new GameObject("PetRoot").transform;
            petRoot.SetParent(transform, false);
            petRoot.localPosition = Vector3.zero;

            if (type == PetType.CrystalGolem) BuildGolem();
            else if (type == PetType.BabyKraken) BuildKraken();

            // Propagate the target layer to every renderer we just created.
            if (targetLayer != 0 && petRoot != null)
                SetLayerRecursive(petRoot.gameObject, targetLayer);
        }

        // ------------------------------------------------------------------ mesh builders

        private void BuildGolem()
        {
            // Chunky stone body sphere
            var body = MakePrimitive(PrimitiveType.Sphere, petRoot, Vector3.zero, Vector3.one * 0.12f,
                                     new Color(0.5f, 0.55f, 0.62f));

            // Head (smaller sphere on top)
            petHead = new GameObject("GolemHead").transform;
            petHead.SetParent(petRoot, false);
            petHead.localPosition = new Vector3(0f, 0.1f, 0f);
            MakePrimitive(PrimitiveType.Sphere, petHead, Vector3.zero, Vector3.one * 0.09f,
                          new Color(0.48f, 0.52f, 0.58f));

            // Two glowing eyes on the head
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? 0.025f : -0.025f;
                MakePrimitive(PrimitiveType.Cube, petHead,
                              new Vector3(s, 0.01f, 0.04f), Vector3.one * 0.015f,
                              new Color(0.3f, 1f, 0.95f), emissiveIntensity: 3f);
            }

            // Three crystal shards embedded in the body
            for (int i = 0; i < 3; i++)
            {
                float ang = i * 120f * Mathf.Deg2Rad;
                var shardGo = MakePrimitive(PrimitiveType.Cube, petRoot,
                    new Vector3(Mathf.Cos(ang) * 0.065f, 0.01f + i * 0.02f, Mathf.Sin(ang) * 0.065f),
                    new Vector3(0.028f, 0.055f, 0.028f),
                    new Color(0.3f, 1f, 0.95f), emissiveIntensity: 2f);
                shardGo.transform.localRotation = Quaternion.Euler(0f, i * 40f, 15f);
            }

            // Glow light
            petGlow = AddGlow(petRoot, Vector3.zero, new Color(0.3f, 1f, 0.95f), 0.6f, 0.9f);
        }

        private void BuildKraken()
        {
            // Bulbous body mass
            MakePrimitive(PrimitiveType.Sphere, petRoot,
                          new Vector3(0f, 0.02f, 0f), new Vector3(0.11f, 0.09f, 0.11f),
                          new Color(0.2f, 0.15f, 0.45f));

            // Elongated mantle (top)
            var mantleGo = MakePrimitive(PrimitiveType.Sphere, petRoot,
                           new Vector3(0f, 0.09f, 0f), new Vector3(0.08f, 0.12f, 0.08f),
                           new Color(0.18f, 0.12f, 0.4f));
            petHead = mantleGo.transform;

            // Glowing red eyes on the mantle
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? 0.025f : -0.025f;
                MakePrimitive(PrimitiveType.Sphere, petHead,
                              new Vector3(s, 0f, 0.04f), Vector3.one * 0.018f,
                              new Color(1f, 0.1f, 0.2f), emissiveIntensity: 4f);
            }

            // Five small tentacles fanning out below the body
            for (int i = 0; i < 5; i++)
            {
                float ang = (i / 5f) * Mathf.PI * 2f;
                float r = 0.065f;
                var tentGo = MakePrimitive(PrimitiveType.Capsule, petRoot,
                    new Vector3(Mathf.Cos(ang) * r, -0.03f, Mathf.Sin(ang) * r),
                    new Vector3(0.016f, 0.042f, 0.016f),
                    new Color(0.22f, 0.17f, 0.5f));
                tentGo.transform.localRotation = Quaternion.Euler(20f + i * 4f, ang * Mathf.Rad2Deg, 0f);
            }

            // Glow light
            petGlow = AddGlow(petRoot, new Vector3(0f, 0.05f, 0f), new Color(0.4f, 0.2f, 0.9f), 0.5f, 0.8f);
        }

        // ------------------------------------------------------------------ animation

        private void Update()
        {
            if (petRoot == null || currentType == PetType.None) return;

            float dt = Time.deltaTime;
            bobPhase  += dt * 1.4f;
            lookPhase += dt * 0.55f;

            // Lazy player-body lookup for jump detection (only local player has the rig).
            if (!playerBodySearched)
            {
                playerBodySearched = true;
                var p = GorillaLocomotion.Player.Instance;
                if (p != null) playerBody = p.GetComponent<Rigidbody>();
            }

            // Detect fast upward launch (jump / strong arm push).
            if (playerBody != null)
            {
                float yv = playerBody.linearVelocity.y;
                if (yv - lastYVel > 2.2f) excitedTimer = 0.9f;
                lastYVel = yv;
            }

            // Mine reaction signal.
            if (s_mineReactionPending) { s_mineReactionPending = false; excitedTimer = 0.65f; }

            if (excitedTimer > 0f) excitedTimer -= dt;
            bool excited = excitedTimer > 0f;

            // Bob / breathe
            float bobSpeed = excited ? 7f : 1.4f;
            float bobAmp   = excited ? 0.014f : 0.005f;
            petRoot.localPosition = new Vector3(0f, Mathf.Sin(bobPhase * bobSpeed) * bobAmp, 0f);

            // Breathing scale pulse
            float breathScale = 1f + Mathf.Sin(bobPhase * (excited ? 5f : 0.9f)) * (excited ? 0.065f : 0.025f);
            petRoot.localScale = Vector3.one * breathScale;

            // Head look-around — slow sinusoidal yaw+pitch
            if (petHead != null)
            {
                float yaw   = Mathf.Sin(lookPhase) * (excited ? 40f : 22f);
                float pitch = Mathf.Sin(lookPhase * 0.7f + 1.1f) * (excited ? 18f : 10f);
                petHead.localRotation = Quaternion.Euler(pitch, yaw, 0f);
            }

            // Glow pulse
            if (petGlow != null)
            {
                float glowBase = excited ? 1.1f : 0.6f;
                petGlow.intensity = glowBase + Mathf.Sin(bobPhase * (excited ? 9f : 2.2f)) * 0.18f;
            }
        }

        // ------------------------------------------------------------------ helpers

        private static GameObject MakePrimitive(PrimitiveType prim, Transform parent,
            Vector3 localPos, Vector3 localScale, Color color, float emissiveIntensity = 0f)
        {
            var go = GameObject.CreatePrimitive(prim);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale    = localScale;

            // Remove collider — pets are purely visual.
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                var mat = BuildMaterial(color, emissiveIntensity);
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return go;
        }

        private static Material BuildMaterial(Color color, float emissiveIntensity)
        {
            // URP project — prefer Lit; fall back gracefully so the editor run doesn't explode.
            var shader = Shader.Find("Universal Render Pipeline/Lit")
                      ?? Shader.Find("Standard");

            var mat = new Material(shader != null ? shader : Shader.Find("Hidden/InternalErrorShader"));
            mat.SetColor("_BaseColor", color);
            mat.color = color;

            if (emissiveIntensity > 0f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * emissiveIntensity);
                // URP Lit also uses these for emission.
                mat.SetColor("_EmissionColor", color * emissiveIntensity);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return mat;
        }

        private static Light AddGlow(Transform parent, Vector3 localPos, Color color, float intensity, float range)
        {
            var go = new GameObject("PetGlow");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<Light>();
            l.type      = LightType.Point;
            l.color     = color;
            l.intensity = intensity;
            l.range     = range;
            l.shadows   = LightShadows.None;
            return l;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform) SetLayerRecursive(child.gameObject, layer);
        }
    }
}
