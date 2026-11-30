# Assets - Scripts : Game Logic

## NameSpaces

The game logic for Frankie is broken down into the below high-level organization *(as defined by their corresponding namespaces)*:

|   Namespace   |                                                                               Detail                                                                               |       |                              Key Folders                              |
|:-------------:|:------------------------------------------------------------------------------------------------------------------------------------------------------------------:|:-----:|:---------------------------------------------------------------------:|
|   **Core**    |          Player singleton & state machine, persistent object spawner, game state modifier registration _(backed by com.lowdefmustard.gamestatemodifiers)_          |       |                            [Core](./Core/)                            |
|  **Saving**   |                               Save file manager _(backed by com.lowdefmustard.saving)_, and PlayerPrefs interfacing (game settings)                                |       |                          [Saving](./Saving/)                          |
|   **Sound**   |                                       Sound control for background music, music overrides, battle music, misc. sound effects                                       |       |                           [Sound](./Sound/)                           |
| **Rendering** |                                          Custom shader code, and display resolution / window logic, control & monitoring                                           |       |                       [Rendering](./Rendering/)                       |
|    **UI**     |                          UI-specific logic & menu interfacing _(backed by com.lowdefmustard.uibox)_ <br/> Grouped by `.UI` sub-namespaces                          |       |                              [UI](./UI/)                              |
|  **Control**  |        Object control/interaction _(backed by com.lowdefmustard.control)_, including: <br/> Player input/controllers, actor movement and NPC state handler         |       | [Control](./Control/) <br/> [CheckInteractions](./CheckInteractions/) |
|   **Stats**   |               Character attributes (e.g. impacting Combat), experience/level handlers & progression, party/party assist logic & relevant interfacing               |       |                           [Stats](./Stats/)                           |
|  **Combat**   |     Combat participant configuration/state, battle actions/skills & status effects, battle logistics (battle mat, rewards, NPC battle AI), world NPC spawners      |       |                          [Combat](./Combat/)                          |
| **Inventory** |                 Items (incl. wearables), wallet, inventory & equipment configuration/state, item-to-skill/action logic, shops/shopping, enemy loot                 |       |                       [Inventory](./Inventory/)                       |
|  **Quests**   |                                          Quest configurations incl. objectives/rewards, quest givers, quest list & state                                           |       |                          [Quests](./Quests/)                          |
|  **Speech**   | Dialogue system, including support for complex dialogue trees via Dialogue Nodes & Triggers - interfacing w/ predicate logic _(backed by com.lowdefmustard.utils)_ |       |                          [Speech](./Speech/)                          |
|   **World**   |                           Specific actor-object world interaction scripts - usually including public functions to call via Unity Events                            |       |                           [World](./World/)                           |
|   **Zones**   |                                 Intra- and inter-zone (scene) attributes & transition logic _(backed by com.lowdefmustard.zones)_                                  |       |                           [Zones](./Zones/)                           |
|   **Utils**   |                       Debugger & editor tools, Addressables Loader & Localization Tools _(backed by com.lowdefmustard.utils / localization)_                       |       |                           [Utils](./Utils/)                           |

## Assemblies

|         Assembly         |                                        Location                                        |                                                                     Notes                                                                      |
|:------------------------:|:--------------------------------------------------------------------------------------:|:----------------------------------------------------------------------------------------------------------------------------------------------:|
|       **Frankie**        |                           [Frankie.asmdef](./Frankie.asmdef)                           |                                        All runtime game logic under `Scripts/` (every namespace above)                                         |
|    **Frankie.Editor**    |             [Editor/Frankie.Editor.asmdef](./Editor/Frankie.Editor.asmdef)             |                Each feature-local `Editor/` folder joins it via a `Frankie.Editor.asmref` - add one to any new `Editor/` folder                |
|    **Frankie.Input**     |                          `UnityConfigurables/InputProfiles/`                           |                                            Generated `PlayerInput` wrapper + `StickToPadProcessor`                                             |
| **Frankie.Tests.Editor** | [Tests/Editor/Frankie.Tests.Editor.asmdef](./Tests/Editor/Frankie.Tests.Editor.asmdef) | Edit Mode tests - `internal` members are visible via [AssemblyInfo.cs](./AssemblyInfo.cs) + [Editor/AssemblyInfo.cs](./Editor/AssemblyInfo.cs) |
|    **Frankie.Tests**     |       [Tests/Runtime/Frankie.Tests.asmdef](./Tests/Runtime/Frankie.Tests.asmdef)       |                           Play Mode tests over the Player / WorldUIRoot / Fader prefabs (incl. shared test builders)                           |

