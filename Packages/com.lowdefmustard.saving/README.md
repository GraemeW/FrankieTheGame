# Low Def Mustard Saving

Save-data serialization, the `SaveableEntity`/`ISaveable` framework, and the `SaveEditor` in-editor save inspector/mutator tool.

- **Package name:** `com.lowdefmustard.saving`
- **Version:** 0.1.0
- **Unity:** 6000.5+
- **Dependencies:** 
  - `com.unity.nuget.newtonsoft-json` 3.2.2
  - `com.lowdefmustard.core` 0.1.0 (`LDMLog`)
  - `com.lowdefmustard.utils` 0.1.0 (tests only ~ shared test utilities, e.g. `HeadlessEditorWindow`, `TestObjectTracker`)

## Installation

Add via the Unity Package Manager using a Git URL (adjust to your repo/path), or reference locally with `"com.lowdefmustard.saving": "file:../path/to/com.lowdefmustard.saving"` in your project's `manifest.json`.

## Assembly Structure

| Assembly                      | Root Namespace                | Platform    | References                                                      |
|-------------------------------|-------------------------------|-------------|-----------------------------------------------------------------|
| `LowDefMustard.Saving`        | `LowDefMustard.Saving`        | Runtime     | `LowDefMustard.Core`, `Newtonsoft.Json`                         |
| `LowDefMustard.Saving.Editor` | `LowDefMustard.Saving.Editor` | Editor only | `LowDefMustard.Core`, `LowDefMustard.Saving`, `Newtonsoft.Json` |

This package is intentionally decoupled from any project-specific save-slot management or game data model — see **Extension Hooks** below for how a consuming project wires itself in.

## Contents

### Core Save Types (`Runtime`)

- **`LoadPriority`** — `ObjectInstantiation` / `ObjectProperty`. Restore happens in two passes across all entities (see `SavingSystem` below) so that anything relying on another object already existing (`ObjectProperty`) runs after every object has had a chance to instantiate itself (`ObjectInstantiation`).
- **`SaveState`** — Serializable envelope pairing a `LoadPriority` with a Newtonsoft `JToken` payload (`state`). `TryGetState<T>()` deserializes the payload; construction always goes through `JToken.FromObject`.
- **`JTokenExtensions`** — `TryToObject<T>()` (safe scalar/object conversion off a `JToken` ~ treats null/undefined as "no data"), `TryParse(json, out JObject)` (false on malformed JSON or a non-object root) and `IsNullOrEmpty()`.
- **`SymmetricEncryptor`** — AES symmetric encrypt/decrypt of a string, keyed off an internal fixed passphrase (MD5-hashed to a key). `TryDecryptToString` never throws:  `false` on invalid base64, a length that isn't whole AES blocks, or bad PKCS7 padding. This is basic obfuscation of save files on disk, not a security-grade encryption scheme — don't rely on it to protect sensitive data.

### `ISaveableBase` / `ISaveable<T>` (`Runtime/SaveableInterface`)

- **`ISaveableBase`** — The interface any component implements to participate in saving: `GetLoadPriority()`, `CaptureState()`, `RestoreState(SaveState)`, plus default-implemented `IsCorePlayerState()` (false by default) and `ApplyFinishingTouches()` (no-op by default, called after all restore passes complete).
- **`ISaveable<T>`** — Extends `ISaveableBase` with a typed value (`ManualGetStateFromData(T)`, `TryManualGetDataFromState(SaveState, out T)`).
- **`ISaveableGroupRoot`** — Empty marker interface for identifying a hierarchy root (e.g. a player/party root) so `SaveEditor` doesn't re-pull the same entities when they also appear nested under that root.

### `SaveableEntity` (`Runtime/SaveableEntity.cs`)

Attach to any `GameObject` that needs its state saved. `SaveableEntity` is what `SavingSystem` looks for; it in turn collects every sibling component on the *same* GameObject implementing `ISaveable<T>` (it does **not** search children) and drives their capture/restore calls.

**Unique identifiers:** each `SaveableEntity` needs a stable ID to key the save file by. Two cases need different handling:
- **Recurring/fixed entities** (e.g. a specific named character) — set `uniqueIdentifier` to a fixed value by hand.
- **Generic/prefab-spawned entities** — leave `uniqueIdentifier` blank on the prefab; an instance-unique GUID is generated automatically once the instance exists in a scene.

