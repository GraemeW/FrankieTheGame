using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Utils.Tests;
using Object = UnityEngine.Object;

namespace LowDefMustard.Zones.Tests
{
    public class SceneLoaderBaseCoroutineCleanupTests
    {
        // Tested:
        //  - A fader-less load stopped part-way (loader component disabled, or its GameObject deactivated) - releases the load + warns, skips the sceneLoadedCallback, and the next load is accepted
        //  - A zone load halted before its scene is live reports false to its caller (releases e.g. a waiting zone fade)
        //  - LoadSceneByType's sceneLoadFailedCallback - called exactly once for a halted load and for a request refused while loading (never alongside sceneLoadedCallback)
        //  - A second request in the same frame is refused (the load is held before its coroutine starts)
        //  - Destroying the loader clears the static loader references that point at it
        //  - Delayed destroy - stopped by disabling the loader (entries left for teardown);  requested on an inactive loader (no error, nothing destroyed)
        // Not Tested:
        //  - A stop during the Addressables scene load itself ~ the load is stopped in its delay (before any scene loads);  the release path is the same
        //  - A halt once the new scene is live (reports true) + the fader side of a halted load - see FaderBaseZoneFadeTests

        // Const
        private const string _unusedSceneGuid = "00000000000000000000000000000002"; // Never reached ~ the loads stop in their delay
        private const float _loadDelaySeconds = 5f;
        [NoAutoStaticsCleanup] private static readonly Regex _abandonedWarning = new("A scene load was stopped part-way");

        // State
        private SceneLoaderStaticsSnapshot staticsSnapshot;
        private readonly TestObjectTracker tracker = new();
        private TypedTestSceneLoader loader;
        private Zone zone;
        private bool callbackInvoked;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            staticsSnapshot = SceneLoaderStaticsSnapshot.Capture();
            callbackInvoked = false;

            zone = tracker.Create<Zone>();
            zone.preventLocalizationForTests = true;
            zone.sceneReference = new SceneReference("SceneLoaderBaseCoroutineCleanupTests_Unused") { sceneGuid = _unusedSceneGuid };

            loader = tracker.CreateComponent<TypedTestSceneLoader>("TypedTestSceneLoader"); // Awake sets it as the active loader
            var lookup = new ZoneSceneTypeLookup<TestSceneType>();
            lookup.Set(TestSceneType.TestScene, zone);
            loader.zoneSceneTypeLookup = lookup;
        }

        [TearDown]
        public void TearDown()
        {
            tracker.DestroyAll();
            staticsSnapshot.Restore();
        }
        #endregion

        #region Helpers
        private void StartDelayedLoad(Action onLoadFailed = null)
        {
            SceneLoaderBase<TestSceneType>.LoadSceneByType(TestSceneType.TestScene, new SceneLoadRequest(() => callbackInvoked = true, _loadDelaySeconds, onLoadFailed));
            Assert.IsTrue(loader.isLoading, "Precondition:  the load should be waiting in its delay");
        }

        private IEnumerator AssertLoadReleased()
        {
            yield return TestWait.Frames(2);
            Assert.IsFalse(loader.isLoading, "The stopped load wasn't released (every later load would be refused)");
            Assert.IsFalse(callbackInvoked, "A stopped load shouldn't report completion");
        }
        #endregion

        #region Tests
        [UnityTest]
        public IEnumerator OnDisable_ComponentDisabledMidLoad_ReleasesLoadingFlag()
        {
            StartDelayedLoad();
            LogAssert.Expect(LogType.Warning, _abandonedWarning);

            loader.enabled = false; // Unity alone wouldn't stop the coroutine here
            yield return AssertLoadReleased();

            loader.enabled = true;
            StartDelayedLoad(); // i.e. the next load is accepted
        }

        [UnityTest]
        public IEnumerator OnDisable_GameObjectDeactivatedMidLoad_ReleasesLoadingFlag()
        {
            StartDelayedLoad();
            LogAssert.Expect(LogType.Warning, _abandonedWarning);

            loader.gameObject.SetActive(false);
            yield return AssertLoadReleased();
        }

