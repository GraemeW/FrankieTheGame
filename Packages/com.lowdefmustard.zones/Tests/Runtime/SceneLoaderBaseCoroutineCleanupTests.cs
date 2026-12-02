using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Zones.Tests
{
    public class SceneLoaderBaseCoroutineCleanupTests
    {
        // Tested:
        //  - A fader-less load stopped part-way (loader component disabled, or its GameObject deactivated) - releases the loading flag + warns, skips the callback, and the next load is accepted
        //  - A hosted load refused at the guard (another load running) - leaves the other load's flag alone when the loader is disabled
        //  - Destroying the loader clears the static loader references that point at it
        //  - Delayed destroy - stopped by disabling the loader (entries left for teardown);  requested on an inactive loader (no error, nothing destroyed)
        //  - FaderBase - disabling a fader mid-ZoneFade-load releases the loading flag
        // Not Tested:
        //  - A stop during the Addressables scene load itself ~ the load is stopped in its delay (before any scene loads);  the release path is the same
        // Note:  The fader case sets the fader's internal isLoadingZone + the loading flag directly ~ reaching that state for real needs a scene load replacing the test scene

        // Const
        private const string _unusedSceneGuid = "00000000000000000000000000000002"; // Never reached ~ the loads stop in their delay
        private const float _loadDelaySeconds = 5f;
        private static readonly Regex _abandonedWarning = new("A scene load was stopped part-way");

        // State
        private readonly TestObjectTracker tracker = new();
        private CleanupSceneLoader loader;
        private Zone zone;
        private bool callbackInvoked;
        private bool originalIsCurrentlyLoading;
        private Zone originalCurrentZone;
        private Zone originalLastZone;
        private SceneLoaderBase originalActiveSceneLoaderBase;
        private SceneLoaderBase<TestSceneType> originalActiveSceneLoader;

        // Data Structures
        private enum TestSceneType { None, TestScene }

        private class CleanupSceneLoader : SceneLoaderBase<TestSceneType> { }

        private class CleanupTestFader : FaderBase<TestSceneType>
        {
            protected override TestSceneType GetSceneLoadTransitionType() => TestSceneType.TestScene;
            protected override void TriggerSave() { }
            protected override void TriggerLoad() { }
            protected override void SetOverlayAlpha(TestSceneType transitionType, float alpha) { }
            protected override void ResetOverlays() { }
        }

        #region Setup
        [SetUp]
        public void SetUp()
        {
            originalIsCurrentlyLoading = SceneLoaderBase.isCurrentlyLoading;
            originalCurrentZone = SceneLoaderBase.currentZone;
            originalLastZone = SceneLoaderBase.lastZone;
            originalActiveSceneLoaderBase = SceneLoaderBase.activeSceneLoaderBase;
            originalActiveSceneLoader = SceneLoaderBase<TestSceneType>.activeSceneLoader;
            SceneLoaderBase.isCurrentlyLoading = false;
            callbackInvoked = false;

            zone = tracker.Create<Zone>();
            zone.preventLocalizationForTests = true;
            zone.sceneReference = new SceneReference("SceneLoaderBaseCoroutineCleanupTests_Unused") { sceneGuid = _unusedSceneGuid };

            loader = tracker.CreateComponent<CleanupSceneLoader>("CleanupSceneLoader"); // Awake sets it as the active loader
            var lookup = new ZoneSceneTypeLookup<TestSceneType>();
            lookup.Set(TestSceneType.TestScene, zone);
            loader.zoneSceneTypeLookup = lookup;
        }

        [TearDown]
        public void TearDown()
        {
            tracker.DestroyAll();
            SceneLoaderBase.isCurrentlyLoading = originalIsCurrentlyLoading;
            SceneLoaderBase.currentZone = originalCurrentZone;
            SceneLoaderBase.lastZone = originalLastZone;
            SceneLoaderBase.activeSceneLoaderBase = originalActiveSceneLoaderBase;
            SceneLoaderBase<TestSceneType>.activeSceneLoader = originalActiveSceneLoader;
        }
        #endregion

        #region Helpers
        private void StartDelayedLoad()
        {
            SceneLoaderBase<TestSceneType>.LoadSceneByType(TestSceneType.TestScene, new SceneLoadRequest(() => callbackInvoked = true, _loadDelaySeconds, false));
            Assert.IsTrue(SceneLoaderBase.isCurrentlyLoading, "Precondition:  the load should be waiting in its delay");
        }

        private IEnumerator AssertLoadReleased()
        {
            yield return TestWait.Frames(2);
            Assert.IsFalse(SceneLoaderBase.isCurrentlyLoading, "The stopped load kept the loading flag (every later load would be refused)");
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
        public IEnumerator OnDisable_AfterLoadRefusedAtOnce_LeavesOtherLoadsFlag()
        {
            SceneLoaderBase.isCurrentlyLoading = true; // Another host's load in progress
            loader.StartHostedZoneLoad(zone, 0f, _ => callbackInvoked = true);

            loader.enabled = false;
            yield return null;

            Assert.IsTrue(SceneLoaderBase.isCurrentlyLoading, "Disabling the loader released a load it wasn't running");
            Assert.IsTrue(callbackInvoked, "The refused load should still report its failure");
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

        [UnityTest]
        public IEnumerator FaderOnDisable_MidZoneFadeLoad_ReleasesLoadingFlag()
        {
            var fader = tracker.CreateComponent<CleanupTestFader>("CleanupTestFader");
            yield return null; // Awake/OnEnable/Start
            fader.isLoadingZone = true;
            SceneLoaderBase.isCurrentlyLoading = true;
            LogAssert.Expect(LogType.Warning, _abandonedWarning);

            fader.gameObject.SetActive(false);

            Assert.IsFalse(SceneLoaderBase.isCurrentlyLoading);
            Assert.IsFalse(fader.isLoadingZone);
        }
        #endregion
    }
}
