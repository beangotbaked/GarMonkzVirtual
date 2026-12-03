namespace GarMonkz
{
    using GarMonkz.Cosmetics;
    using GarMonkz.Events;
    using GarMonkz.KingOfTheHill;
    using GarMonkz.Mining;
    using GarMonkz.Shop;
    using GarMonkz.Survival;
    using GorillaLocomotion;
    using UnityEngine;

    /// <summary>
    /// Runtime safety net that spawns every manager / generator introduced by the recent feature work and
    /// instantiates it into the active scene if nothing else already placed it. The whole thing is driven by a
    /// <c>[RuntimeInitializeOnLoadMethod]</c> so a scene that was never re-authored (the Main.unity committed at
    /// Initial commit, which is still the active startup scene per ProjectSettings/EditorBuildSettings.asset) still
    /// gets: dual-track Minecarts, the chained Kraken Caves Door + 4 Kraken chambers + Boss Arena, the In-Mine
    /// Crucible &amp; 3-hit Anvil Forge (with the Ore-Forged Kraken Key kiosk and Crystal Zip-Tether kiosk), the
    /// Floating Outpost Throne + non-physical thumb Settings/Room-Code panel, the progressive zone echo/hum audio,
    /// the cave-in collapse scheduler, and the Quest performance/locomotion safety passes.
    ///
    /// Each subsystem is guarded by its own Instance / FindFirstObjectByType check so a scene that already contains
    /// one of them never gets a duplicate. Components with [RequireComponent(typeof(BoxCollider))] are given their
    /// own child GameObject so they don't collide with each other's auto-added colliders.
    /// </summary>
    public static class GarMonkzFeatureBootstrapper
    {
        private const string RootName = "[GarMonkz Features]";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void SpawnMissingSystems()
        {
            var existing = GameObject.Find(RootName);
            if (existing != null) return;

            var root = new GameObject(RootName);
            Object.DontDestroyOnLoad(root);

            TryAddSingleton<QuestPerformanceBootstrap>(root, "Quest Performance Bootstrap");
            TryAddSingleton<LocomotionSurfaceEnforcer>(root, "Locomotion Surface Enforcer");
            TryAddSingleton<CaveAudioController>(root, "Cave Audio Controller");
            TryAddSingleton<CaveAtmosphereController>(root, "Cave Atmosphere Controller");
            TryAddSingleton<MiningMasteryTracker>(root, "Mining Mastery Tracker");
            TryAddSingleton<SoldOreTracker>(root, "Sold Ore Tracker");
            TryAddSingleton<CaveCollapseEventManager>(root, "Cave Collapse Event Manager");
            TryAddSingleton<MinecartRailSystem>(root, "Minecart Rail System");

            TryAddBoxColliderComponent<KrakenCavesDoor>(root, "Kraken Caves Door",
                new Vector3(0f, -12f, 60f), new Vector3(12f, 14f, 3f), isTrigger: true);

            TryAddBoxColliderComponent<KrakenCavesGenerator>(root, "Kraken Caves",
                new Vector3(0f, -14f, 140f), new Vector3(90f, 60f, 380f), isTrigger: true);

            TrySpawnForgingStation(root);
            TrySpawnZipTetherKiosk(root);

            TryAddSingleton<OutpostThroneBootstrap>(root, "Outpost Throne Bootstrap");
            TrySpawnColorSliderBoard(root);
            TryAddSingleton<QuickMenuGesture>(root, "Quick Menu Gesture (Thumb UI)");
            TrySpawnRoomSettingsPanel(root);

            TrySpawnCompanionDrone(root);
            TrySpawnZone6Anchor(root);
            TrySpawnDeepMineTrapScatters(root);
            TrySpawnKingOfTheHill(root);

            Debug.Log("[GarMonkzFeatureBootstrapper] Feature managers spawned into scene — if the editor-authored " +
                      "scene did not wire them, this is what makes them appear on Quest builds.");
        }

        // --------------------------------------------------------------------------------------------------------

        private static T TryAddSingleton<T>(GameObject parent, string childName) where T : MonoBehaviour
        {
            var found = Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);
            if (found != null) return found;
            var go = new GameObject(childName);
            go.transform.SetParent(parent.transform, worldPositionStays: false);
            return go.AddComponent<T>();
        }

        private static T TryAddBoxColliderComponent<T>(GameObject parent, string childName,
            Vector3 localPosition, Vector3 colliderSize, bool isTrigger) where T : MonoBehaviour
        {
            var found = Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);
            if (found != null) return found;
            var go = new GameObject(childName);
            go.transform.SetParent(parent.transform, worldPositionStays: false);
            go.transform.localPosition = localPosition;
            var box = go.AddComponent<BoxCollider>();
            box.size = colliderSize;
            box.isTrigger = isTrigger;
            return go.AddComponent<T>();
        }

        private static void TrySpawnForgingStation(GameObject parent)
        {
            if (ForgingStation.Instance != null) return;
            if (Object.FindFirstObjectByType<ForgingStation>(FindObjectsInactive.Include) != null) return;
            var go = new GameObject("In-Mine Anvil Forge + Crucible");
            go.transform.SetParent(parent.transform, worldPositionStays: false);
            go.transform.localPosition = new Vector3(4f, 0f, 2f);
            go.AddComponent<ForgingStation>();
        }

        private static void TrySpawnZipTetherKiosk(GameObject parent)
        {
            if (Object.FindFirstObjectByType<CrystalZipTetherKiosk>(FindObjectsInactive.Include) != null) return;
            var go = new GameObject("Crystal Zip-Tether Kiosk");
            go.transform.SetParent(parent.transform, worldPositionStays: false);
            go.transform.localPosition = new Vector3(6f, 0f, 2f);
            go.AddComponent<CrystalZipTetherKiosk>();
        }

        private static void TrySpawnColorSliderBoard(GameObject parent)
        {
            if (Object.FindFirstObjectByType<GarMonkz.Cosmetics.GorillaColorSliderBoard>(FindObjectsInactive.Include) != null) return;

            // Place the board in front of the Cosmetics Outpost throne area on the Main Island.
            // The OutpostThroneBootstrap positions the throne near (0, 0, 10); the board sits 2 m in front of it.
            var anchorTransform = FindTransformByName("CosmeticsOutpostAnchor")
                                  ?? FindTransformByName("OutpostThroneAnchor");
            Vector3 position = anchorTransform != null
                ? anchorTransform.position + anchorTransform.forward * 2.2f + Vector3.up * 0.3f
                : new Vector3(2.5f, 0.3f, 10f);

            var go = new GameObject("RGB Fur Colour Slider Board");
            go.transform.SetParent(parent.transform, worldPositionStays: false);
            go.transform.position = position;
            // Face the board toward the player spawn (origin).
            var fwd = Vector3.zero - position; fwd.y = 0f;
            go.transform.rotation = fwd.sqrMagnitude > 0.001f ? Quaternion.LookRotation(fwd.normalized) : Quaternion.identity;
            go.AddComponent<GarMonkz.Cosmetics.GorillaColorSliderBoard>();
        }

        /// <summary>Finds a transform anywhere in the loaded scenes by exact name, or returns null.</summary>
        private static Transform FindTransformByName(string name)
        {
            var go = GameObject.Find(name);
            return go != null ? go.transform : null;
        }

        private static void TrySpawnRoomSettingsPanel(GameObject parent)
        {
            if (Object.FindFirstObjectByType<RoomSettingsPanel>(FindObjectsInactive.Include) != null) return;
            var go = new GameObject("Room Settings Panel (Local UI)");
            go.transform.SetParent(parent.transform, worldPositionStays: false);
            go.SetActive(false); // opened on demand by QuickMenuGesture
            go.AddComponent<RoomSettingsPanel>();

            var gesture = Object.FindFirstObjectByType<QuickMenuGesture>(FindObjectsInactive.Include);
            if (gesture != null)
            {
                var field = typeof(QuickMenuGesture).GetField("panel",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var panel = go.GetComponent<RoomSettingsPanel>();
                if (field != null && panel != null) field.SetValue(gesture, panel);
            }
        }

        private static void TrySpawnCompanionDrone(GameObject parent)
        {
            if (CompanionDrone.Instance != null) return;
            if (Object.FindFirstObjectByType<CompanionDrone>(FindObjectsInactive.Include) != null) return;
            var go = new GameObject("Companion Drone");
            go.transform.SetParent(parent.transform, worldPositionStays: false);
            go.AddComponent<CompanionDrone>();
        }

        private static void TrySpawnZone6Anchor(GameObject parent)
        {
            if (Zone6EndPlatformAnchor.Instance != null) return;
            if (Object.FindFirstObjectByType<Zone6EndPlatformAnchor>(FindObjectsInactive.Include) != null) return;
            var go = new GameObject("Zone 6 End Platform Anchor (Runtime)");
            go.transform.SetParent(parent.transform, worldPositionStays: false);
            go.transform.localPosition = new Vector3(0f, 0f, 55f);
            go.AddComponent<Zone6EndPlatformAnchor>();
        }

        /// <summary>
        /// Procedurally-placed <see cref="DeepZoneTrapScatter"/>s above Zones 4, 5 and 6 (the mine side) so the
        /// deeper mine chambers get the same animated trap variety the Kraken Caves already spawn via the
        /// <see cref="KrakenCavesGenerator"/>. Each scatter self-raycasts to the floor, so even on a scene that
        /// was never re-authored the pistons emerge from the rock instead of hovering above it. If the scene
        /// already has its own DeepZoneTrapScatter instances the runtime bootstrapper leaves them alone.
        /// </summary>
        private static void TrySpawnDeepMineTrapScatters(GameObject parent)
        {
            if (Object.FindFirstObjectByType<DeepZoneTrapScatter>(FindObjectsInactive.Include) != null) return;
            // Mines were moved 1500 m straight down (see WorldLayout.MinesOffsetY); Zones 4-6 are the three
            // deepest chambers on the mine side. These positions are nominal fallbacks for scenes that never
            // wired their own scatter anchors; a scene-authored DeepZoneTrapScatter overrides them.
            float minesY = WorldLayout.MinesOffsetY + 5f;
            SpawnScatter(parent, "Zone 4 Traps", new Vector3(0f, minesY, -120f), new Vector3(36f, 10f, 36f), 6, 4201);
            SpawnScatter(parent, "Zone 5 Traps", new Vector3(0f, minesY, -180f), new Vector3(40f, 12f, 40f), 7, 4202);
            SpawnScatter(parent, "Zone 6 Traps", new Vector3(0f, minesY, -240f), new Vector3(46f, 14f, 46f), 9, 4203);
        }

        /// <summary>
        /// Spawns the King of the Hill system (arena builder, host settings board, modifier applier, leader
        /// crown, return portal) and a short-lived <see cref="KothPortalActivator"/> that adopts one of the
        /// scene's sealed "???" <see cref="GarMonkz.Overworld.OverworldPortal"/>s and retargets it to the
        /// KOTH arena. If the scene already has a <see cref="KingOfTheHillSystem"/> wired we leave it alone.
        /// </summary>
        private static void TrySpawnKingOfTheHill(GameObject parent)
        {
            if (Object.FindFirstObjectByType<KingOfTheHillSystem>(FindObjectsInactive.Include) != null) return;
            var go = new GameObject("King Of The Hill System");
            go.transform.SetParent(parent.transform, worldPositionStays: false);
            go.AddComponent<KingOfTheHillSystem>();

            if (Object.FindFirstObjectByType<KothPortalActivator>(FindObjectsInactive.Include) == null)
            {
                var act = new GameObject("KOTH Portal Activator");
                act.transform.SetParent(parent.transform, worldPositionStays: false);
                act.AddComponent<KothPortalActivator>();
            }
        }

        private static void SpawnScatter(GameObject parent, string name, Vector3 localPosition, Vector3 bounds, int count, int seed)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, worldPositionStays: false);
            go.transform.localPosition = localPosition;
            var scatter = go.AddComponent<DeepZoneTrapScatter>();
            var t = typeof(DeepZoneTrapScatter);
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            t.GetField("bounds", flags)?.SetValue(scatter, bounds);
            t.GetField("trapCount", flags)?.SetValue(scatter, count);
            t.GetField("seed", flags)?.SetValue(scatter, seed);
        }
    }
}
