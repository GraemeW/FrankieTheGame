#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Saving;
using LowDefMustard.Saving.Tests;
using LowDefMustard.Utils.Tests;
using LowDefMustard.Zones;
using Frankie.Saving;
using Frankie.Stats;
using Frankie.Zones;

namespace Frankie.Tests
{
    [PrebuildSetup(typeof(RestoreSceneFixtureSetup))]
    [PostBuildCleanup(typeof(RestoreSceneFixtureSetup))]
    public class RestoreSceneLoadTests
    {
        // Tested:
        //  - A restoring end-to-end scene load (Frankie's SceneLoader + SaveRestore, incl. the Player w/ project characters)
        //      - simple state (RestoreProbe) lands before the scene's Start, with finishing touches applied first
        //      - party members + a world NPC are spawned by the restore from preloaded prefabs ~ the party is in place by Start, no cache scene-load warnings
        //      - PrepareLoadedScene keeps the party, the world NPC + a scene user's character loaded, and releases a stale prefab
        //  - A zone fade round trip (Fader.FadeToZone into the same scene): live state -> session save at peak -> session restore before Start -> session save after
        // Not Tested:
        //  - The bundle deadlock itself ~ the Asset Database catalogue never deadlocks (ignored unless on it)
        //      -> a missed preload shows as the cache's Warning instead (the bundle build check covers it in any case)
        //  - Zone fade ordering in detail (+ busy / failed loads) as FaderBaseZoneFadeTests covers it
        // Notes:
        //  - Characters come from the CharacterProperties cache ~ inconclusive if the project has too few with prefabs
        //  - The probe's entity has a fixed ID (RestoreSceneFixtureSetup) to enable the save to target it
        //  - The zone fade writes the real session save, so we back it up in SetUp + put it back in TearDown

        // Const Tunables
        private const string _sceneLoaderPrefabPath = "Assets/Game/Core/CoreDep/SceneLoader.prefab";
        private const string _cleanupSceneName = "RestoreSceneLoadTests_Cleanup";
        private const string _sessionBackupFile = "_TEMP_RestoreSceneLoadTests_SessionBackup_SafeToDelete";
        [NoAutoStaticsCleanup] private static readonly string[] _cacheSceneLoadWarnings = { "during a scene load", "wasn't preloaded" };
        private const float _loadTimeoutSeconds = 20f;
        private const int _probeValue = 42;
        private const int _liveProbeValue = 77;

        // State
        private readonly TestObjectTracker tracker = new();
        private LogCapture warningCapture;
        private PlayerStateRig rig;
        private SceneLoaderBase loader;
        private bool? loadResult;
        private bool hasSessionBackup;
        
        private CharacterProperties partyA;
        private CharacterProperties partyB;
        private CharacterProperties worldNPC;
        private CharacterProperties sceneUserCharacter;
        private CharacterProperties staleCharacter;

        #region Setup
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            AddressablesTestCatalogue.IgnoreUnlessAssetDatabaseCatalog(); // Never risk the bundle deadlock in the editor
            CharacterPrefabCache.ReleaseAll();
            Zone.addressablesCache.Reset(); // Rebuilds with the fixture's scratch zone
            loadResult = null;
            BackUpSession();

            rig = new PlayerStateRig();
            yield return rig.Build();
            rig.KeepAcrossSceneLoads();
            PickCharacters();

            var loaderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(_sceneLoaderPrefabPath);
            Assert.IsNotNull(loaderPrefab, $"Missing scene loader prefab at '{_sceneLoaderPrefabPath}'");
            GameObject loaderObject = tracker.Track(Object.Instantiate(loaderPrefab));
            Object.DontDestroyOnLoad(loaderObject);
            loader = loaderObject.GetComponent<SceneLoaderBase>();

            RestoreProbeCharacterUser.charactersToPreload = new List<CharacterProperties> { sceneUserCharacter };
            warningCapture = new LogCapture(LogType.Warning);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            warningCapture?.Dispose();
            warningCapture = null;
            RestoreProbeCharacterUser.charactersToPreload = new List<CharacterProperties>();
            if (rig != null) { yield return rig.TearDown(); }
            tracker.DestroyAll();
            CharacterPrefabCache.ReleaseAll();
            Zone.addressablesCache.Reset(); // Drops the scratch zone before the fixture deletes it
            RestoreSession();