## Standalone Packages

Several of the above namespaces implement common Low Def Mustard packages (as noted above) -- see each package's own README for full details.

|                Package                 |                                                                                   Summary                                                                                    |                                                                       Corresponds To                                                                       |
|:--------------------------------------:|:----------------------------------------------------------------------------------------------------------------------------------------------------------------------------:|:----------------------------------------------------------------------------------------------------------------------------------------------------------:|
|       `com.lowdefmustard.utils`        | General-purpose data structures/extensions, custom attribute drawers, the Predicates/Condition system, weighted probability, and the Sprite Animation Generator editor tool. |                                       **Utils** (fully) · base framework for each namespace's `Predicates/` folder                                         |
|      `com.lowdefmustard.control`       |           Controller/input-receiver framework, top-down movement & warp handling, collider-driven `MoveMesh` navmesh generation, A* pathfinding, and patrol paths.           |                                             **Control** (movement/pathfinding/input, not actor state machines)                                             |
| `com.lowdefmustard.gamestatemodifiers` |               Self-maintaining linkage between `GameStateModifier` assets (game-state-flagged ScriptableObjects) and the in-scene handlers that reference them               |        Cross-cutting — used for any scriptable objects that extend `GameStateModifier`, and with any `IGameStateModifierHandler`s that consume them        |
|    `com.lowdefmustard.localization`    |            `SimpleLocalizedString` inspector authoring workflow, `ILocalizable` entry-ownership contract, and automatic cleanup of orphaned localization entries.            | Cross-cutting — used wherever `[SimpleLocalizedString]` fields appear (**Core**, **Speech**, **UI**, **Quests**, **Stats**, **Inventory**, **Zones**, ...) |
|     `com.lowdefmustard.ruletiles`      |                              Custom Tilemap `RuleTile`s: sibling-tile recognition across separate tile assets, and random/animated rule tiles.                               |                                          Cross-cutting tile-authoring tool, not tied to a single namespace above                                           |
|       `com.lowdefmustard.saving`       |                       Save-data serialization, the `SaveableEntity`/`ISaveable` framework, and the `SaveEditor` in-editor save inspector/mutator tool.                       |                                  **Saving** (core mechanics & editor tooling, not project-specific save-slot management)                                   |
|       `com.lowdefmustard.uibox`        |                        Input-driven UI box architecture: cursor-navigable state machine, choice widgets, and `TextScanBox` scrolling/typewriter text.                        |                                                       **UI** (the `UIBox` architecture specifically)                                                       |
|       `com.lowdefmustard.zones`        |                            Zone/scene graph, Addressables-backed scene transitions & fading, and the `ZoneEditor`/`MultiZoneViewer` editor tools.                            |                                 **Zones** (graph, transitions, editor tooling, not the mini-map or zone-specific handlers)                                 |

### Package Dependencies

Internal (`com.lowdefmustard.*`) dependencies between the packages above:

- **`utils`** — no internal dependencies
- **`ruletiles`** — no internal dependencies
- **`saving`** — no internal dependencies
- **`control`** — depends on `utils`
- **`gamestatemodifiers`** — depends on `utils`
- **`localization`** — depends on `utils`
- **`uibox`** — depends on `control`, `utils`
- **`zones`** — depends on `utils`, `localization`

All packages are currently at version `0.1.0`. See `Packages/com.lowdefmustard.<name>/README.md` for each package's full contents, assembly structure, and design notes.

