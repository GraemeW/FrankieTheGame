using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using System;
using System.Text.RegularExpressions;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Zones.Tests.Editor
{
    public class SceneLoaderBaseGenericTests
    {
        // Tested:
        //  - TryGetSceneTypeFadeTarget (FaderBase.FadeToSceneType's lookup) - mapped zone + save-session rule (game over w/o session save -> false);  unmapped scene type errors;  try while already loading refuses
        //  - new-game demo zone override - used for new-game scene types (null falls back to the lookup), ignored otherwise
        // Not Tested:
        //  - LoadSceneByType's load itself - runtime-only (see SceneLoaderBasePrepareLoadedSceneTests / SceneLoaderBaseCoroutineCleanupTests)

        // State
        private readonly TestObjectTracker tracker = new();
        private TypedTestSceneLoader loader;
        private Zone zone;
        private SceneLoaderStaticsSnapshot staticsSnapshot;
        private Func<Zone> originalDemoZoneOverrideProvider;

        // Data Structures
        private class GameOverTestSceneLoader : TypedTestSceneLoader
        {
            protected override bool IsGameOverSceneType(TestSceneType sceneType) => true;
            protected override bool ShouldSaveSessionOnGameOver() => false;
        }

        private class NewGameTestSceneLoader : TypedTestSceneLoader
        {
            protected override bool IsNewGameSceneType(TestSceneType sceneType) => true;
        }

        #region Setup
        [SetUp]
        public void SetUp()
        {
            staticsSnapshot = SceneLoaderStaticsSnapshot.Capture();
            originalDemoZoneOverrideProvider = SceneLoaderBase.demoZoneOverrideProvider;
            SceneLoaderBase.demoZoneOverrideProvider = null;

            loader = tracker.CreateGameObject("TypedTestSceneLoader").AddComponent<TypedTestSceneLoader>();

            var lookup = new ZoneSceneTypeLookup<TestSceneType>();
            zone = tracker.Create<Zone>();
            zone.preventLocalizationForTests = true;
            lookup.Set(TestSceneType.TestScene, zone);
            loader.zoneSceneTypeLookup = lookup;

            SceneLoaderBase<TestSceneType>.activeSceneLoader = loader;
        }

        [TearDown]
        public void TearDown()
        {
            staticsSnapshot.Restore();
            SceneLoaderBase.demoZoneOverrideProvider = originalDemoZoneOverrideProvider;
            tracker.DestroyAll();
        }
        #endregion

        #region Helpers
        private TLoader CreateLoader<TLoader>() where TLoader : SceneLoaderBase<TestSceneType>
        {
            var sceneLoader = tracker.CreateGameObject(typeof(TLoader).Name).AddComponent<TLoader>();
            sceneLoader.zoneSceneTypeLookup = loader.zoneSceneTypeLookup; // TestScene -> zone
            SceneLoaderBase<TestSceneType>.activeSceneLoader = sceneLoader;
            return sceneLoader;
        }
        #endregion

        #region Tests
        [Test]
        public void TryGetSceneTypeFadeTarget_MatchingSceneType_ReturnsZoneAndSavesSession()
        {
            Assert.IsTrue(SceneLoaderBase<TestSceneType>.TryGetSceneTypeFadeTarget(TestSceneType.TestScene, out Zone receivedZone, out bool shouldSaveSession));

            Assert.AreSame(zone, receivedZone);
            Assert.IsTrue(shouldSaveSession);
        }

        [Test]
        public void TryGetSceneTypeFadeTarget_SceneTypeWithNoAssignedZone_LogsErrorAndReturnsFalse()
        {
            // TestSceneType.None was never passed to lookup.Set, so it reconciles to a null Zone
            LogAssert.Expect(LogType.Error, new Regex(@"\[Zones\]\S* No zone mapped to scene type 'None'\."));

            Assert.IsFalse(SceneLoaderBase<TestSceneType>.TryGetSceneTypeFadeTarget(TestSceneType.None, out Zone receivedZone, out _));
            Assert.IsNull(receivedZone);
        }

        [Test]
        public void TryGetSceneTypeFadeTarget_WhileLoading_ReturnsFalse()
        {
            loader.isLoading = true;

            Assert.IsFalse(SceneLoaderBase<TestSceneType>.TryGetSceneTypeFadeTarget(TestSceneType.TestScene, out _, out _));
        }

        [Test]
        public void TryGetSceneTypeFadeTarget_GameOverSceneTypeThatShouldNotSaveSession_ReturnsNoSessionSave()
        {
            CreateLoader<GameOverTestSceneLoader>();

            Assert.IsTrue(SceneLoaderBase<TestSceneType>.TryGetSceneTypeFadeTarget(TestSceneType.TestScene, out _, out bool shouldSaveSession));
            Assert.IsFalse(shouldSaveSession);
        }

        [Test]
        public void TryGetSceneTypeFadeTarget_NewGameSceneTypeWithProvider_UsesProviderZone_SkipsLookup()
        {
            var providerZone = tracker.Create<Zone>();
            providerZone.preventLocalizationForTests = true;
            CreateLoader<NewGameTestSceneLoader>();
            SceneLoaderBase.demoZoneOverrideProvider = () => providerZone;

            Assert.IsTrue(SceneLoaderBase<TestSceneType>.TryGetSceneTypeFadeTarget(TestSceneType.TestScene, out Zone receivedZone, out _));
            Assert.AreSame(providerZone, receivedZone);
        }

        [Test]
        public void TryGetSceneTypeFadeTarget_NewGameSceneTypeWithProviderReturningNull_FallsBackToLookupZone()
        {
            CreateLoader<NewGameTestSceneLoader>();
            SceneLoaderBase.demoZoneOverrideProvider = () => null;

            Assert.IsTrue(SceneLoaderBase<TestSceneType>.TryGetSceneTypeFadeTarget(TestSceneType.TestScene, out Zone receivedZone, out _));
            Assert.AreSame(zone, receivedZone);
        }

        [Test]
        public void TryGetSceneTypeFadeTarget_NotNewGameSceneType_IgnoresProviderEvenIfSet()
        {
            var providerZone = tracker.Create<Zone>();
            providerZone.preventLocalizationForTests = true;
            SceneLoaderBase.demoZoneOverrideProvider = () => providerZone;

            Assert.IsTrue(SceneLoaderBase<TestSceneType>.TryGetSceneTypeFadeTarget(TestSceneType.TestScene, out Zone receivedZone, out _));
            Assert.AreSame(zone, receivedZone);
        }
        #endregion
    }
}