            yield return SceneTestUtility.ResetToCleanupScene(_cleanupSceneName, RestoreSceneFixtureSetup.sceneName);
        }
        #endregion

        #region Helpers
        private void BackUpSession()
        {
            string sessionPath = TempSaveFiles.PathFor(SaveFileManager.sessionFile);
            hasSessionBackup = File.Exists(sessionPath);
            if (hasSessionBackup) { File.Copy(sessionPath, TempSaveFiles.PathFor(_sessionBackupFile), true); }
        }

        private void RestoreSession()
        {
            TempSaveFiles.Delete(SaveFileManager.sessionFile);
            if (!hasSessionBackup) { return; }
            File.Move(TempSaveFiles.PathFor(_sessionBackupFile), TempSaveFiles.PathFor(SaveFileManager.sessionFile));
            hasSessionBackup = false;
        }
        
        private static List<string> GetSceneCharacterIDs() => Object.FindObjectsByType<BaseStats>().Where(baseStats => baseStats.gameObject.scene.name == RestoreSceneFixtureSetup.sceneName).Select(baseStats => baseStats.GetCharacterProperties().GetCharacterID()).ToList();
        private void PickCharacters()
        {
            var defaultMemberIDs = new HashSet<string>(rig.playerStateMachine.GetComponent<Party>().GetMembers().Select(member => member.GetCharacterProperties().GetCharacterID()));

            List<CharacterProperties> picked = CharacterTestPicker.PickDistinct(
                characterProperties => IsSpare(characterProperties) && CharacterTestPicker.IsRecruitable(characterProperties), // World NPC ~ strictest, so first
                IsSpareCharacter,
                IsSpareCharacter,
                characterProperties => IsSpare(characterProperties) && CharacterTestPicker.HasAnyPrefab(characterProperties),
                characterProperties => IsSpare(characterProperties) && CharacterTestPicker.HasAnyPrefab(characterProperties));
            (worldNPC, partyA, partyB, sceneUserCharacter, staleCharacter) = (picked[0], picked[1], picked[2], picked[3], picked[4]);
            return;

            // Local Functions
            bool IsSpareCharacter(CharacterProperties characterProperties) => IsSpare(characterProperties) && CharacterTestPicker.HasPrefab(characterProperties, CharacterPrefabType.Character);
            bool IsSpare(CharacterProperties characterProperties) => !defaultMemberIDs.Contains(characterProperties.GetCharacterID());
        }

        private JObject BuildSave()
        {
            List<string> partyIDs = CharacterProperties.GetCharacterIDs(new[] { partyA, partyB });
            var partyData = new PartySerializableSaveData(partyIDs, partyIDs, new Dictionary<string, SceneParentReferencePair> { [worldNPC.GetCharacterID()] = new(RestoreSceneFixtureSetup.sceneName, null) });
            string playerEntityID = rig.playerStateMachine.GetComponent<SaveableEntity>().GetUniqueIdentifier();

            return new JObject
            {
                [playerEntityID] = SaveStateTestBuilders.Entity<Party>(LoadPriority.ObjectInstantiation, partyData),
                [RestoreProbe.entityID] = SaveStateTestBuilders.Entity<RestoreProbe>(LoadPriority.ObjectProperty, _probeValue),
            };
        }

        private IEnumerator LoadWithSave()
        {
            Assert.IsTrue(loader.TryLoadScene(RestoreSceneFixtureSetup.GetSceneGuid(), isLoaded => loadResult = isLoaded, new SaveRestore(BuildSave())), "Precondition:  the load starts");
            yield return TestWait.Until(() => loadResult.HasValue, _loadTimeoutSeconds);
            Assert.AreEqual(true, loadResult, "The scene should load");
        }
        
        private IEnumerator FadeToScratchZone()
        {
            Zone scratchZone = Zone.GetFromSceneGuid(RestoreSceneFixtureSetup.GetSceneGuid());
            Assert.IsNotNull(scratchZone, "Precondition:  the fixture's scratch zone is in the zone cache");

            bool? isFadeComplete = null;
            Assert.IsTrue(Fader.FadeToZone(scratchZone, new FaderEventTriggers<TransitionType>(null, null, null, () => isFadeComplete = true, () => isFadeComplete = false)), "Precondition:  the fade starts");
            yield return TestWait.Until(() => isFadeComplete.HasValue, _loadTimeoutSeconds);
            Assert.AreEqual(true, isFadeComplete, "The zone fade should load its scene");
        }
        #endregion