Generating that GUID reliably is trickier than it sounds — `Awake()` alone breaks under GameObject duplication (the copy inherits the original's GUID), so uniqueness is instead checked continuously in `Update()`, editor-only, guarded so it doesn't fire while viewing a prefab in isolation (only the main stage, not prefab-isolation stages) and skipped entirely at runtime:
```csharp
private void Update()
{
    if (Application.IsPlaying(gameObject)) { return; }
    if (string.IsNullOrEmpty(gameObject.scene.path)) { return; }
    if (StageUtility.GetStage(gameObject) != StageUtility.GetMainStage()) { return; }
    // ...check + regenerate uniqueIdentifier if missing or a duplicate...
}
```
`ForcePreventSave()`/`IsSaveRestricted()` let an entity opt out of saving entirely (e.g. torn-down or transient objects).

### `SavingSystem` (`Runtime/SavingSystem.cs`)

Static entry point for all save/load I/O — file read/write (optionally AES-encrypted via `SymmetricEncryptor`, Newtonsoft-serialized), scene reload on load, and orchestrating capture/restore across every `SaveableEntity` in the scene:

- **`Save`/`TryGetLastScene`/`LoadWithinScene`/`Delete`/`ListSaves`** — top-level save-slot operations.
  - the last scene is an opaque scene key (`lastScene`):  whatever the project's scene loader loads by (e.g. Frankie passes the scene GUID)
  - `TryGetLastScene(saveFile, out sceneKey)`:  reads the key (warns + `false` when the save has none);  the project loads the scene, then restores from the save file itself (`LoadWithinScene(saveFile)`)
  - editor hooks (set by project editor code):  `editorIsSceneLoadable(key)` warns on unloadable manual edits, `editorGetActiveSceneKey()` gives the Save Editor the open scene's key
- **`CopySessionToSave`/`CopySaveToSession`/`CopySaveToSave`/`Append`** — session-vs-persisted-save copying, and appending a single entity's state into a session file without a full save pass.
- **`CopyCorePlayerStateToSave`** — captures only entities/components flagged `IsCorePlayerState()`. 
  - e.g. for a game-over save that shouldn't include full-world state like position
- **Corrupt saves fail gracefully, never throw** (bar file-system errors such as a locked file or a full disk):
  - an unreadable file (garbage, cut off, wrong envelope, undecryptable, non-object payload) logs a Warning and reads as an empty state ~ the same as a missing file
  - a malformed entity entry (not a JSON object) or component entry (not a `SaveState`) logs a Warning and is skipped;  the rest still restore
  - writes are atomic:  `<file>.sav.tmp`, then swapped in (`File.Replace` / `File.Move`);  `ListSaves` ignores `.tmp` files
- Restore runs in three passes per `RestoreState`: all entities' `ObjectInstantiation`-priority state, then all `ObjectProperty`-priority state, then `ApplyFinishingTouches()` on everything — see `LoadPriority` above.
- `Manual*` methods (`ManualGetFullState`, `ManualSave`, `ManualUpdateLastScene`, `ManualAddOverWriteToState`, ...) expose the same primitives `SaveEditor` needs to mutate a save file directly, without going through a live scene load/save cycle.
- `TryManualGetData(fullState, saveable, out T data)` reads one `ISaveable<T>` component's saved data from a `ManualGetFullState` result, without restoring it.

### Save Editor (`Editor/SaveEditor.cs` + supporting types)

Access via `Tools > Save Editor`. Lets you inspect and directly edit the contents of a save file against the currently open scene, without needing to actually run the game to reach a given state.

- **Layout:** a header (`New Save` creates an empty save in the next open slot and makes it current;  rename/duplicate the current save), a save-list panel (pick which save is "current" via `Set To Current`, copy to the next open slot, delete), and a main panel showing every `SaveableEntity` found in the open scene once `Load Scene Data` is clicked.
- **Entity cards** (`SaveableEntityCardData`) — one per `SaveableEntity`, listing a sub-card per `ISaveableBase` component. `Select Entity` focuses the GameObject in the scene view; selecting the GameObject in-scene scrolls/highlights its card. `Save Entity` writes just that entity; `Apply All Data` (in the header) writes everything at once.
- **Sub-cards** (`SaveableSubCardData`, abstract) — render/edit a single component's `SaveState`. Ships with `SimpleBoolSaveableSubCard`, `SimpleFloatSaveableSubCard`, `SimpleIntSaveableSubCard` (for `ISaveable<bool>`/`<float>`/`<int>`) and `GenericSaveableSubCard` as the always-available fallback ("SubCardView not implemented") for anything without a registered drawer.
  - Additional SubCard views must be generated via `RegisterSubCard` extension hooks - see below.
- **Sync status** — editing a field marks its sub-card (and rolls up to the entity card) "Volatile"/desynced (shown in a distinct color) until that entity is saved or the file is reloaded, so it's obvious what hasn't been persisted yet.
- **`PriorityRegistry<T>`** — small ordered-rule matcher (`Register(predicate, priority)` / `GetPriority(item)`) used to sort both entity cards and sub-cards; unmatched items sort last (`int.MaxValue`).
- **`SceneSelectorContext`** — passed to the optional `SaveEditor.sceneSelectorFactory` hook (see below) so a project can render its own "last saved scene" picker in place of the default read-only text field.

### Extension Hooks

The package ships no project-specific save-slot logic or game-data knowledge — a consuming project wires itself in via these seams:

- **`ISaveFileManagerAdapter` / `SaveFileManagerProvider` (`Editor/SaveFileManagerAdapter`)** — `SaveEditor` talks to save slots entirely through `SaveFileManagerProvider.current`, an `ISaveFileManagerAdapter` (list/set/create/copy/delete saves, current-save name, per-save summary info). 
  - The default is `NullSaveFileManagerAdapter`, a silent no-op.
  - Each project should assign its own adapter to `SaveFileManagerProvider.current` (typically via an `[InitializeOnLoad]` class) wrapping its actual save-slot manager.
- **`SaveableSubCardData.RegisterSubCard<T>(...)` / `RegisterSubCardPriority(...)`** — register a custom `SaveableSubCardData` factory for a given `ISaveableBase` type, and/or a sort priority for it, so project-specific components get a purpose-built editor UI.
- **`SaveableEntityCardData.RegisterEntityCardPriority(...)`** — sort priority for entity cards themselves (e.g. pinning a player/root entity to the top of the list).
- **`SaveEditor.sceneSelectorFactory`** — optional `Func<SceneSelectorContext, VisualElement>` to replace the default read-only "last saved scene" field with a project-specific scene picker.

## Design Notes

- No default `ISaveFileManagerAdapter` implementation ships with the package (`NullSaveFileManagerAdapter` is an inert stand-in) — a consuming project must supply and register its own before `SaveEditor` is functional.
- `ISaveFileManagerAdapter`/`SaveFileManagerProvider`/`NullSaveFileManagerAdapter` live in the `.Editor` assembly/namespace rather than Runtime, since `SaveEditor` is their only consumer and it's editor-only. 
  - Any future runtime code needing save-file info should go through the consuming project's own save-file manager directly, not through this editor-tooling seam.
- `SaveableEntityCardData` and its factory methods take a `GameObject` prefab directly (rather than any richer project-specific data type) to keep this package free of dependencies on a particular game's data model.

## Tests

| Assembly                            | Root Namespace                      | Platform    | References                                                                                                                                                                              |
|-------------------------------------|-------------------------------------|-------------|-----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `LowDefMustard.Saving.Tests`        | `LowDefMustard.Saving.Tests`        | Runtime     | `LowDefMustard.Saving`, `LowDefMustard.Saving.Editor`, `LowDefMustard.Utils.Tests`, `Newtonsoft.Json`, `UnityEngine.TestRunner`, `UnityEditor.TestRunner`                               |
| `LowDefMustard.Saving.Tests.Editor` | `LowDefMustard.Saving.Tests.Editor` | Editor only | `LowDefMustard.Saving`, `LowDefMustard.Saving.Editor`, `LowDefMustard.Saving.Tests`, `LowDefMustard.Utils.Tests`, `Newtonsoft.Json`, `UnityEngine.TestRunner`, `UnityEditor.TestRunner` |

- The runtime test assembly holds only shared doubles + helpers (no tests) ~ every test is Edit Mode

### Coverage at a glance

| Category                            | Tested / Total | Notes                                                                                                                                                 |
|-------------------------------------|----------------|-------------------------------------------------------------------------------------------------------------------------------------------------------|
| Runtime pure-logic types            | 3 / 3          | `JTokenExtensions`, `SaveState`, `SymmetricEncryptor`                                                                                                 |
| Editor pure-logic types             | 3 / 3          | `PriorityRegistry<T>`, `NullSaveFileManagerAdapter` / `SaveFileManagerProvider`, `SceneSelectorContext` (N/A, trivial)                                |
| `SaveableEntity` / `SavingSystem`   | 2 / 2          | `ISaveable` test doubles (`TestSaveableComponent`, `TestGenericSaveable<T>`), file I/O, `LoadWithinScene` restore -> mid-restore entity instantiation |
| `SaveableEntityCardData` / SubCards | 6 / 6          | Static registries, sync-state, Generic/Bool/Float/Int subcard views via `HeadlessEditorWindow`, card constructor/save/UI                              |
| `SaveEditor` (EditorWindow)         | 1 / 1          | Header/selection/save-list rendering/button wiring, LoadSceneData/ApplyAllData, group-root parent filter, and lifecycle callbacks                     |

### Detail by type

| Type                               | Status  | Test file(s)                           | Notes                                                                              |
|------------------------------------|---------|----------------------------------------|------------------------------------------------------------------------------------|
| `JTokenExtensions`                 | Yes     | `JTokenExtensionsTests.cs`             |                                                                                    |
| `SaveState`                        | Yes     | `SaveStateTests.cs`                    |                                                                                    |
| `SymmetricEncryptor`               | Yes     | `SymmetricEncryptorTests.cs`           |                                                                                    |
| `PriorityRegistry<T>`              | Yes     | `PriorityRegistryTests.cs`             |                                                                                    |
| `NullSaveFileManagerAdapter`       | Yes     | `SaveFileManagerAdapterTests.cs`       |                                                                                    |
| `SaveFileManagerProvider`          | Yes     | `SaveFileManagerAdapterTests.cs`       |                                                                                    |
| `LoadPriority`                     | N/A     | --                                     | Bare enum, nothing to test                                                         |
| `SceneSelectorContext`             | N/A     | --                                     | Trivial data holder, nothing to test                                               |
| `SaveableEntity`                   | Partial | `SaveableEntityTests.cs`               | Editor-only `Update()` empty / duplicate GUID check skipped                        |
| `SavingSystem`                     | Yes     | `SavingSystemFileOperationsTests.cs`   |                                                                                    |
| ^-                                 | Yes     | `SavingSystemStateHelpersTests.cs`     |                                                                                    |
| ^-                                 | Yes     | `SavingSystemSceneIntegrationTests.cs` |                                                                                    |
| ^-                                 | Yes     | `SavingSystemSceneLoadTests.cs`        |                                                                                    |
| ^-                                 | Yes     | `SavingSystemManualReadTests.cs`       |                                                                                    |
| ^-                                 | Yes     | `SavingSystemCorruptFileTests.cs`      | File-system errors out of scope                                                    |
| `SaveableEntityCardData`           | Partial | `SaveableEntityCardDataTests.cs`       | `BuildFromCharacterPrefabWithCache` skipped (needs a game character prefab)        |
| `SaveableSubCardData` + subclasses | Yes     | `SaveableSubCardDataTests.cs`          |                                                                                    |
| `SaveEditor`                       | Partial | `SaveEditorTests.cs`                   | Last-scene box (`sceneSelectorFactory` / `SetLastSceneToCurrent`) checked manually |

### Test infrastructure

- `TestSaveableComponent.cs` -- scriptable `MonoBehaviour, ISaveableBase` test double
- `TestGenericSaveable.cs` -- scriptable `ISaveable<T>` test double (plain C#, no `MonoBehaviour`)
- `TestTypedSaveableComponent.cs` -- `MonoBehaviour, ISaveable<int>` test double (typed reads, e.g. `TryManualGetData`)
- `TestSaveFileManagerAdapter.cs` -- in-memory `ISaveFileManagerAdapter` (save list, current save, character info) swapped into `SaveFileManagerProvider` for `SaveEditor` tests
- `SaveableTestBuilders.SpawnSaveableEntity` -- tracked GameObject w/ a `SaveableEntity` + `TestSaveableComponent` (capture value, load priority, core-player-state flag)
- `TempSaveFiles` -- `PathFor` / `Delete` for `_TEMP_` save files (mirrors `SavingSystem`'s `persistentDataPath/<name>.sav`)
- `TestObjectTracker` / `SerializedFieldInjector` (from `com.lowdefmustard.utils`) -- tracked object cleanup;  setting private serialized fields (e.g. `SaveableEntity`'s unique ID)
- `HeadlessEditorWindow` (from `com.lowdefmustard.utils` test utilities) -- off-screen `EditorWindow` so `RegisterValueChangedCallback`/`ClickEvent` dispatch fires (`CreateOffscreenWindow` / `ShowOffscreen`, `SendClick`, `Close` in TearDown)
  - unattached elements silently skip dispatch on `.value` assignment and `SendEvent`

### Design Notes (testability)

- `PriorityRegistry<T>`, `SaveableSubCardData`, and `SaveableEntityCardData`'s static registries all expose paired `Unregister*` methods (alongside `Register*`), so tests can leave process-wide static state clean

## License

Internal package — Low Def Mustard Games. See GIT LICENSE file for further details.
