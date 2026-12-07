using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Saving.Tests.Editor
{
    public class SavingSystemManualGetSavedStatesTests
    {
        // Tested:
        //  - ManualGetSavedStates - every entity's state for one saveable type, as captured by SaveableEntity.TryCaptureState
        //  - ManualGetSavedStates - skips non-entity entries (the last scene), entities without that type, malformed states, and other types' states
        //  - ManualGetSavedStates - empty for a null state or type

        // Const
        private const string _lastSceneKey = "lastScene";

        // State
        private readonly TestObjectTracker tracker = new();

        #region Setup
        [TearDown]
        public void TearDown() => tracker.DestroyAll();
        #endregion

        #region Helpers
        private (SaveableEntity, TestTypedSaveableComponent) CreateSaveable(string name, int value)
        {
            GameObject gameObject = tracker.CreateGameObject(name);
            var entity = gameObject.AddComponent<SaveableEntity>();
            var saveable = gameObject.AddComponent<TestTypedSaveableComponent>();
            saveable.value = value;
            return (entity, saveable);
        }

        private static void AddCapturedState(JObject fullState, SaveableEntity entity)
        {
            Assert.IsTrue(entity.TryCaptureState(null, out JToken entityState), "Precondition:  the entity captures");
            fullState[entity.GetUniqueIdentifier()] = entityState;
        }

        private static List<int> GetValues(JObject fullState) => SavingSystem.ManualGetSavedStates(fullState, typeof(TestTypedSaveableComponent))
            .Select(saveState => saveState.TryGetState(out int value) ? value : -1).ToList();
        #endregion

        #region Tests
        [Test]
        public void ManualGetSavedStates_TwoEntities_ReturnsEachState()
        {
            var fullState = new JObject();
            AddCapturedState(fullState, CreateSaveable("ManualGetSavedStates_A", 7).Item1);
            AddCapturedState(fullState, CreateSaveable("ManualGetSavedStates_B", 11).Item1);

            CollectionAssert.AreEquivalent(new[] { 7, 11 }, GetValues(fullState));
        }

        [Test]
        public void ManualGetSavedStates_SkipsNonEntityAndMismatchedEntries()
        {
            (SaveableEntity entity, TestTypedSaveableComponent saveable) = CreateSaveable("ManualGetSavedStates_Valid", 5);
            var fullState = new JObject
            {
                [_lastSceneKey] = "00000000000000000000000000000004",
                ["ArrayEntry"] = new JArray(1, 2),
                ["NoMatchingType"] = new JObject { ["Some.Other.Type"] = new JObject() },
                ["MalformedState"] = new JObject { [SaveableEntity.GetStateKey(saveable)] = "not a save state" },
            };
            AddCapturedState(fullState, entity);

            CollectionAssert.AreEqual(new[] { 5 }, GetValues(fullState));
        }

        [Test]
        public void ManualGetSavedStates_OtherType_ReturnsNothing()
        {
            var fullState = new JObject();
            AddCapturedState(fullState, CreateSaveable("ManualGetSavedStates_Other", 3).Item1);

            CollectionAssert.IsEmpty(SavingSystem.ManualGetSavedStates(fullState, typeof(TestSaveableComponent)));
        }

        [Test]
        public void ManualGetSavedStates_NullStateOrType_ReturnsNothing()
        {
            CollectionAssert.IsEmpty(SavingSystem.ManualGetSavedStates(null, typeof(TestTypedSaveableComponent)));
            CollectionAssert.IsEmpty(SavingSystem.ManualGetSavedStates(new JObject(), null));
        }
        #endregion
    }
}