        [UnityTest]
        public IEnumerator OnDisable_MidZoneLoad_ReportsFalseToCaller()
        {
            bool? loadResult = null;
            Assert.IsTrue(loader.TryLoadZone(zone, _loadDelaySeconds, isLoaded => loadResult = isLoaded));
            LogAssert.Expect(LogType.Warning, _abandonedWarning);

            loader.enabled = false;

            Assert.AreEqual(false, loadResult, "The halt should report the load as failed in the same call");
            Assert.IsFalse(loader.isLoading);
            yield return null;
        }

        [UnityTest]
        public IEnumerator LoadSceneByType_Halted_CallsFailedCallbackOnce()
        {
            var failedCount = 0;
            StartDelayedLoad(() => failedCount++);
            LogAssert.Expect(LogType.Warning, _abandonedWarning);

            loader.enabled = false;
            yield return AssertLoadReleased();

            Assert.AreEqual(1, failedCount);
        }

        [UnityTest]
        public IEnumerator LoadSceneByType_WhileLoading_CallsFailedCallbackOnce()
        {
            StartDelayedLoad();
            var failedCount = 0;

            SceneLoaderBase<TestSceneType>.LoadSceneByType(TestSceneType.TestScene, new SceneLoadRequest(null, _loadDelaySeconds, () => failedCount++));

            Assert.AreEqual(1, failedCount, "The refusal should report in the same call");
            Assert.IsTrue(loader.isLoading, "The refusal shouldn't release the running load");
            LogAssert.Expect(LogType.Warning, _abandonedWarning);
            loader.enabled = false;
            yield return null;
        }

        [UnityTest]
        public IEnumerator TryLoadZone_SecondRequestSameFrame_IsRefused()
        {
            bool? secondResult = null;
            Assert.IsTrue(loader.TryLoadZone(zone, _loadDelaySeconds, _ => callbackInvoked = true));

            Assert.IsFalse(loader.TryLoadZone(zone, _loadDelaySeconds, isLoaded => secondResult = isLoaded));

            Assert.IsNull(secondResult, "A refusal never calls back");
            Assert.IsTrue(loader.isLoading, "The refusal shouldn't release the running load");
            LogAssert.Expect(LogType.Warning, _abandonedWarning);
            loader.enabled = false;
            yield return null;
        }

        [Test]
        public void OnDestroy_ActiveLoader_ClearsStaticReferences()
        {
            Assert.AreSame(loader, SceneLoaderBase.activeSceneLoaderBase);
            Assert.AreSame(loader, SceneLoaderBase<TestSceneType>.activeSceneLoader);

            Object.DestroyImmediate(loader.gameObject);

            Assert.IsNull(SceneLoaderBase.activeSceneLoaderBase);
            Assert.IsNull(SceneLoaderBase<TestSceneType>.activeSceneLoader);
        }

        [UnityTest]
        public IEnumerator QueueDelayedDestroy_LoaderDisabledBeforeFrame_LeavesEntries()
        {
            GameObject target = tracker.CreateGameObject("DelayedDestroyTarget");
            SceneLoaderBase.QueueDelayedDestroy(new List<GameObject> { target });

            loader.enabled = false;
            yield return TestWait.Frames(3);

            Assert.IsTrue(target != null, "A stopped delayed destroy still destroyed its entry");
        }

        [UnityTest]
        public IEnumerator QueueDelayedDestroy_LoaderInactive_DoesNothingWithoutError()
        {
            GameObject target = tracker.CreateGameObject("DelayedDestroyTarget");
            loader.gameObject.SetActive(false);

            SceneLoaderBase.QueueDelayedDestroy(new List<GameObject> { target }); // StartCoroutine on an inactive GameObject would log an error
            yield return TestWait.Frames(3);

            Assert.IsTrue(target != null);
        }
        #endregion
    }
}
