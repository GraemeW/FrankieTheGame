#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Zones.Tests
{
    [PrebuildSetup(typeof(ScratchSceneFixtureSetup))]
    [PostBuildCleanup(typeof(ScratchSceneFixtureSetup))]
    public class SceneLoaderBasePrepareLoadedSceneTests
    {
        // Tested:
        //  - PrepareLoadedScene runs once per load, on the active loader, w/ the scene + zone current + the loading flag held, before completion - via each entry point:
        //      - LoadSceneByType (fader-less) ~ before sceneLoadedCallback
        //      - TryLoadZone (fader's zone transition) ~ before onLoadComplete(true)
        //      - TryLoadScene (save loads, by GUID) ~ zoned + zone-less (no current zone) scenes, before onLoadComplete(true)
        //  - A failed load (bad GUID) skips prepare (onLoadComplete(false))
        //  - TryLoadScene while loading is refused at once (returns false, never calls back, loads nothing)
        // Not Tested:
        //  - FaderBase.FadeToZone itself - see FaderBaseZoneFadeTests
        // Notes:
        //  - Runtime-compiled since scene loads (Addressables.LoadSceneAsync) are runtime-only;  editor-wrapped for the scratch scene's GUID
        //  - Loader is DontDestroyOnLoad ~ its coroutine has to outlive the Single-mode load

        // Const
        private const string _prepareStep = HoldingSceneLoader.prepareStep;
        private const string _callbackStep = "callback";
        private const string _failedStep = "failed";

        // State
        private readonly TestObjectTracker tracker = new();
        private readonly List<string> steps = new();
        private readonly ScratchSceneLoadScaffold scratchScene = new("PostPrepareLoadedSceneTestCleanup");
        private SceneLoaderStaticsSnapshot staticsSnapshot;
        private HoldingSceneLoader loader;
        private Zone zone;
        private string scratchSceneGuid;
        private Dictionary<string, Zone> originalZoneLookupCache;
        private Dictionary<string, Zone> originalSceneNameCache;
        private string activeSceneAtPrepare;
        private Zone zoneAtPrepare;
        private bool loadingFlagAtPrepare;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            staticsSnapshot = SceneLoaderStaticsSnapshot.Capture();
            originalZoneLookupCache = Zone.zoneLookupCache;
            originalSceneNameCache = Zone.sceneNameCache;
            steps.Clear();
            activeSceneAtPrepare = null;
            zoneAtPrepare = null;
            loadingFlagAtPrepare = false;

            scratchSceneGuid = ScratchSceneLoadScaffold.GetScratchSceneGuid();
            zone = ScratchSceneLoadScaffold.CreateScratchZone(tracker);

            GameObject loaderObject = tracker.CreateGameObject("HoldingSceneLoader");
            UnityEngine.Object.DontDestroyOnLoad(loaderObject);
            loader = loaderObject.AddComponent<HoldingSceneLoader>(); // Awake sets it as the active loader
            var lookup = new ZoneSceneTypeLookup<TestSceneType>();
            lookup.Set(TestSceneType.TestScene, zone);
            loader.zoneSceneTypeLookup = lookup;
            loader.onPrepare = RecordPrepare;
            Assert.AreSame(loader, SceneLoaderBase.activeSceneLoaderBase);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            staticsSnapshot.Restore();
            Zone.SeedCache(originalZoneLookupCache, originalSceneNameCache);
            tracker.DestroyAll();
            yield return scratchScene.ResetToCleanupScene();
        }
        #endregion

        #region Helpers
        private void RecordPrepare()
        {
            activeSceneAtPrepare = SceneManager.GetActiveScene().name;
            zoneAtPrepare = SceneLoaderBase.currentZone;
            loadingFlagAtPrepare = loader.isLoading;
            steps.Add(_prepareStep);
        }
        
        private void RecordCompletion(bool isLoaded) => steps.Add(isLoaded ? _callbackStep : _failedStep);

        private void AssertPreparedOnceThenCompleted(Zone expectedZone)
        {
            CollectionAssert.AreEqual(new[] { _prepareStep, _callbackStep }, steps);
            Assert.AreEqual(ScratchSceneFixtureSetup.scratchSceneName, activeSceneAtPrepare);
            Assert.AreSame(expectedZone, zoneAtPrepare);
            Assert.IsTrue(loadingFlagAtPrepare, "The load should be held through the prepare");
            Assert.IsFalse(loader.isLoading);
        }
        
        private IEnumerator LoadScene(string sceneGuid)
        {
            Assert.IsTrue(loader.TryLoadScene(sceneGuid, RecordCompletion));
            yield return TestWait.Until(() => !loader.isLoading, 10f);
        }
        
        private void SeedZoneCache(bool includeTestZone)
        {
            var zoneLookup = new Dictionary<string, Zone>();
            var sceneLookup = new Dictionary<string, Zone>();
            if (includeTestZone)
            {
                zoneLookup[zone.name] = zone;
                sceneLookup[ScratchSceneFixtureSetup.scratchSceneName] = zone;
            }
            Zone.SeedCache(zoneLookup, sceneLookup);
        }
        #endregion

        #region Tests
        [UnityTest]
        public IEnumerator LoadSceneByType_WithoutFader_PreparesOnceBeforeCallback()
        {
            SceneLoaderBase<TestSceneType>.LoadSceneByType(TestSceneType.TestScene, new SceneLoadRequest(() => steps.Add(_callbackStep), 0f));
            yield return TestWait.Until(() => steps.Count == 2, 10f);
            yield return TestWait.Frames(3);

            AssertPreparedOnceThenCompleted(zone);
        }

        [UnityTest]
        public IEnumerator LoadSceneByType_WithoutFaderLoadFails_SkipsPrepareAndCallback()
        {
            ScratchSceneLoadScaffold.PointAtMissingScene(zone);
            ScratchSceneLoadScaffold.ExpectFailedLoadWarnings();

            SceneLoaderBase<TestSceneType>.LoadSceneByType(TestSceneType.TestScene, new SceneLoadRequest(() => steps.Add(_callbackStep), 0f));
            yield return TestWait.Until(() => !loader.isLoading, 10f);
            yield return TestWait.Frames(3);

            Assert.IsFalse(loader.isLoading);
            CollectionAssert.IsEmpty(steps);
        }

        [UnityTest]
        public IEnumerator TryLoadZone_FaderTransitionPath_PreparesOnceBeforeCompletion()
        {
            Assert.IsTrue(loader.TryLoadZone(zone, 0f, RecordCompletion)); // The completion is where the zone fade runs its session restore
            yield return TestWait.Until(() => steps.Count == 2, 10f);
            yield return TestWait.Frames(3);

            AssertPreparedOnceThenCompleted(zone);
        }

        [UnityTest]
        public IEnumerator TryLoadScene_ZonedScene_SetsZoneAndPreparesBeforeCompletion()
        {
            SeedZoneCache(true);

            yield return LoadScene(scratchSceneGuid);
            yield return TestWait.Frames(3);

            AssertPreparedOnceThenCompleted(zone);
        }

        [UnityTest]
        public IEnumerator TryLoadScene_ZonelessScene_LoadsAndPreparesBeforeCompletion()
        {
            SeedZoneCache(false);

            yield return LoadScene(scratchSceneGuid);
            yield return TestWait.Frames(3);

            AssertPreparedOnceThenCompleted(null);
            Assert.IsNull(SceneLoaderBase.currentZone);
        }

        [UnityTest]
        public IEnumerator TryLoadScene_BadGuid_FailsWithoutPrepare()
        {
            SeedZoneCache(false);
            ScratchSceneLoadScaffold.ExpectFailedLoadWarnings();

            yield return LoadScene(ScratchSceneLoadScaffold.missingSceneGuid);

            CollectionAssert.AreEqual(new[] { _failedStep }, steps);
            Assert.IsFalse(loader.isLoading);
        }

        [UnityTest]
        public IEnumerator TryLoadScene_WhileLoading_IsRefusedAtOnce()
        {
            SeedZoneCache(true);
            loader.isLoading = true;
            string activeSceneBefore = SceneManager.GetActiveScene().name;

            Assert.IsFalse(loader.TryLoadScene(scratchSceneGuid, RecordCompletion));
            yield return TestWait.Frames(3);

            CollectionAssert.IsEmpty(steps, "A refusal never calls back");
            Assert.AreEqual(activeSceneBefore, SceneManager.GetActiveScene().name);
            loader.isLoading = false;
        }
        #endregion
    }
}
#endif
