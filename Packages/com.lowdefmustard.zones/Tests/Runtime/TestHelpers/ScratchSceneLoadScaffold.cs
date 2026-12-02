#if UNITY_EDITOR
using System.Collections;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Zones.Tests
{
    public sealed class ScratchSceneLoadScaffold
    {
        // Notes:
        //  - Shared setup / teardown for Play Mode tests that load ScratchSceneFixtureSetup's scene (pair w/ its [PrebuildSetup] / [PostBuildCleanup])
        //  - Use one instance per test class ~ cleanup scene is made once and reused across that class's tests

        // Const
        public const string missingSceneGuid = "00000000000000000000000000000001"; // i.e. no asset
        public const string missingSceneName = "ScratchSceneLoadScaffold_NotAnAddressablesScene";

        // State
        private readonly string cleanupSceneName;
        private Scene cleanupScene;

        public ScratchSceneLoadScaffold(string cleanupSceneName)
        {
            this.cleanupSceneName = cleanupSceneName;
        }

        public static string GetScratchSceneGuid() => AssetDatabase.AssetPathToGUID(ScratchSceneFixtureSetup.scratchScenePath);

        public static Zone CreateScratchZone(TestObjectTracker tracker)
        {
            var zone = tracker.Create<Zone>();
            zone.preventLocalizationForTests = true;
            zone.hideFlags = HideFlags.HideAndDontSave;
            zone.sceneReference = new SceneReference(ScratchSceneFixtureSetup.scratchSceneName) { sceneGuid = GetScratchSceneGuid() };
            return zone;
        }

        public static void PointAtMissingScene(Zone zone) => zone.sceneReference = new SceneReference(missingSceneName) { sceneGuid = missingSceneGuid };

        public static void ExpectFailedLoadWarnings()
        {
            LogAssert.ignoreFailingMessages = true; // Addressables logs its own invalid key exception alongside ours
            LogAssert.Expect(LogType.Warning, new Regex($"Failed to load scene '{missingSceneGuid}'"));
            LogAssert.Expect(LogType.Warning, new Regex("Couldn't load .* - staying in the current scene"));
        }

        public IEnumerator ResetToCleanupScene()
        {
            if (!cleanupScene.IsValid()) { cleanupScene = SceneManager.CreateScene(cleanupSceneName); }

            Scene checkScratchScene = SceneManager.GetSceneByName(ScratchSceneFixtureSetup.scratchSceneName);
            if (checkScratchScene.IsValid()) { yield return SceneManager.UnloadSceneAsync(ScratchSceneFixtureSetup.scratchSceneName); }
            else { yield return null; }

            SceneManager.SetActiveScene(cleanupScene);
        }
    }
}
#endif