        #region Tests
        [UnityTest]
        public IEnumerator LoadWithSave_SimpleState_LandsBeforeStartWithFinishingTouches()
        {
            yield return LoadWithSave();

            var probe = Object.FindAnyObjectByType<RestoreProbe>();
            Assert.IsNotNull(probe, "Precondition:  the scene's probe is live");
            Assert.IsFalse(probe.hadStartedAtRestore, "The restore should land before the scene's Start");
            Assert.AreEqual(_probeValue, probe.valueAtStart, "Start should see the restored value");
            Assert.IsTrue(probe.hadFinishingTouchesAtStart, "Finishing touches should run before Start");
        }

        [UnityTest]
        public IEnumerator LoadWithSave_SpawnedCharacters_InPlaceByStartFromPreloadedPrefabs()
        {
            yield return LoadWithSave();

            var probe = Object.FindAnyObjectByType<RestoreProbe>();
            CollectionAssert.AreEqual(new[] { partyA.GetCharacterID(), partyB.GetCharacterID() }, probe.partyIDsAtStart, "The restored party should be in place by the scene's Start");
            CollectionAssert.Contains(GetSceneCharacterIDs(), worldNPC.GetCharacterID(), "The saved world NPC should be spawned into the scene");
            CollectionAssert.IsEmpty(warningCapture.GetMatching(_cacheSceneLoadWarnings), "A restore read a prefab the preload didn't cover");
        }

        [UnityTest]
        public IEnumerator LoadWithSave_PrepareLoadedScene_KeepsTheSceneSetAndReleasesTheRest()
        {
            yield return CharacterPrefabCache.Preload(new[] { staleCharacter });
            Assert.IsTrue(CharacterPrefabCache.IsReady(new[] { staleCharacter }), "Precondition:  the stale prefab is loaded before the load");

            yield return LoadWithSave();

            Assert.IsTrue(CharacterPrefabCache.IsReady(new[] { partyA, partyB }), "The party's prefabs should stay loaded");
            Assert.IsTrue(CharacterPrefabCache.IsReady(new[] { worldNPC }), "The world NPC prefabs should stay loaded");
            Assert.IsTrue(CharacterPrefabCache.IsReady(new[] { sceneUserCharacter }), "The scene user's character should be loaded after the scene is up");
            Assert.IsFalse(CharacterPrefabCache.IsReady(new[] { staleCharacter }), "A prefab nothing in the new scene uses should be released");
        }

        [UnityTest]
        public IEnumerator FadeToZone_LiveState_RoundTripsThroughTheSessionBeforeStart()
        {
            yield return LoadWithSave(); // Into the scratch scene ~ a current zone, the save's party + world NPC live
            var liveProbe = Object.FindAnyObjectByType<RestoreProbe>();
            liveProbe.value = _liveProbeValue; // Live only ~ reaches the next scene through the fade's session save alone
            warningCapture.Dispose();
            warningCapture = new LogCapture(LogType.Warning);

            yield return FadeToScratchZone();

            var probe = Object.FindAnyObjectByType<RestoreProbe>();
            Assert.AreNotSame(liveProbe, probe, "Precondition:  the fade reloaded the scene");
            Assert.IsFalse(probe.hadStartedAtRestore, "The session restore should land before the scene's Start");
            Assert.AreEqual(_liveProbeValue, probe.valueAtStart, "Start should see the value saved to the session at the fade's peak");
            Assert.IsTrue(probe.hadFinishingTouchesAtStart, "Finishing touches should run before Start");
            CollectionAssert.AreEqual(new[] { partyA.GetCharacterID(), partyB.GetCharacterID() }, probe.partyIDsAtStart, "The session's party should be in place by Start");
            CollectionAssert.Contains(GetSceneCharacterIDs(), worldNPC.GetCharacterID(), "The session's world NPC should be spawned into the scene");
            CollectionAssert.IsEmpty(warningCapture.GetMatching(_cacheSceneLoadWarnings), "A session restore read a prefab the preload didn't cover");

            Assert.IsTrue(SavingSystem.TryGetLastScene(SaveFileManager.sessionFile, out string sessionSceneGuid), "The fade should save the session");
            Assert.AreEqual(RestoreSceneFixtureSetup.GetSceneGuid(), sessionSceneGuid, "The session's last scene should be the zone's");
        }
        #endregion
    }
}
#endif
