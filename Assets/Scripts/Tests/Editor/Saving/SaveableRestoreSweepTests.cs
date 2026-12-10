using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Saving;
using LowDefMustard.Utils.Tests;

namespace Frankie.Tests.Editor
{
    public class SaveableRestoreSweepTests
    {
        // Tested:
        //  - Every concrete Frankie ISaveableBase MonoBehaviour - RestoreState then ApplyFinishingTouches don't throw on bad states (a null SaveState;  JSON null, an empty object, a scalar, an array as the state)
        // Not Tested:
        //  - Well-formed data with dangling references (unknown character / item / quest IDs) - needs the Addressables caches;  guarded in code (Knapsack, QuestList, Party via CharacterProperties.TryGet...)
        //  - Components in their live setup (Awake-initialized state, serialized config, scene context) ~ the sweep covers the restore code paths on a bare component
        //  - The excluded types (_excludedTypes) - their restore needs serialized config or Awake-cached references, not save data, so skipped for now
        // Notes:
        //  - One test per type (TestCaseSource), so a failure names the component;  only a throw fails it (guarded paths may log)
        //  - The GameObject gets a BoxCollider2D + SpriteRenderer first ~ satisfies RequireComponent(Collider2D) (abstract, so AddComponent can't add it)
        //  - Bare components' OnDestroy (editor localization cleanup) logs errors on TearDown ~ unrelated to restore, so ignored

        // Const
        [NoAutoStaticsCleanup] private static readonly Dictionary<string, string> _excludedTypes = new()
        {
            { "Frankie.Control.PlayerMover", "Mover.SetupInitialState reads the serialized MovementConfiguration" },
            { "Frankie.Control.NPCMover", "Mover.SetupInitialState reads the serialized MovementConfiguration" },
            { "Frankie.World.WorldSpriteChanger", "UpdateSprite uses the SpriteRenderer cached in Awake" },
        };

        // State
        private readonly TestObjectTracker tracker = new();

        #region Setup
        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = true;
            tracker.DestroyAll();
        }
        #endregion

        #region Helpers
        private static IEnumerable<System.Type> SaveableTypes() => TypeCache.GetTypesDerivedFrom<ISaveableBase>()
            .Where(type => typeof(MonoBehaviour).IsAssignableFrom(type) && !type.IsAbstract && !type.IsGenericTypeDefinition && !TestAssemblyCheck.IsTestAssemblyType(type) && type.FullName != null && !_excludedTypes.ContainsKey(type.FullName))
            .OrderBy(type => type.FullName);

        private static IEnumerable<SaveState> BadStates()
        {
            yield return null;
            foreach (LoadPriority loadPriority in new[] { LoadPriority.ObjectInstantiation, LoadPriority.ObjectProperty })
            {
                yield return new SaveState(loadPriority, JValue.CreateNull());
                yield return new SaveState(loadPriority, new JObject());
                yield return new SaveState(loadPriority, "not the expected shape");
                yield return new SaveState(loadPriority, new JArray(1, "two", new JObject()));
            }
        }
        #endregion

        #region Tests
        [Test]
        public void SaveableTypes_FoundInFrankieAssembly() => Assert.Greater(SaveableTypes().Count(), 10, "Precondition:  the reflection sweep finds the game's saveables");

        [TestCaseSource(nameof(SaveableTypes))]
        public void RestoreState_BadStates_DoesNotThrow(System.Type saveableType)
        {
            LogAssert.ignoreFailingMessages = true; // Guarded paths may log;  only a throw fails this test
            GameObject gameObject = tracker.CreateGameObject($"Sweep_{saveableType.Name}");
            gameObject.AddComponent<BoxCollider2D>();
            gameObject.AddComponent<SpriteRenderer>();
            var saveable = (ISaveableBase)gameObject.AddComponent(saveableType);
            Assert.IsNotNull(saveable, $"Precondition:  {saveableType.Name} can be added");

            foreach (SaveState saveState in BadStates())
            {
                Assert.DoesNotThrow(() => saveable.RestoreState(saveState), $"{saveableType.Name}.RestoreState({saveState?.state?.Type.ToString() ?? "null SaveState"})");
            }
            Assert.DoesNotThrow(() => saveable.ApplyFinishingTouches(), $"{saveableType.Name}.ApplyFinishingTouches");
        }
        #endregion
    }
}
