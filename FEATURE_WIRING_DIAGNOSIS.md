# Quest build: missing-features diagnosis

## Active startup scene

`ProjectSettings/EditorBuildSettings.asset` has exactly one enabled scene:

```
- enabled: 1
  path: Assets/Scenes/Main.unity
  guid: 62b6c6745aed6b94aa7f8dcfa9fd912a
```

`SampleScene.unity` and `CompositionSplash.unity` are both `enabled: 0`, so
anything wired only into `SampleScene.unity` (several of the `_*_Backup`
folders hold variants of it) never loads at runtime on Quest.

## Root cause

`git log --follow Assets/Scenes/Main.unity` shows **one commit touching
Main.unity** — the initial commit. Every feature commit after that only
added `Assets/Scripts/**/*.cs`:

| Commit | Scripts added | Scene edits |
|---|---|---|
| `a91357f` Zone echo/hums + forged skins | `CaveAudioController`, `ForgedGearSave`, `ForgePanel`, … | 0 |
| `2dcdfb0` Mastery/Night Vision/Kraken door | `KrakenCavesDoor`, `KrakenCavesGenerator`, `MiningMasteryTracker`, … | 0 |
| `4616240` Cave-ins + Kraken hazards | `CaveCollapseEventManager`, `CollapseZone`, `FallingBoulder`, `KrakenHazard`, `CollapseDeathPenalty` | 0 |
| `8323e72` Chained door + Kraken Key | `OreForgedKrakenKey`, big `KrakenCavesDoor` rewrite, `Zone6EndPlatformAnchor`, `SoldOreTracker` | 0 |
| `737c682` Floating throne + thumb menu | `FloatingIslandThrone`, `OutpostThroneBootstrap`, `QuickMenuGesture`, `RoomSettingsPanel`, `LocalSeatState` | 0 |
| `6545914` Owner Teleport tab + Anvil forge | `ForgingStation`, `TechShopPanel` additions | 0 |
| `267db48` Dual-track Minecart Rails | `MinecartRailSystem`, `MinecartRailBootstrap`, `Minecart`, `RailTrack`, `MinecartLever`, `TrackSwitchJunction`, `NetworkedMinecart` | 0 |
| `042a31c` Kraken boss arena | `AbyssalKrakenBoss`, `KrakenBossArena`, `HeartOfTheKraken`, `KrakenTentacle`, `KrakenWeakPoint`, `KrakenBossRewards`, `KrakenBossDirector` | 0 |
| `9d848a6` Crystal Zip-Tether | `CrystalZipTether`, `CrystalZipTetherKiosk`, `GrappleAnchorCrystal`, `NetworkedGrappleBeam` | 0 |
| `0f6b7d5` Networked drones | `NetworkedCompanionDrone` | 0 |
| `28f308c` Locomotion/Quest polish | `LocomotionSurfaceEnforcer`, `QuestPerformanceBootstrap` + Mining perf tweaks | 0 |

Only ONE script — `Assets/Scripts/Mining/MinecartRailBootstrap.cs` — uses
`[RuntimeInitializeOnLoadMethod]`, and even it only spawns an empty
`MinecartRailSystem` (no `RailTrack`s), so the rails don't actually appear.

Everything else assumes a designer dropped the component onto a GameObject
in `Main.unity`. Nobody did, so on Quest:

- the old ziplines/shaft lifts still work (the `MinecartRailSystem` that
  disables them never existed in-scene because no `RailTrack` was wired);
- no `KrakenCavesDoor`, so no chain, padlock, key gate or caves;
- no `KrakenCavesGenerator`, so no 4 chambers or boss arena;
- no `ForgingStation`, so no crucible / 3-hit anvil mini-game;
- no `OutpostThroneBootstrap`, so no floating-island "Y" chair;
- no `QuickMenuGesture` / `RoomSettingsPanel`, so no thumb menu;
- no `CaveAudioController`, no progressive Zone 1-6 echo / crystal hums;
- no `CaveCollapseEventManager`, no Cave-In events;
- no `CompanionDrone`, so no Networked Drones either (the networked proxy
  only mirrors the local one);
- `PickaxeMeshBuilder` was rewritten but it is only invoked by
  `PickaxeVisual` on held pickaxes — the chunkier geometry does land on
  existing pickaxes once this bootstrap also runs.

Several brand-new `.cs` files were also committed **without their `.meta`
sidecar**, which matches the pattern of "created outside the Unity Editor"
— Unity will regenerate them on next import, but the commits confirm the
editor was never opened to wire them.

## Fix

A single runtime bootstrapper now spawns every missing manager into the
active scene the first frame after it loads, so the Main.unity scene does
not need to be re-authored:

- **File**: `Assets/Scripts/GarMonkzFeatureBootstrapper.cs`
- **How it runs**: `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]`
  — this hook is driven by the Unity runtime, so it fires on Quest
  identically to the editor and does not depend on any scene edit.
- **What it adds** (each one is guarded by an `Instance` / `FindFirstObjectByType`
  check so it never duplicates something a future scene edit wires by hand):
  - `QuestPerformanceBootstrap` + `LocomotionSurfaceEnforcer`
  - `CaveAudioController` + `CaveAtmosphereController` + `MiningMasteryTracker` + `SoldOreTracker`
  - `CaveCollapseEventManager`
  - `MinecartRailSystem` (so legacy ziplines/shafts self-disable)
  - `KrakenCavesDoor` (own child GO because it `[RequireComponent(typeof(BoxCollider))]`s)
  - `KrakenCavesGenerator` (own child GO for same reason; `spawnBossArena` is on by default so `KrakenBossArena` is built on top of Kraken's Maw automatically)
  - `ForgingStation` (builds its anvil + crucible procedurally)
  - `CrystalZipTetherKiosk`
  - `OutpostThroneBootstrap` (spawns the single floating-island throne)
  - `QuickMenuGesture` + `RoomSettingsPanel` (local thumb UI + settings; panel starts disabled, gesture opens it)
  - `CompanionDrone` (local drone — the networked proxy already spawns from `FusionConnectionManager.PlayerJoined`)
  - `Zone6EndPlatformAnchor` (so the door re-parents cleanly if a Zone-6 end-platform is later authored)

The root GameObject is called `[GarMonkz Features]` and is marked
`DontDestroyOnLoad` so the systems survive any additive-scene flow that
might show up later.

## Not touched

- Networking payloads (`NetworkedCompanionDrone`, `NetworkedMinecart`,
  `NetworkedGrappleBeam`, `KrakenBossDirector`) still need their prefabs
  dropped into `FusionConnectionManager`'s serialized slots. Local play
  (and the local drone / local grapple beam / local boss state machine)
  works without them; multiplayer mirroring is the only part still waiting
  on prefab wiring.
- The pickaxe geometry rework in `PickaxeMeshBuilder` runs from
  `PickaxeVisual.Rebuild()` on existing pickaxes — nothing else to wire.