## Tests

Tests use Unity's built-in Test Framework (NUnit), run manually through the Test Runner. Game-logic coverage is currently sparse (just starting, majority test coverage to-date lives in LowDefMustard packages).  Thus:  only the areas below are tested (everything else so-far untested rather than deliberately excluded).

### Coverage at a glance

| Category                 | Types | Tested | Notes                                                                                                                       |
|--------------------------|:-----:|:------:|-----------------------------------------------------------------------------------------------------------------------------|
| Speech traversal         |   3   |   2    | `DialogueController` entry / exit is covered by the state flow tests below; random pick + choosing still untested           |
| Speech state flow        |   3   |   3    | Play Mode: empty / gated start, `onExitDialogue` timing, dialogue <-> cutscene queueing, trigger re-entrancy, closing retry |
| Player state machine     |   8   |   8    | Request dispatcher, `ActionMemory` queue, each state's request handling + fail-safes, listener ordering (Play Mode)         |
| Inventory trade          |   2   |   2    | `TradeMemory` shop checks; `Shop` entry + `transactionCompleted` relay (Play Mode)                                          |
| Combat controller retire |   1   |   1    | `BattleController` ExitComplete retire only (bus-driven); battle flow + swarm chain untested                                |
| Combat skill selection   |   4   |   3    | `SkillHandler` weighted picks, pool selection + reroll; `BattleAIPriority` untested (needs a live battle)                   |
| Combat skill editors     |   7   |   7    | Tree slot + pool typing / drops, `SkillSet` Open button, skill-name picker + rename fix-up, new pool entries at weight 1    |
| Speech graph skin        |   1   |   1†   | Guards `DialogueGraph.uss` against Graph Toolkit renaming the internal parts it styles                                      |
| Speech importer          |   1   |   1    | `.dialoguegraph` → `Dialogue`: sub-assets (readable names, node IDs), entry, wire order, conditions, keys, fileID stability |
| Speech localization sync |   2   |   2    | Reconcile plan (graph / table / last-synced) + line positions                                                               |
| Speech variables         |   8   |   8    | `{n}` formatter fail-safes; node ports + stash; catalog, picker, hook + overlay; implementers                               |
| Build-copy identity      |  26   |   26   | Lookups + matches hold across two copies of one asset (see notes below); identity checks only, not each type's full flow    |
| Addressables loading     |   5   |   5    | Splash cache gate, character prefab mapping + scene preload gathering, spawner load wait, wearable load / take-off          |
| Addressables data        |   5   |   5    | Project-data checks (see [Addressables guidelines](../AddressableAssetsData/README.md#checks)); a failure means data to fix |

### Detail by type

| Type                            | Tested  | Test file(s)                                                                                                                                                              | Notes                                                    |
|---------------------------------|---------|---------------------------------------------------------------------------------------------------------------------------------------------------------------------------|----------------------------------------------------------|
| `Dialogue`                      | Partial | [DialogueTraversalTests.cs](./Tests/Editor/Speech/DialogueTraversalTests.cs)                                                                                              | Localization entries not yet tested                      |
| `DialogueConditionNode`         | Yes     | [DialogueTraversalTests.cs](./Tests/Editor/Speech/DialogueTraversalTests.cs)                                                                                              |                                                          |
| `DialogueController`            | Partial | [DialogueStateFlowTests.cs](./Tests/Runtime/Speech/DialogueStateFlowTests.cs)                                                                                             | Random pick + choosing untested                          |
| `AIConversant`                  | Partial | [DialogueStateFlowTests.cs](./Tests/Runtime/Speech/DialogueStateFlowTests.cs)                                                                                             | `onExitDialogue` timing only                             |
| `DialogueTrigger`               | Partial | [DialogueStateFlowTests.cs](./Tests/Runtime/Speech/DialogueStateFlowTests.cs)                                                                                             | Node triggers untested                                   |
| `PlayerStateRequestDispatcher`  | Yes     | [PlayerStateRequestDispatcherTests.cs](./Tests/Editor/Core/PlayerStateRequestDispatcherTests.cs)                                                                          |                                                          |
| `ActionMemory`                  | Yes     | [ActionMemoryTests.cs](./Tests/Editor/Core/ActionMemoryTests.cs)                                                                                                          |                                                          |
| `WorldState`                    | Yes     | [WorldStateTests.cs](./Tests/Editor/Core/WorldStateTests.cs)                                                                                                              |                                                          |
| `TransitionState`               | Yes     | [TransitionStateTests.cs](./Tests/Editor/Core/TransitionStateTests.cs)                                                                                                    |                                                          |
| `CombatState`                   | Yes     | [CombatStateTests.cs](./Tests/Editor/Core/CombatStateTests.cs)                                                                                                            |                                                          |
| `CutSceneState`                 | Yes     | [CutSceneStateTests.cs](./Tests/Editor/Core/CutSceneStateTests.cs)                                                                                                        |                                                          |
| `DialogueState`                 | Yes     | [DialogueStateTests.cs](./Tests/Editor/Core/DialogueStateTests.cs)                                                                                                        |                                                          |
| `PlayerStateMachine`            | Partial | [PlayerStateOrderingTests.cs](./Tests/Runtime/Core/PlayerStateOrderingTests.cs)                                                                                           | Zone / combat transitions untested                       |
| `TradeMemory`                   | Yes     | [TradeMemoryTests.cs](./Tests/Editor/Core/TradeMemoryTests.cs)                                                                                                            |                                                          |
| `Shop`                          | Partial | [ShopStateFlowTests.cs](./Tests/Runtime/Inventory/ShopStateFlowTests.cs)                                                                                                  | Game state modifiers untested                            |
| `BattleController`              | Partial | [BattleControllerRetireTests.cs](./Tests/Runtime/Combat/BattleControllerRetireTests.cs)                                                                                   | ExitComplete retire only                                 |
| `SkillHandler`                  | Partial | [SkillHandlerTests.cs](./Tests/Runtime/Combat/SkillHandlerTests.cs), [SkillHandlerTreeSelectionTests.cs](./Tests/Runtime/Combat/SkillHandlerTreeSelectionTests.cs)        | Outro unsubscribe untested                               |
| `SkillPool`                     | Yes     | [SkillHandlerTests.cs](./Tests/Runtime/Combat/SkillHandlerTests.cs)                                                                                                       | via `SkillHandler`                                       |
| `SkillTree`                     | Partial | [SkillTreeWeightedSkillsTests.cs](./Tests/Editor/Combat/SkillTreeWeightedSkillsTests.cs)                                                                                  | Uses two in-project skills                               |
| `SkillBranchView`               | Partial | [SkillBranchViewTests.cs](./Tests/Editor/Combat/SkillBranchViewTests.cs)                                                                                                  | Dragging from the panel checked manually                 |
| `SkillPoolView`                 | Partial | [SkillPoolViewTests.cs](./Tests/Editor/Combat/SkillPoolViewTests.cs)                                                                                                      |                                                          |
| `SkillNodeStyle` skill fields   | Yes     | [SkillNodeFieldLayoutTests.cs](./Tests/Editor/Combat/SkillNodeFieldLayoutTests.cs)                                                                                        |                                                          |
| `SkillSetDrawer`                | Partial | [SkillSetDrawerTests.cs](./Tests/Editor/Combat/SkillSetDrawerTests.cs)                                                                                                    | Clicking Open checked manually (opens the window)        |
| `SkillReferenceDrawer`          | Yes     | [SkillReferenceDrawerTests.cs](./Tests/Editor/Combat/SkillReferenceDrawerTests.cs)                                                                                        |                                                          |
| `SkillReferenceRenameProcessor` | Yes     | [SkillReferenceRenameProcessorTests.cs](./Tests/Editor/Combat/SkillReferenceRenameProcessorTests.cs)                                                                      |                                                          |
| `SkillPool` entry defaults      | Yes     | [SkillPoolEntryDefaultsTests.cs](./Tests/Editor/Combat/SkillPoolEntryDefaultsTests.cs)                                                                                    | Through the inspector's add button                       |
| `BattleAIPriority`              | No      | -                                                                                                                                                                         | Needs a live battle (targets, predicates)                |
| `DialogueGraph.uss`             | Partial | [DialogueGraphSkinTests.cs](./Tests/Editor/Speech/DialogueGraphSkinTests.cs)                                                                                              | See below†                                               |
| `DialogueGraphImporter`         | Yes     | [DialogueGraphImporterTests.cs](./Tests/Editor/Speech/DialogueGraphImporterTests.cs)                                                                                      | Character labels use an existing project character       |
| `DialogueLocalizationPlan`      | Yes     | [DialogueLocalizationPlanTests.cs](./Tests/Editor/Speech/DialogueLocalizationPlanTests.cs)                                                                                |                                                          |
| `DialogueLinePositionPlanner`   | Yes     | [DialogueLinePositionPlannerTests.cs](./Tests/Editor/Speech/DialogueLinePositionPlannerTests.cs)                                                                          |                                                          |
| `DialogueVariableFormatter`     | Yes     | [DialogueVariableFormatterTests.cs](./Tests/Editor/Speech/DialogueVariableFormatterTests.cs)                                                                              |                                                          |
| `PartyMemberVariable`           | Yes     | [DialogueVariableImplementerTests.cs](./Tests/Editor/Speech/DialogueVariableImplementerTests.cs)                                                                          | Party built inactive from character assets               |
| `PlayerQuestion`                | Partial | [DialogueVariableImplementerTests.cs](./Tests/Editor/Speech/DialogueVariableImplementerTests.cs)                                                                          | name screen flow untested                                |
| `SpeechGraphNode`               | Partial | [SpeechGraphNodeVariableTests.cs](./Tests/Editor/Speech/SpeechGraphNodeVariableTests.cs)                                                                                  | Undo checked manually (headless GTK undo crashes editor) |
| `DialogueVariableCatalog`       | Yes     | [DialogueVariablePickerTests.cs](./Tests/Editor/Speech/DialogueVariablePickerTests.cs)                                                                                    |                                                          |
| `DialogueVariablePicker`        | Partial | [DialogueVariablePickerTests.cs](./Tests/Editor/Speech/DialogueVariablePickerTests.cs)                                                                                    | Popup open + click picking checked manually              |
| `DialogueVariableFieldHook`     | Partial | [DialogueVariablePickerTests.cs](./Tests/Editor/Speech/DialogueVariablePickerTests.cs)                                                                                    | Click interception checked manually                      |
| `DialogueVariablesOverlay`      | Partial | [DialogueVariablePickerTests.cs](./Tests/Editor/Speech/DialogueVariablePickerTests.cs)                                                                                    | Panel rows + drag checked manually                       |
| `DialogueGraphLocalizationSync` | No      | -                                                                                                                                                                         | N/A ~ tests that open graph windows set `suppressed`     |
| `CharacterProperties` matching  | Partial | [CharacterBuildCopyTests.cs](./Tests/Editor/Stats/CharacterBuildCopyTests.cs)                                                                                             |                                                          |
| `Progression`                   | Partial | [CharacterBuildCopyTests.cs](./Tests/Editor/Stats/CharacterBuildCopyTests.cs), [ProgressionLookupKeyTests.cs](./Tests/Editor/Stats/ProgressionLookupKeyTests.cs)          | Charts read the project asset                            |
| `Party` / `PartyAssist`         | Partial | [PartyBuildCopyTests.cs](./Tests/Editor/Stats/PartyBuildCopyTests.cs), [PartyWorldNPCBuildCopyTests.cs](./Tests/Runtime/Stats/PartyWorldNPCBuildCopyTests.cs)             | Party flow untested                                      |
| `InactiveParty`                 | Partial | [PartyBuildCopyTests.cs](./Tests/Editor/Stats/PartyBuildCopyTests.cs)                                                                                                     | Restore only (capture writes the session file)           |
| Party predicates                | Partial | [PartyBuildCopyTests.cs](./Tests/Editor/Stats/PartyBuildCopyTests.cs)                                                                                                     |                                                          |
| Combat character matching       | Partial | [CombatBuildCopyTests.cs](./Tests/Runtime/Combat/CombatBuildCopyTests.cs)                                                                                                 |                                                          |
| `Quest` / `QuestStatus`         | Partial | [QuestBuildCopyTests.cs](./Tests/Editor/Quests/QuestBuildCopyTests.cs)                                                                                                    |                                                          |
| `QuestList`                     | Partial | [QuestListBuildCopyTests.cs](./Tests/Runtime/Quests/QuestListBuildCopyTests.cs)                                                                                           | Quest matching only                                      |
| `Knapsack` / `WearablesLink`    | Partial | [InventoryBuildCopyTests.cs](./Tests/Runtime/Inventory/InventoryBuildCopyTests.cs), [WearablesLinkLoadTests.cs](./Tests/Runtime/Inventory/WearablesLinkLoadTests.cs)      |                                                          |
| `SoundEffects`                  | Partial | [SoundEffectsBuildCopyTests.cs](./Tests/Runtime/Sound/SoundEffectsBuildCopyTests.cs)                                                                                      | Per-pool clip dedupe only                                |
| Dialogue node matching          | Partial | [DialogueBuildCopyTests.cs](./Tests/Editor/Speech/DialogueBuildCopyTests.cs), [DialogueTriggerBuildCopyTests.cs](./Tests/Runtime/Speech/DialogueTriggerBuildCopyTests.cs) |                                                          |
| `AddressablesLoader`            | Partial | [AddressablesLoaderTests.cs](./Tests/Editor/Core/AddressablesLoaderTests.cs)                                                                                              | Splash gate itself checked manually                      |
| `CharacterPrefabCache`          | Partial | [CharacterPrefabCacheTests.cs](./Tests/Editor/Stats/CharacterPrefabCacheTests.cs)                                                                                         | Cache itself is utils' keyed cache                       |
| `CharacterPrefabScenePreload`   | Partial | [CharacterPrefabScenePreloadTests.cs](./Tests/Editor/Stats/CharacterPrefabScenePreloadTests.cs)                                                                           | Party / save side checked manually                       |
| `EnemySpawner`                  | Partial | [EnemySpawnerLoadWaitTests.cs](./Tests/Runtime/Combat/EnemySpawnerLoadWaitTests.cs)                                                                                       | Visibility / timer gating untested                       |
| Addressables project data       | Yes     | [Addressables{x}Tests.cs](./Tests/Editor/Core/)                                                                                                                           | Data checks: see guidelines README                       |

### Additional Test Notes

* See the [PlayerStateMachine README](./Core/PlayerStateMachine/README.md#tests) for what the player state tests assert and how the Play Mode rig is set up
* `ScratchAddressablePrefabFixtureSetup` (Play Mode `[PrebuildSetup]`) makes a bare addressable prefab in a scratch group
  * req'd for tests that load a prefab through an `AssetReference` without a project prefab's side effects
* `*BuildCopyTests` stand in for a player build, where an Addressables asset can exist twice (built-in copy referenced by scenes / non-addressable assets, and the Addressables copy)
  * The editor only ever has one, so `BuildCopyTestBuilders.CreateBuildCopy` makes a second object with the same name and data, and each test checks a lookup or match still treats the two as the same asset
  * Tests that destroy a `CombatParticipant` run in Play Mode: destroying a localizable MonoBehaviour in Edit Mode runs the localization deletion handler, which removes its string table entries
* `DialogueGraphSkinTests` opens a dialogue graph window from a scratch asset to check that every class, element name and type that the stylesheet selects still exists, and that they're not coloured in the default "Unity Gray"
  * It doesn't cover hover or selection states, or a surface drifting to a different/new colour
  * Header-strip sizing isn't checked due to unreliability in test
