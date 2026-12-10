# Low Def Mustard Zones

Zone/scene graph data model, Addressables-backed scene transitions and fading, and two UI Toolkit editor tools: a single-zone node-graph editor (`ZoneEditor`) and a cross-scene visual world-map builder (`MultiZoneViewer`).

- **Package name:** `com.lowdefmustard.zones`
- **Version:** 0.1.0
- **Unity:** 6000.5+
- **Dependencies:** `com.unity.localization` 1.5.12, `com.unity.addressables` 2.9.1, `com.lowdefmustard.core` 0.1.0, `com.lowdefmustard.utils` 0.1.0, `com.lowdefmustard.localization` 0.1.0

## Installation

Add via the Unity Package Manager using a Git URL (adjust to your repo/path), or reference locally with `"com.lowdefmustard.zones": "file:../path/to/com.lowdefmustard.zones"` in your project's `manifest.json`. `com.lowdefmustard.utils`, `com.lowdefmustard.localization`, and Unity's Localization/Addressables packages must also be present.

## Assembly Structure

| Assembly                     | Root Namespace               | Platform    | References                                                                                                                                                                        |
|------------------------------|------------------------------|-------------|-----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `LowDefMustard.Zones`        | `LowDefMustard.Zones`        | Runtime     | `LowDefMustard.Core`, `LowDefMustard.Utils`, `LowDefMustard.Localization`, `Unity.Addressables`, `Unity.ResourceManager`, `Unity.Localization`                                    |
| `LowDefMustard.Zones.Editor` | `LowDefMustard.Zones.Editor` | Editor only | `LowDefMustard.Core`, `LowDefMustard.Zones`, `LowDefMustard.Utils`, `LowDefMustard.Utils.Editor`, `LowDefMustard.Localization`, `Unity.Localization`, `Unity.Addressables.Editor` |

## Contents

### Core Data Model (`Runtime`)

