#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Utils;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Zones.Tests
{
    [PrebuildSetup(typeof(ScratchSceneFixtureSetup))]
    [PostBuildCleanup(typeof(ScratchSceneFixtureSetup))]
    public class SceneLoaderBaseSceneRestoreTests
    {
        // Tested:
        //  - A load with an ISceneRestore - preload -> restore -> prepare, each once
        //      - PreloadBeforeLoad finishes before the scene load starts (old scene still active, not flagged as loading), with the load's zone
        //      - RestoreOnSceneLive runs inside sceneLoaded:  the new scene active, isLoadingScene still set, the load still held, before the scene's Start
        //      - isLoadingScene clears once the restore returns
        //  - TryLoadScene (by GUID) also runs its restore
        //  - A failed load (missing scene) - preloads but never restores
        //  - The loader disabled mid-preload - reports failed, no restore, the scene load never starts
        //  - The loader disabled mid-scene-load (before sceneLoaded) - reports failed;  the scene still goes live, but the stale sceneLoaded doesn't restore
        // Not Tested:
        //  - A restore that throws - implementers must not throw (the flag still clears once the scene handle completes, but the load never completes)
        // Notes:
        //  - Runtime-compiled since scene loads (Addressables.LoadSceneAsync) are runtime-only;  the scratch scene holds a SceneStartProbe
        //  - Loader is DontDestroyOnLoad ~ its coroutine has to outlive the Single-mode load

        // Const
        private const float _loadTimeoutSeconds = 10f;
        [NoAutoStaticsCleanup] private static readonly Regex _haltedLoadWarning = new("A scene load was stopped part-way");

        // State
        private readonly TestObjectTracker tracker = new();
        private readonly ScratchSceneLoadScaffold scratchScene = new("PostSceneRestoreTestCleanup");
        private readonly List<string> steps = new();
        private SceneLoaderStaticsSnapshot staticsSnapshot;
        private HoldingSceneLoader loader;
        private TestSceneRestore restore;
        private Zone zone;
        private bool? loadResult;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            staticsSnapshot = SceneLoaderStaticsSnapshot.Capture();
            loadResult = null;
            steps.Clear();
            SceneStartProbe.startCount = 0;

            zone = ScratchSceneLoadScaffold.CreateScratchZone(tracker);

            GameObject loaderObject = tracker.CreateGameObject("HoldingSceneLoader");
            Object.DontDestroyOnLoad(loaderObject);
            loader = loaderObject.AddComponent<HoldingSceneLoader>();
            loader.steps = steps;
            restore = new TestSceneRestore { steps = steps, loader = loader };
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
        private void StartLoadZone() => Assert.IsTrue(loader.TryLoadZone(zone, 0f, isLoaded => loadResult = isLoaded, restore));

        private IEnumerator LoadZone()
        {
            StartLoadZone();
            yield return TestWait.Until(() => loadResult.HasValue, _loadTimeoutSeconds);
        }
        #endregion

        #region Tests
        [UnityTest]
        public IEnumerator TryLoadZone_WithRestore_PreloadsThenRestoresThenPrepares()
        {
            yield return LoadZone();

            Assert.AreEqual(true, loadResult);
            CollectionAssert.AreEqual(new[] { TestSceneRestore.preloadStep, TestSceneRestore.restoreStep, HoldingSceneLoader.prepareStep }, steps);
            Assert.AreEqual(1, restore.restoreCount);
        }

        [UnityTest]
        public IEnumerator TryLoadZone_WithRestore_PreloadEndsBeforeSceneLoad()
        {
            string activeSceneBefore = SceneManager.GetActiveScene().name;

            yield return LoadZone();

            Assert.AreSame(zone, restore.preloadZone);
            Assert.AreEqual(activeSceneBefore, restore.activeSceneAtPreloadEnd, "The old scene should still be active as the preload ends");
            Assert.IsFalse(restore.isLoadingSceneAtPreloadEnd, "The scene load shouldn't have started");
        }

        [UnityTest]
        public IEnumerator TryLoadZone_WithRestore_RestoresInSceneLoadedBeforeStart()
        {
            yield return LoadZone();

            Assert.AreEqual(ScratchSceneFixtureSetup.scratchSceneName, restore.activeSceneAtRestore, "The new scene should be active");
            Assert.IsTrue(restore.isLoadingSceneAtRestore, "The scene load should still be flagged (sync reads take the guarded path)");
            Assert.IsTrue(restore.loadHeldAtRestore, "The load should still be held");
            Assert.AreEqual(0, restore.sceneStartsAtRestore, "The restore should land before the new scene's Start");
            Assert.AreEqual(1, SceneStartProbe.startCount, "Precondition:  the scene's Start ran afterwards");
            Assert.IsFalse(AddressablesSceneLoadState.isLoadingScene, "The flag should clear once the restore returns");
        }

        [UnityTest]
        public IEnumerator TryLoadScene_WithRestore_Restores()
        {
            Assert.IsTrue(loader.TryLoadScene(ScratchSceneLoadScaffold.GetScratchSceneGuid(), isLoaded => loadResult = isLoaded, restore));
            yield return TestWait.Until(() => loadResult.HasValue, _loadTimeoutSeconds);

            Assert.AreEqual(true, loadResult);
            Assert.AreEqual(1, restore.restoreCount);
            Assert.AreEqual(0, restore.sceneStartsAtRestore);
        }

        [UnityTest]
        public IEnumerator TryLoadZone_LoadFails_PreloadsButNeverRestores()
        {
            ScratchSceneLoadScaffold.PointAtMissingScene(zone);
            ScratchSceneLoadScaffold.ExpectFailedLoadWarnings();

            yield return LoadZone();

            Assert.AreEqual(false, loadResult);
            CollectionAssert.AreEqual(new[] { TestSceneRestore.preloadStep }, steps);
            Assert.AreEqual(0, restore.restoreCount);
            Assert.IsFalse(AddressablesSceneLoadState.isLoadingScene);
        }

        [UnityTest]
        public IEnumerator TryLoadZone_LoaderDisabledMidPreload_ReportsFailedWithoutRestoreOrSceneLoad()
        {
            string activeSceneBefore = SceneManager.GetActiveScene().name;
            restore.holdPreload = true;
            StartLoadZone();
            yield return TestWait.Until(() => restore.isPreloading, _loadTimeoutSeconds);
            LogAssert.Expect(LogType.Warning, _haltedLoadWarning);

            loader.enabled = false;
            yield return TestWait.Frames(5);

            Assert.AreEqual(false, loadResult);
            Assert.AreEqual(0, restore.restoreCount);
            Assert.AreEqual(activeSceneBefore, SceneManager.GetActiveScene().name, "The scene load never started");
        }

        [UnityTest]
        public IEnumerator TryLoadZone_LoaderDisabledMidSceneLoad_StaleSceneLoadedDoesNotRestore()
        {
            StartLoadZone();
            yield return TestWait.Until(() => AddressablesSceneLoadState.isLoadingScene, _loadTimeoutSeconds);
            Assert.AreEqual(0, restore.restoreCount, "Precondition:  halted before the scene went live");
            LogAssert.Expect(LogType.Warning, _haltedLoadWarning);

            loader.enabled = false;
            yield return TestWait.Until(() => SceneManager.GetActiveScene().name == ScratchSceneFixtureSetup.scratchSceneName, _loadTimeoutSeconds);
            yield return TestWait.Frames(2);

            Assert.AreEqual(false, loadResult, "Halted before the scene went live, so reported as failed");
            Assert.AreEqual(0, restore.restoreCount, "The halted load's restore shouldn't run");
            Assert.IsFalse(AddressablesSceneLoadState.isLoadingScene, "The flag should still clear on sceneLoaded");
        }
        #endregion
    }
}
#endif
