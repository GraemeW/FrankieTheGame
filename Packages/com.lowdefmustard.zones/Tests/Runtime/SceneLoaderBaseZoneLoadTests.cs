#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Zones.Tests
{
    [PrebuildSetup(typeof(ScratchSceneFixtureSetup))]
    [PostBuildCleanup(typeof(ScratchSceneFixtureSetup))]
    public class SceneLoaderBaseZoneLoadTests
    {
        // Tested:
        //  - TryLoadZone - loads the zone's scene, sets the current zone, releases the load, reports true
        //  - TryLoadZone while loading - refused at once (returns false, never calls back, starts nothing)
        //  - TryLoadZone on a scene that isn't an Addressables entry - warns, keeps the active scene + zone, reports false
        // Not Tested:
        //  - PrepareLoadedScene + TryLoadScene - see SceneLoaderBasePrepareLoadedSceneTests;  halted loads - see SceneLoaderBaseCoroutineCleanupTests
        // Notes:
        //  - This test MUST live in runtime-compiled environment because scene loads (Addressables.LoadSceneAsync) are runtime-only
        //      - entire test is wrapped in editor pragma since we require editor methods
        //  - Loader is DontDestroyOnLoad ~ its coroutine has to outlive the Single-mode load

        // Const
        private const float _loadTimeoutSeconds = 10f;

        // State
        private readonly TestObjectTracker tracker = new();
        private readonly ScratchSceneLoadScaffold scratchScene = new("PostSceneLoadTestCleanup");
        private SceneLoaderStaticsSnapshot staticsSnapshot;
        private TestSceneLoader loader;
        private Zone zone;
        private bool? loadResult;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            staticsSnapshot = SceneLoaderStaticsSnapshot.Capture();
            loadResult = null;

            zone = ScratchSceneLoadScaffold.CreateScratchZone(tracker);

            GameObject loaderObject = tracker.CreateGameObject("TestSceneLoader");
            Object.DontDestroyOnLoad(loaderObject);
            loader = loaderObject.AddComponent<TestSceneLoader>();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            staticsSnapshot.Restore();
            tracker.DestroyAll();
            yield return scratchScene.ResetToCleanupScene();
        }
        #endregion

        #region Helpers
        private IEnumerator LoadZone()
        {
            Assert.IsTrue(loader.TryLoadZone(zone, 0f, isLoaded => loadResult = isLoaded));
            yield return TestWait.Until(() => loadResult.HasValue, _loadTimeoutSeconds);
        }
        #endregion

        #region Tests
        [UnityTest]
        public IEnumerator TryLoadZone_LoadsScratchScene_SetsCurrentZoneAndReleasesLoad()
        {
            yield return LoadZone();

            Assert.AreEqual(true, loadResult);
            Assert.AreEqual(ScratchSceneFixtureSetup.scratchSceneName, SceneManager.GetActiveScene().name);
            Assert.AreSame(zone, SceneLoaderBase.GetCurrentZone());
            Assert.IsFalse(loader.isLoading);
        }

        [UnityTest]
        public IEnumerator TryLoadZone_WhileLoading_IsRefusedAtOnce()
        {
            loader.isLoading = true;
            string activeSceneBefore = SceneManager.GetActiveScene().name;

            Assert.IsFalse(loader.TryLoadZone(zone, 0f, isLoaded => loadResult = isLoaded));
            yield return TestWait.Frames(3);

            Assert.IsNull(loadResult, "A refusal never calls back");
            Assert.AreEqual(activeSceneBefore, SceneManager.GetActiveScene().name);
            loader.isLoading = false;
        }

        [UnityTest]
        public IEnumerator TryLoadZone_SceneNotAnAddressablesEntry_WarnsAndKeepsActiveSceneAndZone()
        {
            ScratchSceneLoadScaffold.PointAtMissingScene(zone);
            string activeSceneBefore = SceneManager.GetActiveScene().name;
            Zone zoneBefore = SceneLoaderBase.currentZone;
            ScratchSceneLoadScaffold.ExpectFailedLoadWarnings();

            yield return LoadZone();

            Assert.AreEqual(false, loadResult);
            Assert.AreEqual(activeSceneBefore, SceneManager.GetActiveScene().name);
            Assert.AreSame(zoneBefore, SceneLoaderBase.currentZone, "A failed load shouldn't switch the current zone");
            Assert.IsFalse(loader.isLoading);
        }
        #endregion
    }
}
#endif
