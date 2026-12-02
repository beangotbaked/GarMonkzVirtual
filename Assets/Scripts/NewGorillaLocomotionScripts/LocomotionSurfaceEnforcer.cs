namespace GorillaLocomotion
{
    using UnityEngine;

    /// <summary>
    /// Scene-wide safety pass that guarantees every walkable / climbable collider in the mines and
    /// the Kraken Caves has a zero-friction PhysicsMaterial, and that no trigger volume (fog zones,
    /// echo zones, minecart switches, pickups, floating UI) is on a layer the Gorilla Tag hands can
    /// catch on. Procedural generators in this project already set zero friction on everything they
    /// build; this component additionally enforces the invariant on authored scene geometry at Start
    /// and provides a cheap, interval-driven rescan for content loaded in later (new Kraken rooms,
    /// Meta Quest cloud-streamed scenes, runtime-spawned platforms).
    ///
    /// Attach to the same GameObject as <see cref="Player"/>, or any persistent scene manager.
    /// Safe no-op if locomotionEnabledLayers is Nothing.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class LocomotionSurfaceEnforcer : MonoBehaviour
    {
        [Tooltip("Player whose layer mask + body physics material we enforce. Defaults to Player.Instance at Start.")]
        [SerializeField] private Player player;

        [Tooltip("If true, trigger colliders found on climbable layers are moved to Ignore Raycast so hands can't catch on them.")]
        [SerializeField] private bool moveTriggersToIgnoreRaycast = true;

        [Tooltip("Rescan interval (seconds) for runtime-spawned geometry. 0 = once at Start only.")]
        [SerializeField, Min(0f)] private float rescanInterval = 6f;

        [Tooltip("Max colliders processed per rescan pass (avoids a GC spike).")]
        [SerializeField, Min(16)] private int rescanBatch = 1024;

        private PhysicsMaterial sharedZeroFriction;
        private float nextRescan;
        private int ignoreRaycastLayer = -1;

        private void Start()
        {
            if (player == null) player = Player.Instance;
            if (player == null) { enabled = false; return; }

            sharedZeroFriction = player.bodyPhysicsMaterial;
            if (sharedZeroFriction == null)
            {
                sharedZeroFriction = new PhysicsMaterial("Locomotion ZeroFriction")
                {
                    dynamicFriction = 0f,
                    staticFriction = 0f,
                    bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounceCombine = PhysicsMaterialCombine.Minimum,
                };
            }

            ignoreRaycastLayer = LayerMask.NameToLayer("Ignore Raycast");
            EnforceOnce();
        }

        private void Update()
        {
            if (rescanInterval <= 0f) return;
            if (Time.time < nextRescan) return;
            nextRescan = Time.time + rescanInterval;
            EnforceOnce();
        }

        private void EnforceOnce()
        {
            if (player == null) return;
            int mask = player.locomotionEnabledLayers.value;
            if (mask == 0) return;

            var all = FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            int limit = Mathf.Min(all.Length, rescanBatch);
            for (int i = 0; i < limit; i++)
            {
                var c = all[i];
                if (c == null) continue;
                int bit = 1 << c.gameObject.layer;
                if ((mask & bit) == 0) continue;

                // Triggers on climbable layers: hands can't grip triggers (we already use
                // QueryTriggerInteraction.Ignore everywhere in the locomotion spherecasts) but a
                // trigger on a climbable layer still signals a content error. Move it off the
                // climbable mask so later gameplay code can't accidentally grip it either.
                if (c.isTrigger && moveTriggersToIgnoreRaycast && ignoreRaycastLayer >= 0)
                {
                    c.gameObject.layer = ignoreRaycastLayer;
                    continue;
                }

                // Solid climbable surface: assign zero-friction material if none set, or if the
                // material is present but non-zero friction (e.g. a prefab imported from another
                // template). sharedMaterial is safe to assign without instancing.
                if (c.sharedMaterial == null ||
                    c.sharedMaterial.dynamicFriction > 0f ||
                    c.sharedMaterial.staticFriction > 0f)
                {
                    c.sharedMaterial = sharedZeroFriction;
                }
            }
        }
    }
}