- **`Zone`** (`ScriptableObject`, `Zone/New Zone`) — One `Zone` asset per scene: a `SceneReference`, display name (`[SimpleLocalizedString]`), zone audio, and a tree of `ZoneNode`s 
  - Implements `IAddressablesCache` (an `AddressablesLookupCache<Zone>` keyed by name, with the scene name as its secondary key ~ see `com.lowdefmustard.utils`) and `ILocalizable` (aggregates its own and every child node's localization entries)
  - Editor-only methods (`#if UNITY_EDITOR`) manage node/group creation, deletion, ID renaming (with matching localization-key rename), and parent/child relations — all routed through `Undo`
- **`ZoneNode`** (`ScriptableObject`, implements `IStandardGraphNode` from `com.lowdefmustard.utils`) — A node within a zone's graph: localized display name, a `condition` (a `com.lowdefmustard.utils` `Condition`/`Predicate` gate), a `rect` for editor canvas position, and two distinct relations:
  - **`children`** — in-zone tree structure (a list of sibling `ZoneNode` IDs within the *same* `Zone`), drawn as edges by `ZoneEditor`
  - **`externalZoneLinkToZoneNode`** — an optional link to a node in a *different* `Zone` (e.g. a door/warp destination in another scene), drawn as edges by `MultiZoneViewer` 
  - Localization keys follow `Zone.{zoneName}.Node.{nodeID}`, kept in sync automatically as IDs/zone names change
- **`ZoneNodeGroup`** — Editor-only visual grouping box within a zone's node graph (not a gameplay concept) — a named `Rect` that auto-recomputes its bounds to encapsulate whichever `ZoneNode`s are dragged into/out of it
- **`ZoneHandlerBase`** — `MonoBehaviour` placed on an actual in-scene `GameObject`, bridging a `ZoneNode` (editor-only graph data) to a real warp/entry position (`warpTransform`, falling back to the handler's own transform)
  - `MultiZoneViewer` crawls `ZoneHandlerBase` entities to find cross-zone links and plot node positions on the map
- **`SceneReference`** — Serializable struct pairing a `SceneAsset` reference (editor-only) with a plain `sceneName`/`scenePath`/`sceneGuid`, so a build can resolve scenes where a live `SceneAsset` reference isn't available
  - `TryGetSceneGuid(out guid)`:  the runtime scene key ~ `AddressableSceneLoader` loads by it and saves store it

### Transitions (`Runtime/Fader`, `Runtime/SceneLoading`)

- **`FaderBase<TTransitionType>`** (abstract, `TTransitionType : struct, Enum`) — Base class for a project's screen-fade/transition-type `MonoBehaviour`, found via a `"Fader"` tag and exposed through static entry points (`Fade`, `FadeAndHold`, `FadeToZone`, `FadeToSceneType`, `HoldAtPeak`, `FadeOutFromPeak`) so any code can trigger a fade without holding a reference
  - `TTransitionType` is the project's own transition-type enum (e.g. distinguishing a plain UI fade from a scene-load fade), letting per-type timing/behaviour vary
  - Scene-load fades apply an extra `zoneFadeTimerMultiplier` and call two virtual hooks for a save system such as `com.lowdefmustard.saving`
    - `TriggerSave` at the peak (and again after the fade out)
    - `CreateSessionRestore` returns an `ISceneRestore` for the session `TriggerSave` just wrote ~ handed to the load (skipped when the fade doesn't save the session, e.g. game over)
  - At the peak the fader asks the scene loader to run the load (`TryLoadZone`) ~ the loader runs the restore as the scene goes live, then `PrepareLoadedScene`, all behind the fade
    - `FadeToZone` refuses up front (returns `false`, no fade) while the scene loader is busy ~ ensures a caller's peak work never runs for a load that can't start
    - once started, a load that fails calls `FaderEventTriggers.onLoadFailed` at the peak (still covered, before `onFadeOut`) ~ the caller can react before the reveal
    - the restore only runs when a new scene is live ~ a load that fails or is refused at the peak skips it (the old scene stays live + already matches the session) and fades back in
    - an interrupted / disabled fader stops only its own steps (fade out) ~ the load carries on, completes on the scene loader, and still restores the live scene (i.e. since the loader itself owns the restore)
  - `FadeToSceneType<TSceneType>(sceneType, onLoadFailed)` - zone fade to a specific scene type (e.g. game over / win)
    - the loader resolves the zone + the save-session rule (`TryGetSceneTypeFadeTarget`) and the fader runs it
    - `onLoadFailed` is called exactly once if the scene doesn't load (unmapped scene type, busy loader, refused or failed load)
      - it does NOT call if a later fade interrupts this one ~ e.g. allowing one to fall back to the start screen rather than leave the player locked
    - interrupts a running fade (e.g. game over at the end of a combat's exit fade), and with no fader it falls back to a plain `LoadSceneByType`
    - the generic method is how the fader reaches the project's scene enum ~ the loader never needs to call the fader
  - `HoldAtPeak()` / `FadeOutFromPeak()` - cover the screen for work outside a fade (e.g. a save load:  hold before the load, fade out once it completes);  both interrupt a running fade, and hold blocks other fades until something replaces it
  - `FadePhase`:  `Idle` → `FadingIn` → `AtPeak` → `FadingOut` → `Idle` ~ `AtPeak` covers a blip's hold and a zone fade's load;  a skipped transition (`IsSkipFade`) stays `Idle` (it won't block another fade)
  - View-agnostic: the base steps a fade alpha over the fade time and hands it to the subclass via the abstract `SetOverlayAlpha(transitionType, alpha)` (with `ResetOverlays` to hide everything)
    - Notably, this means the overlay can be any UI implementation
    - `IsSkipFade`/`TransitionUsesStandaloneFadeControl` + `TriggerStandaloneFadeIn`/`Out`/`Cleanup` let a subclass substitute a fully custom visual for specific transition types 
  - `TryQueueAtFadePeak(action)` queues a one-shot action for the fade in progress's next peak (screen covered) ~ run just before that fade's `onFadePeak`
    - Returns false (not queued) when no fade is heading to a peak (none running, or already past its peak) ~ i.e. accepted only in `FadingIn`
    - Fader OnDisable/destruction (i.e. during fade-in) will also trigger/clear the queued peak actions;  a fade interrupted by another keeps them for that fade's peak
- **`FaderEventTriggers<T>`** — Struct of optional callbacks (`onFadeIn`, `onFadePeak`, `onFadeOut`, `onFadeComplete`, `onLoadFailed`) a caller can supply to hook specific moments of a fade
- **`SceneLoaderBase`** (non-generic, abstract) — Base layer holding everything that doesn't depend on a project's scene-type enum
  - includes `"SceneLoader"`-tag singleton finder (`FindSceneLoader()`)
  - tracks current/last `Zone` with `leavingZone`/`zoneUpdated` events
  - hosts every scene load ~ its state is an `isLoading` guard + an `ActiveLoad` (the running coroutine, restore + the caller's completion), created fresh per load before its coroutine starts
    - `TryLoadZone(zone, delay, onLoadComplete, restore)` - the fader's zone transition + the fader-less `LoadSceneByType` path
    - `TryLoadScene(sceneGuid, onLoadComplete, restore)` - a load by scene GUID (save loads pass their restore);  a scene without a zone still loads, leaving no current zone
    - the optional `ISceneRestore` restores saved state before the new scene's first `Start` (see **`ISceneRestore`** below)
    - Notable Behaviour:
      - a refused request (already loading, loader disabled, no zone / scene GUID) logs, returns `false`, starts nothing and **never calls** `onLoadComplete` ~ the caller handles the `false`
      - a started load calls `onLoadComplete` exactly once, from one place (`CompleteLoad`:  the load end, or a halt)
      - order:  guard → optional delay → `restore.PreloadBeforeLoad` → `leavingZone` → load by scene GUID (`AddressableSceneLoader`) → `restore.RestoreOnSceneLive` (in `sceneLoaded`) → the new scene's `Start` / physics / `Update` → `zoneUpdated` → `PrepareLoadedScene` → release → completion
      - the load is held through `PrepareLoadedScene`;  any failure skips the restore + the hook and reports `false`
    - coroutine cleanup:  `OnDisable` halts the running load and the delayed destroy (since Unity only stops them when the GameObject deactivates / not when the component is disabled)
      - a halted load is released (Warning) and reports to its caller ~ e.g. a zone fade waiting on it fades back in rather than hanging at the peak
        - `false` if halted before the new scene is live (it may still finish loading, but its restore never runs)
        - `true` once it is (from `sceneLoaded` on) ~ its restore has already run
      - `OnDestroy` clears the static loader references that point at the destroyed loader
  - virtual `PrepareLoadedScene()` (coroutine) on the loader running the load, after the restore ~ override to preload what the restored scene will spawn + release what it no longer needs 
    - incl. entities beyond those that came with the scene and/or were loaded via ISceneRestore's PreloadBeforeLoad (e.g. character prefabs in an enemy spawner)
  - Splitting this out as non-generic lets `FaderBase<TTransitionType>` hold a reference to the scene loader without also needing to know the project's scene enum type
- **`ISceneRestore`** — A restore handed to a load, so saved state lands before any of the new scene's `Start` / physics / `Update`
  - `PreloadBeforeLoad(targetZone)` (coroutine) - runs before the scene load starts, with the old scene still live;  loads everything the restore will need (shouldn't release anything)
  - `RestoreOnSceneLive()` - runs synchronously inside `sceneLoaded` (after the new scene's `Awake` / `OnEnable`, before its `Start`)
    - the Addressables scene load is still in flight there, so a sync Addressables load would deadlock in a build ~ `AddressablesSceneLoadState.isLoadingScene` stays set while it runs, so a read the preload missed takes the caches' guarded path (Warning, no wait)
    - N.B. implementers must not throw ~ the loading flag still clears once the scene handle completes, but the load never reports its completion
  - why are we using `sceneLoaded`?
    - it's the only hook after the new scene's `Awake` / `OnEnable` and before its `Start`
      - as above, the addressables scene load is technically still in flight
      - we cannot wait for the addressables handle because that actually comes back **after** Start + several Update frames
    - , and a runtime-added component's `Start` always runs after the loaded scene's, whatever its execution order, so that's a non-starter
  - `sceneLoaded` handlers subscribed at startup run before the restore (the loader subscribes per load) ~ e.g. reference refreshes
- **`SceneLoaderBase<TSceneType>`** (abstract, `TSceneType : struct, Enum`) — Adds the project-specific scene-type mapping on top of the non-generic `SceneLoaderBase`
  - an `[EnumKeyedCollection]`-drawn `ZoneSceneTypeLookup<TSceneType>` maps each `TSceneType` value to a `Zone`
  - `LoadSceneByType` enables loading in a new scene using the aforementioned `TSceneType`
    - via plain load (no fade;  for a fade use `FaderBase.FadeToSceneType`) ~ starts straight away (after `SceneLoadRequest.delayTime`)
      - reports exactly once:  `sceneLoadedCallback` on success, `sceneLoadFailedCallback` if refused up front (no loader / zone, already loading) or the load fails / halts before its scene is live
      - doesn't queue:  a request made while a load is running is dropped (Info log)
    - through the fader (via `TryGetSceneTypeFadeTarget`), a second request during the fade-in replaces the first (the fade restarts toward the newer zone;  only one load runs)
  - hooks for a concrete project subclass to classify its own enum (`IsNewGameSceneType`, `IsGameOverSceneType`, `ShouldSaveSessionOnGameOver`)
  - hooks to resolve the target `Zone` via `demoZoneOverrideProvider`
- **`ZoneSceneTypeLookup<TSceneType>`** — Thin `EnumKeyedCollection<TSceneType, Zone>` subclass (see `com.lowdefmustard.utils`) used as `SceneLoaderBase<TSceneType>`'s scene-type-to-`Zone` map
- **`SceneLoadRequest`** — Plain data (delay, loaded callback, optional failed callback) passed to `SceneLoaderBase<TSceneType>.LoadSceneByType`
- **`AddressableSceneLoader`** — Static `LoadSceneAsync(sceneGuid, onLoadComplete)`:  loads a Single Mode scene as an Addressables entry keyed by its asset GUID (survives renames + moves) 
  - never mix in `SceneManager.LoadScene*`, since Addressables releases the previous scene's handle itself
- **`BootstrapSceneLoader`** — `MonoBehaviour` for a minimal built-in bootstrap scene:  loads its `firstScene` through `AddressableSceneLoader`
  - keep the bootstrap scene free of other references (anything it references is built in, duplicating its Addressables copy)
  - its coroutine dies with the bootstrap scene, so no work should be included after the load

### Editor Tooling — Shared (`Editor`)

- **`SceneReferencePropertyDrawer`** — Standard drag-and-drop `SceneAsset` field for `SceneReference` (with an "X" to clear), matching Unity's typical scene-reference inspector pattern
  - keeps `sceneGuid` in sync with the scene asset (fills a missing / stale one on open) and relinks a lost asset by GUID, then path, then name
- **`AddressableSceneEntries.IsLoadableScene(sceneGuid)`** — Whether a scene GUID is an Addressables scene entry in a group that's built into the catalog
  - used by `SceneReferencePropertyDrawer` (flags a non-loadable scene), `MultiZoneViewer`'s zone scene list, and a project's `SavingSystem.editorIsSceneLoadable` hook
- **`ZoneTools.OpenSceneAndAct`** — Prompts to save any modified scenes, opens the target `Zone`'s scene, then invokes a callback once open
  - e.g. used by `ZoneNodeView`'s "select ref" button to locate and select the matching `ZoneHandlerBase` GameObject in-scene

### Zone Editor (`Editor/ZoneEditor`)

**Menu:** `Window > Zone Editor` (also opens automatically via double-click on a `Zone` asset). A UI Toolkit node-graph canvas for editing a single zone's node tree.

- **`ZoneEditor`** (`EditorWindow`) — Tracks Unity's `Selection` to follow the active `Zone`/`ZoneNode`; on first opening a `Zone` asset, localizes its standard entries and creates a root node if missing, as does selecting a zone while the window is open (deliberately *not* done in `Zone.Awake()` — see Design Notes)
- **`ZoneGraphView`** — The canvas itself: background grid, group layer, edges layer, and node layer, with pan/zoom via `com.lowdefmustard.utils`' `StandardCanvasPanManipulator`/`StandardCanvasZoomManipulator`
  - handles node creation/deletion, parent↔child linking, group placement, and `FocusOnNode` re-centering
- **`ZoneEdgesLayer`** — Draws a green→blue gradient bezier curve between each parent/child `ZoneNode` pair via `Painter2D`
- **`ZoneNodeView`** — Draggable node card (`StandardNodeDragManipulator`) showing an editable node ID, a "select ref" button (jumps to and selects the matching `ZoneHandlerBase` in-scene via `ZoneTools`), link/unlink toggle, and add/delete-child buttons
- **`ZoneNodeGroupView`** / **`ZoneNodeGroupDragManipulator`** — Draggable grouping box with a double-click-to-rename header; dragging the group also drags every node view it currently contains

### Multi-Zone Viewer (`Editor/MultiZoneViewer`)

**Menu:** `Tools > Multi-Zone Viewer`. A second EditorWindow that assembles a stitched, pannable/zoomable **world map** out of top-down camera snapshots of each scene, with cross-zone links drawn between them — effectively an auto-generated overworld map built from the actual scene content.

- **Capture pipeline (`CaptureAllZones`)** — For each viable scene: opens it, computes world bounds (`Tilemap`-aware if any exist, else falls back to `Renderer` bounds), positions `Camera.main` orthographically to frame those bounds, renders to an offscreen `RenderTexture`, and saves the result as a PNG under a `MultiZoneViewer/` folder alongside the project 
  - resulting tiles are laid out left-to-right/top-to-bottom on the map
  - snapshot resolution scales with world size (`worldToSnapshotScalingFactor`), clamped between configurable min/max pixel dimensions
- **Scene traversal** — Either crawls outward from a chosen root `Zone` following `ZoneHandlerBase`/`externalZoneLinkToZoneNode` links (`useZoneHandlerCrawl`, via `ZoneHandlerConduit`), or captures every `Zone` whose scene loads through Addressables (`GetZoneScenePaths` ~ sorted by path)
- **`MultiZoneView`** (`ScriptableObject` asset) — Persists the captured map: one `ZoneViewData` per zone (snapshot path, map position/dimensions) plus per-zone `ZoneNodeData` (each node's *relative* (0–1) position within its zone, and an optional cross-zone link target) 
  - recapture is incremental — `keepExistingPositions`/`keepExistingDimensions` toggles preserve manual map layout across re-captures
- **Node dots + linking** — Each `ZoneHandlerBase`'s position is plotted as a small circular "dot" at its relative position within its zone's tile 
  - dragging a dot far enough onto another zone's dot creates or toggles a cross-zone link, written straight back to the underlying `ZoneNode.externalZoneLinkToZoneNode` (`TryLinkZoneNodes`/`TryClearZoneNodeLink`)
    - such that links can be authored visually here as an alternative to manually editing the Node through the Unity inspector
  - `ResyncZoneNodeLinks` reconciles stored link data against the live node graph after scene edits, without a full recapture
- **Manipulators** — `MultiZonePanManipulator` (middle-mouse or Alt+drag canvas pan), `MultiZoneDragManipulator` (drag a zone tile to reposition it on the map; click vs. drag disambiguated by a movement threshold, with `Undo` support), `ZoneNodeLinkManipulator` (drag a node dot to start/update/complete a cross-zone link)

## Design Notes

- `MultiZoneViewer`'s capture pipeline requires a `Camera.main`-taggable camera to exist in every scene it crawls, and only computes bounds from `Tilemap`/`Renderer` components — a scene with neither falls back to a placeholder 10×10 snapshot
- `ZoneEditor` and `MultiZoneViewer` are two intentionally separate UI Toolkit canvases rather than one editor with two view modes — each has a different coordinate space (a single zone's local node layout vs. a world map stitched from multiple scenes) and different edge semantics (`children` vs. `externalZoneLinkToZoneNode`)
- `Zone.Awake()` deliberately does **not** auto-create a root node; doing so in `Awake()` races with Unity's ScriptableObject serialization in the editor (the node gets created, then destroyed, before serialization completes) -> root-node creation happens in `ZoneEditor.OnOpenAsset` / `OnSelectionChanged` instead
  - A zone from the Create menu foregoes root node creation until it has a name (a node made earlier saves with an empty zone name and no sub-asset) ~ `OnProjectChanged` picks it up once saved
- `SceneLoaderBase`/`SceneLoaderBase<TSceneType>` follow the same non-generic-base-plus-generic-subclass split as `FaderBase<T>`'s scene-loader reference (see above): 
  - the members a generic-agnostic caller actually needs (the tag-based finder, current/last `Zone` tracking, the load coroutine) live on the non-generic `SceneLoaderBase`
  - thus, `FaderBase<TTransitionType>` never has to become generic over a second, unrelated enum just to reach the scene loader

## Tests

### Testing Notes

- `SceneLoaderBase<TSceneType>` and `FaderBase<TTransitionType>` use dummy test-only enums to avoid collisions w/ project's real enums
- Tests generally reach non-public members via `internal`/`protected internal` access + `InternalsVisibleTo`
- Cases needing persistence (a saved `Zone` asset, a loadable scene) use disposable scratch assets/scenes created and torn down per test ~ the scratch scene gets its own entry in a scratch Addressables group (`ScratchSceneFixtureSetup`)
- In order to prevent serialization of localized strings on Zones/ZoneNodes, both use a `preventLocalizationForTests` flag parameter that is set after instantiation during test

### Test infrastructure

- `Tests/Runtime/TestDoubles/` -- `TestSceneType` / `ZoneFadeTestTransitionType` (test-only enums), `TestSceneLoader` (plain), `TypedTestSceneLoader` (scene-type hooks), `HoldingSceneLoader` (holds `PrepareLoadedScene` open + records steps), `ZoneFadeTestFader` (records save steps + hands out a `TestSceneRestore`), `TestSceneRestore` (records preload / restore steps + the load's state at each, preload can be held open), `SceneStartProbe` (saved into the scratch scene ~ counts its `Start`)
- `Tests/Runtime/TestHelpers/` -- `SceneLoaderStaticsSnapshot` (`Capture` / `Restore` the loader statics), `ScratchSceneLoadScaffold` (scratch zone + missing-scene setup, expected failed-load warnings, `ResetToCleanupScene` ~ wraps `SceneTestUtility`'s)
- `ScratchSceneFixtureSetup` -- `[PrebuildSetup]` / `[PostBuildCleanup]` scratch scene + its scratch Addressables group
- `SceneReferenceHost` -- top-level host for prefab-save drawer tests
- `TestObjectTracker` / `SerializedFieldInjector` / `TempAssetFolder` / `TestWait` (from `com.lowdefmustard.utils`)

### Assemblies

| Assembly                           | Root Namespace                     | Platform    | References                                                                                                                                                                                                                                                                                                                |
|------------------------------------|------------------------------------|-------------|---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `LowDefMustard.Zones.Tests`        | `LowDefMustard.Zones.Tests`        | Runtime     | `LowDefMustard.Zones`, `LowDefMustard.Utils`, `LowDefMustard.Utils.Tests`, `LowDefMustard.Localization`, `Unity.Addressables`, `Unity.Addressables.Editor`, `Unity.ResourceManager`, `Unity.Localization`, `UnityEditor.TestRunner`, `UnityEngine.TestRunner`                                                             |
| `LowDefMustard.Zones.Tests.Editor` | `LowDefMustard.Zones.Tests.Editor` | Editor only | `LowDefMustard.Zones`, `LowDefMustard.Zones.Editor`, `LowDefMustard.Zones.Tests`, `LowDefMustard.Utils`, `LowDefMustard.Utils.Editor`, `LowDefMustard.Utils.Tests`, `LowDefMustard.Localization`, `Unity.Addressables`, `Unity.ResourceManager`, `Unity.Localization`, `UnityEditor.TestRunner`, `UnityEngine.TestRunner` |

### Coverage at a glance

| Category                                                                                                                                       | Tested / Total | Notes                                                                            |
|------------------------------------------------------------------------------------------------------------------------------------------------|:--------------:|----------------------------------------------------------------------------------|
| Trivial data holders (`SceneLoadRequest`, `FaderEventTriggers<T>`, `ZoneNodeData`, `ZoneHandlerNodeData`, `ZoneView`)                          |      5/5       |                                                                                  |
| `SceneReference`                                                                                                                               |     12/12      |                                                                                  |
| `Zone` core (getters, node/group CRUD, localization entries, `UpdateGroupsForNodeMove`)                                                        |     10/11      | `ForceUpdateZoneNameToMatchScene` skipped                                        |
| `Zone.OnBeforeSerialize`                                                                                                                       |      3/3       |                                                                                  |
| `Zone` Addressables cache (`GetFromName`/`GetFromSceneName`/`GetFromSceneGuid`/`BuildIfEmpty`/`AddZoneToCache`)                                |      5/5       |                                                                                  |
| `ZoneNode`                                                                                                                                     |     10/12      | `CheckCondition` delegation and `GetDisplayName`'s localized value tests skipped |
| `ZoneNodeGroup`                                                                                                                                |      5/6       | `Zone.GetFromName` lookup branch skipped (`cachedZone` always pre-seeded)        |
| `ZoneHandlerBase`                                                                                                                              |      3/3       |                                                                                  |
| `SceneLoaderBase` (zone-tracking, `QueueDelayedDestroy`, `TryLoadZone/Scene`, `ISceneRestore`, `PrepareLoadedScene`, fader-less load, cleanup) |     10/10      |                                                                                  |
| `SceneLoaderBase<TSceneType>` scene-type lookup (incl. new-game/demo-override)                                                                 |      7/7       |                                                                                  |
| `FaderBase<T>` (incl. fade phases, zone fade around the loader's load, `FadeToSceneType`)                                                      |      6/6       |                                                                                  |
| `ZoneHandlerConduit` (relative-position math, node grouping, scene traversal, cross-zone link-following)                                       |      9/9       |                                                                                  |
| `ZoneTools`                                                                                                                                    |      4/4       |                                                                                  |
| `MultiZoneView` / `ZoneViewData` CRUD                                                                                                          |     11/11      |                                                                                  |
| `MultiZoneViewer` capture math (camera click, dimension scaling, camera placement, bounds incl. tilemap)                                       |     10/10      |                                                                                  |
| `ZoneEdgesLayer`                                                                                                                               |      3/4       | `OnGenerateVisualContent`'s Bezier-curve drawing skipped (req's repaint)         |
| `ZoneNodeView` / `ZoneNodeGroupView` (via the `IZoneGraphView` seam)                                                                           |     28/28      |                                                                                  |
| `ZoneGraphView` (the orchestrator)                                                                                                             |     21/21      |                                                                                  |
| `ZoneEditor` (the window)                                                                                                                      |      8/9       | `ShowEditorWindow`/`[OnOpenAsset]` skipped (opens a separate window)             |
| `MultiZoneViewer` UI Toolkit manipulators (drag/pan/link, x4)                                                                                  |     29/29      |                                                                                  |
| `MultiZoneViewer` window (`CreateGUI`, toolbar/parameters panel, node drag-to-link, snapshot capture/load)                                     |     12/12      |                                                                                  |
| `MultiZoneViewer` orchestration (`CaptureAllZones`)                                                                                            |      0/1       | Skipped due to sufficient coverage otherwise                                     |
| `MultiZoneViewer` zone scene list (`GetZoneScenePaths`)                                                                                        |      1/1       | Stand-in loadable check; the project-wide wrapper isn't run                      |
| `SceneReferencePropertyDrawer`                                                                                                                 |      1/1       |                                                                                  |

### Detail by type

| Type                                                       | Status   | Test file(s)                                                                                                            | Notes                                                                                                                          |
|------------------------------------------------------------|----------|-------------------------------------------------------------------------------------------------------------------------|--------------------------------------------------------------------------------------------------------------------------------|
| `SceneReference`                                           | Yes      | `SceneReferenceTests.cs`                                                                                                |                                                                                                                                |
| `FaderEventTriggers<T>`                                    | Yes      | `FaderEventTriggersTests.cs`                                                                                            |                                                                                                                                |
| `SceneLoadRequest`                                         | Yes      | `SceneLoadRequestTests.cs`                                                                                              |                                                                                                                                |
| `Zone`                                                     | Partial  | `ZoneTests.cs`, `ZoneOnBeforeSerializeTests.cs`, `ZoneAddressablesCacheTests.cs`, `ZoneUpdateGroupsForNodeMoveTests.cs` | `ForceUpdateZoneNameToMatchScene` skipped (low value, asset-rename risk)                                                       |
| `ZoneNode`                                                 | Partial  | `ZoneNodeTests.cs`                                                                                                      | `CheckCondition` delegates to Utils `Condition.Check`; `GetDisplayName`'s needs `LocalizedString` table configured in-test     |
| `ZoneNodeGroup`                                            | Partial  | `ZoneNodeGroupTests.cs`                                                                                                 | `cachedZone` is always pre-seeded in tests specifically to bypass Addressables `Zone.GetFromName` lookup                       |
| `ZoneHandlerBase`                                          | Yes      | `ZoneHandlerBaseTests.cs`                                                                                               |                                                                                                                                |
| `ZoneSceneTypeLookup<TSceneType>`                          | Indirect | —                                                                                                                       | Empty `EnumKeyedCollection` subclass  (exercised via `SceneLoaderBase`)                                                        |
| `SceneLoaderBase`                                          | Partial  | `SceneLoaderBase{x}Tests.cs`                                                                                            | `GetCurrentZone`'s cache-miss falls to same Addressables path as `Zone`; `TryGetCurrentSceneGuid`'s zone-less fallback skipped |
| `SceneLoaderBase<TSceneType>`                              | Yes      | `SceneLoaderBaseGenericTests.cs`                                                                                        |                                                                                                                                |
| `FaderBase<TTransitionType>`                               | Yes      | `FaderBaseTests.cs`, `FaderBaseZoneFadeTests.cs`                                                                        |                                                                                                                                |
| `ZoneHandlerConduit`                                       | Yes      | `ZoneHandlerConduitTests.cs` (incl. scene scan), `ZoneHandlerConduitLinkedScenePathsTests.cs`                           |                                                                                                                                |
| `ZoneTools`                                                | Yes      | `ZoneToolsTests.cs`                                                                                                     |                                                                                                                                |
| `MultiZoneView`                                            | Yes      | `MultiZoneViewTests.cs`, `MultiZoneViewCreateNewEntryTests.cs`                                                          |                                                                                                                                |
| `ZoneViewData`                                             | Yes      | `ZoneViewDataTests.cs`                                                                                                  |                                                                                                                                |
| `ZoneNodeData`                                             | Yes      | `ZoneNodeDataTests.cs`                                                                                                  |                                                                                                                                |
| `ZoneHandlerNodeData`                                      | Yes      | `ZoneHandlerNodeDataTests.cs`                                                                                           |                                                                                                                                |
| `ZoneView`                                                 | Yes      | `ZoneViewTests.cs`                                                                                                      |                                                                                                                                |
| `ZoneEdgesLayer`                                           | Partial  | `ZoneEdgesLayerTests.cs`                                                                                                | `OnGenerateVisualContent`'s Bezier-curve drawing only runs during a Painter2D repaint pass                                     |
| `ZoneNodeView`                                             | Yes      | `ZoneNodeViewTests.cs`                                                                                                  |                                                                                                                                |
| `ZoneNodeGroupView`                                        | Yes      | `ZoneNodeGroupViewTests.cs`                                                                                             |                                                                                                                                |
| `ZoneGraphView`                                            | Yes      | `ZoneGraphViewTests.cs`                                                                                                 |                                                                                                                                |
| `ZoneEditor`                                               | Partial  | `ZoneEditorTests.cs`                                                                                                    | `ShowEditorWindow`/`[OnOpenAsset]` open a separate window                                                                      |
| `MultiZoneDragManipulator` / `MultiZonePanManipulator`     | Yes      | `MultiZoneDragManipulatorTests.cs`, `MultiZonePanManipulatorTests.cs`,                                                  |                                                                                                                                |
| `ZoneNodeLinkManipulator` / `ZoneNodeGroupDragManipulator` | Yes      | `ZoneNodeLinkManipulatorTests.cs`, `ZoneNodeGroupDragManipulatorTests.cs`                                               |                                                                                                                                |
| `MultiZoneViewer`                                          | Partial  | `MultiZoneViewer{x}Tests.cs`                                                                                            | `CaptureAllZones` skipped (covered via other tests)                                                                            |
| `SceneReferencePropertyDrawer`                             | Yes      | `SceneReferencePropertyDrawerTests.cs`                                                                                  |                                                                                                                                |

## License

Internal package — Low Def Mustard Games. See GIT LICENSE file for further details.
