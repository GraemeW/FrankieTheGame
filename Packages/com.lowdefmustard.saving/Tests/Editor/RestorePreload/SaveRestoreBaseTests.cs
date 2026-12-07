using System.Collections;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Saving.Tests.Editor
{
    public class SaveRestoreBaseTests
    {
        // Tested:
        //  - GatherPreloads - runs each provider over every saved state of its type (skipping other entries + the last scene), into the subclass's context (with the target scene);  null context / provider list / delegate are safe
        //  - RestorePreloadProvider.For - keys the provider by the saveable type;  IsSet - false for default or a null delegate
        //  - RestorePreloadContextBase - carries the target scene name (null when unknown)
        //  - PreloadBeforeLoad - steps run prepare -> gather -> preload;  a null prepare is skipped (no extra yield);  no context skips the preload
        //  - RestoreOnSceneLive - restores the state read for the preload, even once the file is gone (read once)
        // Not Tested:
        //  - Bridging to a scene loader ~ the game's subclass (e.g. Frankie's SaveRestore);  the Zones Play Mode tests cover when the loader runs it

        // Const
        private const string _prepareStep = TestSaveRestore.prepareStep;
        private const string _gatherStep = TestSaveRestore.gatherStep;
        private const string _preloadStep = TestRestorePreloadContext.preloadStep;
        private const string _tempSaveFile = "_TEMP_SaveRestoreBase_SafeToDelete";
        private const string _targetScene = "SaveRestoreBaseTests_Scene";
        private static readonly string _stateKey = typeof(TestPreloadSaveable).ToString();

        // State
        private readonly TestObjectTracker tracker = new();

        #region Setup
        [TearDown]
        public void TearDown()
        {
            tracker.DestroyAll();
            TempSaveFiles.Delete(_tempSaveFile);
        }
        #endregion

        #region Helpers
        private static JObject Entity(int value) => new() { [_stateKey] = JToken.FromObject(new SaveState(LoadPriority.ObjectProperty, value)) };

        private static int Run(IEnumerator routine)
        {
            // Drains nested enumerators the way Unity would;  returns the routine's own yields
            var yieldCount = 0;
            while (routine.MoveNext())
            {
                yieldCount++;
                if (routine.Current is IEnumerator nested) { Run(nested); }
            }
            return yieldCount;
        }
        #endregion

        #region Tests
        [Test]
        public void GatherPreloads_RunsProviderOverEverySavedStateOfItsType()
        {
            var saveRestore = new TestSaveRestore(new JObject
            {
                ["lastScene"] = "00000000000000000000000000000006",
                ["EntityA"] = Entity(3),
                ["EntityB"] = Entity(8),
                ["OtherType"] = new JObject { ["Some.Other.Type"] = JToken.FromObject(new SaveState(LoadPriority.ObjectProperty, 99)) },
            });

            TestRestorePreloadContext context = saveRestore.GatherPreloads(_targetScene);

            Assert.AreEqual(_targetScene, context.GetTargetSceneName());
            CollectionAssert.AreEquivalent(new[] { 3, 8 }, context.values);
        }

        [Test]
        public void GatherPreloads_PassesTheContextToProviders()
        {
            var saveRestore = new TestSaveRestore(new JObject { ["EntityA"] = Entity(3) });

            TestRestorePreloadContext context = saveRestore.GatherPreloads(null); // The test provider adds nothing without a target scene

            Assert.IsNull(context.GetTargetSceneName());
            CollectionAssert.IsEmpty(context.values);
        }

        [Test]
        public void GatherPreloads_NullInputs_DoNothing()
        {
            var fullState = new JObject { ["EntityA"] = Entity(3) };
            var nullContext = new TestSaveRestore(fullState) { hasNullContext = true };
            var nullList = new TestSaveRestore(fullState) { providers = null };
            var nullDelegates = new TestSaveRestore(fullState) { providers = new[] { RestorePreloadProvider<TestRestorePreloadContext>.For<TestPreloadSaveable>(null), default } };

            Assert.IsNull(nullContext.GatherPreloads(_targetScene));
            CollectionAssert.IsEmpty(nullList.GatherPreloads(_targetScene).values);
            CollectionAssert.IsEmpty(nullDelegates.GatherPreloads(_targetScene).values);
        }

        [Test]
        public void ProviderFor_KeysBySaveableType()
        {
            Assert.AreEqual(typeof(TestPreloadSaveable), RestorePreloadProvider<TestRestorePreloadContext>.For<TestPreloadSaveable>(TestPreloadSaveable.AddRestorePreloads).saveableType);
        }

        [Test]
        public void ProviderIsSet_NeedsTypeAndDelegate()
        {
            Assert.IsTrue(RestorePreloadProvider<TestRestorePreloadContext>.For<TestPreloadSaveable>(TestPreloadSaveable.AddRestorePreloads).IsSet());
            Assert.IsFalse(RestorePreloadProvider<TestRestorePreloadContext>.For<TestPreloadSaveable>(null).IsSet());
            Assert.IsFalse(default(RestorePreloadProvider<TestRestorePreloadContext>).IsSet());
        }

        [Test]
        public void PreloadBeforeLoad_WithPrepare_PreparesThenGathersThenPreloads()
        {
            var saveRestore = new TestSaveRestore(new JObject { ["EntityA"] = Entity(3) }) { hasPrepare = true };

            Assert.AreEqual(2, Run(saveRestore.PreloadBeforeLoad(_targetScene)));

            CollectionAssert.AreEqual(new[] { _prepareStep, _gatherStep, _preloadStep }, saveRestore.steps);
            CollectionAssert.AreEqual(new[] { 3 }, saveRestore.lastContext.values);
        }

        [Test]
        public void PreloadBeforeLoad_NullPrepare_GathersThenPreloads()
        {
            var saveRestore = new TestSaveRestore(new JObject { ["EntityA"] = Entity(3) });

            Assert.AreEqual(1, Run(saveRestore.PreloadBeforeLoad(_targetScene)), "With no prepare step, the only yield should be the preload");

            CollectionAssert.AreEqual(new[] { _gatherStep, _preloadStep }, saveRestore.steps);
        }

        [Test]
        public void PreloadBeforeLoad_NullContext_SkipsThePreload()
        {
            var saveRestore = new TestSaveRestore(new JObject { ["EntityA"] = Entity(3) }) { hasNullContext = true };

            Assert.AreEqual(0, Run(saveRestore.PreloadBeforeLoad(_targetScene)));

            CollectionAssert.AreEqual(new[] { _gatherStep }, saveRestore.steps);
        }

        [Test]
        public void RestoreOnSceneLive_RestoresTheStateReadForThePreload()
        {
            (_, _, TestSaveableComponent component) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Player", "value1", LoadPriority.ObjectProperty);
            SavingSystem.Save(_tempSaveFile);
            component.restoreStateWasCalled = false;

            var saveRestore = new TestSaveRestore(_tempSaveFile);
            Run(saveRestore.PreloadBeforeLoad(_targetScene));
            TempSaveFiles.Delete(_tempSaveFile); // Proves the restore uses the held state, not a re-read
            saveRestore.RestoreOnSceneLive();

            Assert.IsTrue(component.restoreStateWasCalled);
            component.restoreStateReceivedValue.TryGetState(out string restoredValue);
            Assert.AreEqual("value1", restoredValue);
        }
        #endregion
    }
}
