#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Zones.Tests
{
    [PrebuildSetup(typeof(ScratchSceneFixtureSetup))]
    [PostBuildCleanup(typeof(ScratchSceneFixtureSetup))]
    public class FaderBaseZoneFadeTests
    {
        // Tested:
        //  - FadeToZone's order of operations around the scene loader's load:  fade in -> peak -> save -> preload -> restore -> prepare -> fade out -> complete -> save
        //      - the session restore (CreateSessionRestore) goes to the loader, which runs it as the scene goes live (SceneLoaderBaseSceneRestoreTests covers the timing)
        //  - FadeToZone while the loader is busy - refused up front (returns false, no fade, no save / restore)
        //  - Load refused at the peak (the loader turned busy during the fade in) skips the restore (nothing loaded), calls onLoadFailed, then fades out
        //  - Load that fails (missing scene) skips the restore (the old scene stays live), calls onLoadFailed before onFadeOut, then fades out
        //  - onLoadFailed isn't called for a successful load, an up-front refusal (FadeToZone returns false instead), or a halt once the scene is live
        //  - The fader interrupted (quick fade) or disabled mid-load - the load carries on + completes on the loader, and the live scene is still restored
        //  - The loader disabled mid-prepare (new scene already live, so already restored) - the fader is released (load reported loaded) + fades out (no hang at the peak)
        //  - The loader disabled mid-preload (scene not loaded) - no restore, onLoadFailed, then fades out
        //  - FadeToSceneType - runs the mapped zone through the zone fade;  interrupts a running fade (no dropped game over);  no fader falls back to a plain load
        //      - its onLoadFailed is called exactly once for an unmapped scene type, a busy loader (refused up front), and a failed load
        // Not Tested:
        //  - A restore that throws - implementers must not throw (the load's coroutine would end without completing, stranding the fade at its peak)
        // Notes:
        //  - Runtime-compiled since scene loads (Addressables.LoadSceneAsync) are runtime-only (editor-wrapped for the scratch scene's GUID + field injection)
        //  - Loader + fader are DontDestroyOnLoad ~ both have to outlive the Single-mode load

        // Const
        private const string _fadeInStep = "fadeIn";
        private const string _fadePeakStep = "fadePeak";
        private const string _saveStep = ZoneFadeTestFader.saveStep;
        private const string _prepareStep = HoldingSceneLoader.prepareStep;
        private const string _preloadStep = TestSceneRestore.preloadStep;
        private const string _restoreStep = TestSceneRestore.restoreStep;
        private const string _fadeOutStep = "fadeOut";
        private const string _fadeCompleteStep = "fadeComplete";
        private const string _loadFailedStep = "loadFailed";
        private const float _timeoutSeconds = 10f;
        [NoAutoStaticsCleanup] private static readonly Regex _haltedLoadWarning = new("A scene load was stopped part-way");

        // State
        private readonly TestObjectTracker tracker = new();
        private readonly List<string> steps = new();
        private readonly ScratchSceneLoadScaffold scratchScene = new("PostZoneFadeTestCleanup");
        private HoldingSceneLoader loader;
        private ZoneFadeTestFader fader;
        private Zone zone;
        private SceneLoaderStaticsSnapshot staticsSnapshot;
        private FaderBase<ZoneFadeTestTransitionType> originalActiveFader;

        #region Setup
        [UnitySetUp]
        public IEnumerator UnitySetUp()
        {
            staticsSnapshot = SceneLoaderStaticsSnapshot.Capture();
            originalActiveFader = FaderBase<ZoneFadeTestTransitionType>.activeFader;
            steps.Clear();
            SceneStartProbe.startCount = 0;

            zone = ScratchSceneLoadScaffold.CreateScratchZone(tracker);

            GameObject loaderObject = tracker.CreateGameObject("HoldingSceneLoader");
            Object.DontDestroyOnLoad(loaderObject);
            loader = loaderObject.AddComponent<HoldingSceneLoader>();
            loader.steps = steps;
            var lookup = new ZoneSceneTypeLookup<TestSceneType>();
            lookup.Set(TestSceneType.TestScene, zone);
            loader.zoneSceneTypeLookup = lookup;

            GameObject faderObject = tracker.CreateGameObject("ZoneFadeTestFader");
            Object.DontDestroyOnLoad(faderObject);
            faderObject.SetActive(false); // Hook up the loader before Awake / OnEnable
            fader = faderObject.AddComponent<ZoneFadeTestFader>();
            SerializedFieldInjector.Set(fader, FaderBase<ZoneFadeTestTransitionType>.sceneLoaderField, loader);
            fader.steps = steps;
            fader.loader = loader;
            fader.fadeInTimer = 0.05f;
            fader.fadeOutTimer = 0.05f;
            fader.zoneFadeTimerMultiplier = 1f;
            faderObject.SetActive(true); // OnEnable sets it as the active fader

            yield return null; // Start
        }

        [UnityTearDown]
        public IEnumerator UnityTearDown()
        {
            tracker.DestroyAll();
            staticsSnapshot.Restore();
            FaderBase<ZoneFadeTestTransitionType>.activeFader = originalActiveFader;
            yield return scratchScene.ResetToCleanupScene();
        }
        #endregion

        #region Helpers
        private void FadeToZone()
        {
            var triggers = new FaderEventTriggers<ZoneFadeTestTransitionType>(_ => steps.Add(_fadeInStep), () => steps.Add(_fadePeakStep), () => steps.Add(_fadeOutStep), () => steps.Add(_fadeCompleteStep), () => steps.Add(_loadFailedStep));
            Assert.IsTrue(FaderBase<ZoneFadeTestTransitionType>.FadeToZone(zone, triggers));
        }

        private IEnumerator WaitForFadeEnd()
        {
            yield return TestWait.Until(() => fader.GetFadePhase() == FadePhase.Idle && !loader.isLoading, _timeoutSeconds);
            yield return TestWait.Frames(2); // The trailing save
        }

        private IEnumerator FadeToZoneAndHoldMidPreload()
        {
            fader.holdPreload = true;
            FadeToZone();
            yield return TestWait.Until(() => fader.lastRestore is { isPreloading: true }, _timeoutSeconds);
            Assert.IsTrue(loader.isLoading, "Precondition:  the load should be held mid-preload");
        }

        private IEnumerator FadeToZoneAndHoldMidLoad()
        {
            loader.holdPrepare = true;
            FadeToZone();
            yield return TestWait.Until(() => loader.isPreparing, _timeoutSeconds);
            Assert.IsTrue(loader.isLoading, "Precondition:  the load should be held mid-prepare");
        }
        #endregion

        #region Tests
        [UnityTest]
        public IEnumerator ZoneFade_LoadsScene_RunsStepsInOrder()
        {
            FadeToZone();
            yield return WaitForFadeEnd();

            CollectionAssert.AreEqual(new[] { _fadeInStep, _fadePeakStep, _saveStep, _preloadStep, _restoreStep, _prepareStep, _fadeOutStep, _fadeCompleteStep, _saveStep }, steps);
            Assert.AreSame(zone, SceneLoaderBase.currentZone);
            Assert.AreEqual(ScratchSceneFixtureSetup.scratchSceneName, SceneManager.GetActiveScene().name);
        }

        [UnityTest]
        public IEnumerator ZoneFade_LoadsScene_RestoresOnceBeforeSceneStart()
        {
            FadeToZone();
            yield return WaitForFadeEnd();

            Assert.AreEqual(1, fader.lastRestore.restoreCount);
            Assert.AreEqual(0, fader.lastRestore.sceneStartsAtRestore, "The restore should land before the new scene's Start");
            Assert.AreSame(zone, fader.lastRestore.preloadZone);
        }

        [UnityTest]
        public IEnumerator ZoneFade_SkipSessionSave_NoRestore()
        {
            var triggers = new FaderEventTriggers<ZoneFadeTestTransitionType>(_ => steps.Add(_fadeInStep), () => steps.Add(_fadePeakStep), () => steps.Add(_fadeOutStep), () => steps.Add(_fadeCompleteStep), () => steps.Add(_loadFailedStep));
            Assert.IsTrue(FaderBase<ZoneFadeTestTransitionType>.FadeToZone(zone, triggers, false));
            yield return WaitForFadeEnd();

            CollectionAssert.AreEqual(new[] { _fadeInStep, _fadePeakStep, _prepareStep, _fadeOutStep, _fadeCompleteStep }, steps);
            Assert.IsNull(fader.lastRestore, "No session save, so no session restore");
        }

        [UnityTest]
        public IEnumerator ZoneFade_LoaderBusy_RefusedUpFront()
        {
            loader.isLoading = true; // Another load running
            var triggers = new FaderEventTriggers<ZoneFadeTestTransitionType>(_ => steps.Add(_fadeInStep), () => steps.Add(_fadePeakStep), () => steps.Add(_fadeOutStep), () => steps.Add(_fadeCompleteStep), () => steps.Add(_loadFailedStep));

            Assert.IsFalse(FaderBase<ZoneFadeTestTransitionType>.FadeToZone(zone, triggers));
            yield return TestWait.Frames(2);

            Assert.AreEqual(FadePhase.Idle, fader.GetFadePhase());
            CollectionAssert.IsEmpty(steps, "No fade, so no callbacks or save / restore");
            loader.isLoading = false;
        }

        [UnityTest]
        public IEnumerator ZoneFade_LoadRefusedAtPeak_SkipsRestoreThenFadesOut()
        {
            string activeSceneBefore = SceneManager.GetActiveScene().name;

            FadeToZone();
            loader.isLoading = true; // Another load starts during the fade in
            yield return TestWait.Until(() => fader.GetFadePhase() == FadePhase.Idle, _timeoutSeconds);
            yield return TestWait.Frames(2);

            CollectionAssert.AreEqual(new[] { _fadeInStep, _fadePeakStep, _saveStep, _loadFailedStep, _fadeOutStep, _fadeCompleteStep, _saveStep }, steps);
            Assert.AreEqual(activeSceneBefore, SceneManager.GetActiveScene().name);
            loader.isLoading = false;
        }

        [UnityTest]
        public IEnumerator ZoneFade_InterruptedByQuickFadeMidLoad_LoadCompletesAndSceneRestored()
        {
            yield return FadeToZoneAndHoldMidLoad();

            Assert.IsTrue(FaderBase<ZoneFadeTestTransitionType>.FadeOutFromPeak());
            loader.holdPrepare = false;
            yield return WaitForFadeEnd();

            CollectionAssert.Contains(steps, _prepareStep);
            Assert.AreEqual(1, fader.lastRestore.restoreCount, "The live scene should still be restored (the loader owns the restore)");
            Assert.AreSame(zone, SceneLoaderBase.currentZone, "The load should still complete");
        }

        [UnityTest]
        public IEnumerator ZoneFade_FaderDisabledMidLoad_LoadCompletesAndSceneRestored()
        {
            yield return FadeToZoneAndHoldMidLoad();
            int resetsBefore = fader.resetCount;

            fader.enabled = false;
            Assert.AreEqual(FadePhase.Idle, fader.GetFadePhase());
            Assert.Greater(fader.resetCount, resetsBefore, "The overlays should be reset");
            loader.holdPrepare = false;
            yield return TestWait.Until(() => !loader.isLoading, _timeoutSeconds);
            yield return TestWait.Frames(2);

            CollectionAssert.Contains(steps, _prepareStep);
            Assert.AreEqual(1, fader.lastRestore.restoreCount, "The live scene should still be restored");
            Assert.AreSame(zone, SceneLoaderBase.currentZone, "The load should still complete");
        }

        [UnityTest]
        public IEnumerator ZoneFade_LoadFails_SkipsRestoreThenFadesOut()
        {
            string activeSceneBefore = SceneManager.GetActiveScene().name;
            ScratchSceneLoadScaffold.PointAtMissingScene(zone);
            ScratchSceneLoadScaffold.ExpectFailedLoadWarnings();

            FadeToZone();
            yield return WaitForFadeEnd();

            CollectionAssert.AreEqual(new[] { _fadeInStep, _fadePeakStep, _saveStep, _preloadStep, _loadFailedStep, _fadeOutStep, _fadeCompleteStep, _saveStep }, steps);
            Assert.AreEqual(activeSceneBefore, SceneManager.GetActiveScene().name);
        }

        [UnityTest]
        public IEnumerator ZoneFade_LoaderDisabledMidPreload_NoRestoreThenFadesOut()
        {
            string activeSceneBefore = SceneManager.GetActiveScene().name;
            yield return FadeToZoneAndHoldMidPreload();
            LogAssert.Expect(LogType.Warning, _haltedLoadWarning);

            loader.enabled = false;
            yield return TestWait.Until(() => fader.GetFadePhase() == FadePhase.Idle, _timeoutSeconds);
            yield return TestWait.Frames(2);

            CollectionAssert.AreEqual(new[] { _fadeInStep, _fadePeakStep, _saveStep, _loadFailedStep, _fadeOutStep, _fadeCompleteStep, _saveStep }, steps);
            Assert.AreEqual(0, fader.lastRestore.restoreCount);
            Assert.AreEqual(activeSceneBefore, SceneManager.GetActiveScene().name, "The scene load never started");
        }

        [UnityTest]
        public IEnumerator ZoneFade_LoaderDisabledMidPrepare_SceneLiveSoRestoredAndFadesOut()
        {
            yield return FadeToZoneAndHoldMidLoad();
            LogAssert.Expect(LogType.Warning, _haltedLoadWarning);

            loader.enabled = false;
            yield return TestWait.Until(() => fader.GetFadePhase() == FadePhase.Idle, _timeoutSeconds);
            yield return TestWait.Frames(2);

            Assert.AreEqual(FadePhase.Idle, fader.GetFadePhase(), "The fader shouldn't hang at the peak");
            CollectionAssert.AreEqual(new[] { _fadeInStep, _fadePeakStep, _saveStep, _preloadStep, _restoreStep, _fadeOutStep, _fadeCompleteStep, _saveStep }, steps);
        }

        [UnityTest]
        public IEnumerator FadeToSceneType_MappedZone_LoadsThroughZoneFade()
        {
            FaderBase<ZoneFadeTestTransitionType>.FadeToSceneType(TestSceneType.TestScene);
            yield return WaitForFadeEnd();

            CollectionAssert.AreEqual(new[] { _saveStep, _preloadStep, _restoreStep, _prepareStep, _saveStep }, steps);
            Assert.AreSame(zone, SceneLoaderBase.currentZone);
            Assert.AreEqual(ScratchSceneFixtureSetup.scratchSceneName, SceneManager.GetActiveScene().name);
        }

        [UnityTest]
        public IEnumerator FadeToSceneType_DuringRunningFade_InterruptsAndLoads()
        {
            Assert.IsTrue(FaderBase<ZoneFadeTestTransitionType>.Fade(ZoneFadeTestTransitionType.Zone, new FaderEventTriggers<ZoneFadeTestTransitionType>()));
            Assert.AreEqual(FadePhase.FadingIn, fader.GetFadePhase(), "Precondition:  a fade should be running");

            FaderBase<ZoneFadeTestTransitionType>.FadeToSceneType(TestSceneType.TestScene);
            yield return WaitForFadeEnd();

            CollectionAssert.Contains(steps, _restoreStep);
            Assert.AreSame(zone, SceneLoaderBase.currentZone, "The scene-type load shouldn't be dropped");
        }

        [UnityTest]
        public IEnumerator FadeToSceneType_NoFader_FallsBackToPlainLoad()
        {
            Object.Destroy(fader.gameObject);
            yield return null;
            LogAssert.Expect(LogType.Warning, new Regex("No fader found"));

            FaderBase<ZoneFadeTestTransitionType>.FadeToSceneType(TestSceneType.TestScene);
            yield return TestWait.Until(() => !loader.isLoading, _timeoutSeconds);

            CollectionAssert.AreEqual(new[] { _prepareStep }, steps, "No fade, so no save / restore");
            Assert.AreSame(zone, SceneLoaderBase.currentZone);
        }

        [UnityTest]
        public IEnumerator FadeToSceneType_UnmappedSceneType_CallsLoadFailedOnce()
        {
            var failedCount = 0;
            LogAssert.Expect(LogType.Error, new Regex("No zone mapped to scene type"));

            FaderBase<ZoneFadeTestTransitionType>.FadeToSceneType(TestSceneType.None, () => failedCount++);

            Assert.AreEqual(1, failedCount);
            Assert.AreEqual(FadePhase.Idle, fader.GetFadePhase());
            yield return null;
        }

        [UnityTest]
        public IEnumerator FadeToSceneType_LoaderBusy_CallsLoadFailedOnce()
        {
            var failedCount = 0;
            loader.isLoading = true; // Another load running

            FaderBase<ZoneFadeTestTransitionType>.FadeToSceneType(TestSceneType.TestScene, () => failedCount++);

            Assert.AreEqual(1, failedCount);
            Assert.AreEqual(FadePhase.Idle, fader.GetFadePhase());
            loader.isLoading = false;
            yield return null;
        }

        [UnityTest]
        public IEnumerator FadeToSceneType_LoadFails_CallsLoadFailedOnce()
        {
            var failedCount = 0;
            ScratchSceneLoadScaffold.PointAtMissingScene(zone);
            ScratchSceneLoadScaffold.ExpectFailedLoadWarnings();

            FaderBase<ZoneFadeTestTransitionType>.FadeToSceneType(TestSceneType.TestScene, () => failedCount++);
            yield return WaitForFadeEnd();

            Assert.AreEqual(1, failedCount);
            CollectionAssert.DoesNotContain(steps, _restoreStep);
        }
        #endregion
    }
}
#endif
