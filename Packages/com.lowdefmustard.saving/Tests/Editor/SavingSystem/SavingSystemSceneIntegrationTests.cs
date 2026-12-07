using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Saving.Tests.Editor
{
    public class SavingSystemSceneIntegrationTests
    {
        // Tested:
        //  - GetValidSaveableEntities - skips save-restricted entities;  includes inactive GameObjects
        //  - Save - writes entity state + the last scene;  a blank scene key keeps the existing last scene
        //  - LoadWithinScene - restores + applies finishing touches;  an entity spawned in the ObjectInstantiation pass still gets the property + finishing-touches passes
        //  - Append - only the given entity;  save restricted / null entity write nothing
        //  - CopySessionToSave / CopySaveToSession / CopyCorePlayerStateToSave - capture the live entities (core player state only for the latter)
        //  - CopySaveToSession (held state) - writes the held save + live entities;  leaves the held state unchanged;  null writes just the live entities
        //  - ManualGetStateEntityToken - the entity's entry, or null
        // Not Tested:
        //  - GetValidSaveableEntities' full result - it scans the whole loaded scene, so tests only assert on their own entities
        // Notes:
        //  - Entities are spawned w/ SaveableTestBuilders + destroyed in [TearDown];  save files cleaned up w/ TempSaveFiles

        // Static/Const Tunables
        private const string _tempSaveFileA = "_TEMP_SavingSystemSceneA_SafeToDelete";
        private const string _tempSaveFileB = "_TEMP_SavingSystemSceneB_SafeToDelete";
        private const string _sceneKey = "SavingSystemSceneIntegrationTests_SceneKey";

        // State
        private readonly TestObjectTracker tracker = new();
        
        #region DataStructures
        private class TestInstantiatingSaveableComponent : MonoBehaviour, ISaveableBase
        {
            public Action onObjectInstantiationRestore;
            public LoadPriority GetLoadPriority() => LoadPriority.ObjectInstantiation;
            public SaveState CaptureState() => null;
            public void RestoreState(SaveState saveState) => onObjectInstantiationRestore?.Invoke();
        }
        #endregion

        #region Setup
        [TearDown]
        public void TearDown()
        {
            tracker.DestroyAll();

            TempSaveFiles.Delete(_tempSaveFileA, _tempSaveFileB);
        }
        #endregion

        #region GetValidSaveableEntities
        [Test]
        public void GetValidSaveableEntities_ExcludesSaveRestrictedEntities()
        {
            (_, SaveableEntity includedEntity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Included", "value");
            (_, SaveableEntity restrictedEntity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Restricted", "value");
            restrictedEntity.ForcePreventSave();

            List<SaveableEntity> result = SavingSystem.GetValidSaveableEntities();

            CollectionAssert.Contains(result, includedEntity);
            CollectionAssert.DoesNotContain(result, restrictedEntity);
        }

        [Test]
        public void GetValidSaveableEntities_IncludesInactiveGameObjects()
        {
            (GameObject inactiveGameObject, SaveableEntity inactiveEntity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Inactive", "value");
            inactiveGameObject.SetActive(false);

            List<SaveableEntity> result = SavingSystem.GetValidSaveableEntities();

            CollectionAssert.Contains(result, inactiveEntity);
        }
        #endregion

        #region Save / LoadWithinScene
        [Test]
        public void Save_WritesEntityStateAndSceneKeyAsLastScene()
        {
            (_, SaveableEntity entity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Player", "value1");

            SavingSystem.Save(_tempSaveFileA, _sceneKey);

            JObject fullState = SavingSystem.ManualGetFullState(_tempSaveFileA);
            Assert.IsTrue(fullState.ContainsKey(entity.GetUniqueIdentifier()));
            Assert.AreEqual(_sceneKey, SavingSystem.ManualGetLastScene(fullState));
        }

        [Test]
        public void Save_BlankSceneKey_KeepsExistingLastScene()
        {
            SaveableTestBuilders.SpawnSaveableEntity(tracker, "Player", "value1");
            SavingSystem.Save(_tempSaveFileA, _sceneKey);

            SavingSystem.Save(_tempSaveFileA, " ");

            Assert.AreEqual(_sceneKey, SavingSystem.ManualGetLastScene(SavingSystem.ManualGetFullState(_tempSaveFileA)));
        }

        [Test]
        public void Save_ThenLoadWithinScene_RestoresComponentAndAppliesFinishingTouches()
        {
            (_, _, TestSaveableComponent component) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Player", "value1", LoadPriority.ObjectProperty);

            SavingSystem.Save(_tempSaveFileA);

            // Simulate a fresh load -- clear what the capture pass already proved
            component.restoreStateWasCalled = false;
            component.applyFinishingTouchesWasCalled = false;

            SavingSystem.LoadWithinScene(_tempSaveFileA);

            Assert.IsTrue(component.restoreStateWasCalled);
            Assert.IsTrue(component.applyFinishingTouchesWasCalled);
            component.restoreStateReceivedValue.TryGetState(out string restoredValue);
            Assert.AreEqual("value1", restoredValue);
        }

        [Test]
        public void LoadWithinScene_ObjectInstantiationSpawnsNewEntity_PropertyAndFinishingTouchesPassesReachIt()
        {
            // Exercising full restore:
            //  - Pass 1 (ObjectInstantiation) on an existing entity spawns a new SaveableEntity mid-restore
            //  - Pass 2 (ObjectProperty) re-scans the scene -> picks up that new entity to restore its properties
            //  - Pass 3 (FinishingTouches) -> must reach instantiated object as well
            
            (GameObject parentGameObject, SaveableEntity parentEntity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Parent", null);
            var instantiator = parentGameObject.AddComponent<TestInstantiatingSaveableComponent>();

            string spawnedEntityId = Guid.NewGuid().ToString();
            TestSaveableComponent spawnedComponent = null;

            instantiator.onObjectInstantiationRestore = () =>
            {
                GameObject spawnedGameObject = tracker.CreateGameObject("SpawnedDuringInstantiation");
                var spawnedEntity = spawnedGameObject.AddComponent<SaveableEntity>();
                spawnedComponent = spawnedGameObject.AddComponent<TestSaveableComponent>();
                spawnedComponent.loadPriority = LoadPriority.ObjectProperty;
                SerializedFieldInjector.SetValue(spawnedEntity, SaveableEntity.uniqueIdentifierField, spawnedEntityId); // A save built ahead of time can target an entity spawned mid-restore
            };

            var fullState = new JObject
            {
                [parentEntity.GetUniqueIdentifier()] = new JObject { [typeof(TestInstantiatingSaveableComponent).ToString()] = JToken.FromObject(new SaveState(LoadPriority.ObjectInstantiation, true)) },
                [spawnedEntityId] = new JObject { [typeof(TestSaveableComponent).ToString()] = JToken.FromObject(new SaveState(LoadPriority.ObjectProperty, "restoredAfterSpawn")) }
            };
            SavingSystem.ManualSave(_tempSaveFileA, fullState);

            SavingSystem.LoadWithinScene(_tempSaveFileA);

            Assert.IsNotNull(spawnedComponent, "ObjectInstantiation pass should have spawned the new entity");
            Assert.IsTrue(spawnedComponent.restoreStateWasCalled, "ObjectProperty pass should reach the newly-spawned entity");
            Assert.IsTrue(spawnedComponent.applyFinishingTouchesWasCalled, "Finishing touches should reach the newly-spawned entity");
            spawnedComponent.restoreStateReceivedValue.TryGetState(out string restoredValue);
            Assert.AreEqual("restoredAfterSpawn", restoredValue);
        }
        #endregion

        #region Append
        [Test]
        public void Append_WritesOnlyTheGivenEntity()
        {
            (_, SaveableEntity targetEntity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Target", "appendedValue");
            SaveableTestBuilders.SpawnSaveableEntity(tracker, "Other", "otherValue"); // present in the scene but not passed to Append

            SavingSystem.Append(_tempSaveFileA, targetEntity);

            JObject fullState = SavingSystem.ManualGetFullState(_tempSaveFileA);
            Assert.IsTrue(fullState.ContainsKey(targetEntity.GetUniqueIdentifier()));
            Assert.AreEqual(1, fullState.Properties().Count());
        }

        [Test]
        public void Append_SaveRestrictedEntity_WritesNoEntry()
        {
            (_, SaveableEntity entity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Restricted", "value");
            entity.ForcePreventSave();

            SavingSystem.Append(_tempSaveFileA, entity);

            JObject fullState = SavingSystem.ManualGetFullState(_tempSaveFileA);
            Assert.IsFalse(fullState.ContainsKey(entity.GetUniqueIdentifier()));
        }

        [Test]
        public void Append_NullEntity_DoesNotThrow()
        {
            Assert.DoesNotThrow(() => SavingSystem.Append(_tempSaveFileA, null));
        }
        #endregion

        #region Copy variants
        [Test]
        public void CopySessionToSave_CapturesLiveEntitiesIntoSaveFile()
        {
            (_, SaveableEntity entity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Player", "value1");

            SavingSystem.CopySessionToSave(_tempSaveFileA, _tempSaveFileB, null);

            JObject savedState = SavingSystem.ManualGetFullState(_tempSaveFileB);
            Assert.IsTrue(savedState.ContainsKey(entity.GetUniqueIdentifier()));
        }

        [Test]
        public void CopySaveToSession_CapturesLiveEntitiesIntoSessionFile()
        {
            (_, SaveableEntity entity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Player", "value1");

            SavingSystem.CopySaveToSession(_tempSaveFileA, _tempSaveFileB, null);

            JObject sessionState = SavingSystem.ManualGetFullState(_tempSaveFileB);
            Assert.IsTrue(sessionState.ContainsKey(entity.GetUniqueIdentifier()));
        }

        [Test]
        public void CopySaveToSession_HeldState_WritesItWithLiveEntitiesAndLeavesItUnchanged()
        {
            (_, SaveableEntity entity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Player", "value1");
            var heldState = new JObject { ["SavedOnlyEntity"] = new JObject() };
            var heldStateBefore = (JObject)heldState.DeepClone();

            SavingSystem.CopySaveToSession(heldState, _tempSaveFileB, null);

            JObject sessionState = SavingSystem.ManualGetFullState(_tempSaveFileB);
            Assert.IsTrue(sessionState.ContainsKey("SavedOnlyEntity"));
            Assert.IsTrue(sessionState.ContainsKey(entity.GetUniqueIdentifier()));
            Assert.IsTrue(JToken.DeepEquals(heldStateBefore, heldState));
        }

        [Test]
        public void CopySaveToSession_NullHeldState_WritesLiveEntities()
        {
            (_, SaveableEntity entity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Player", "value1");

            SavingSystem.CopySaveToSession((JObject)null, _tempSaveFileB, null);

            Assert.IsTrue(SavingSystem.ManualGetFullState(_tempSaveFileB).ContainsKey(entity.GetUniqueIdentifier()));
        }

        [Test]
        public void CopyCorePlayerStateToSave_OnlyCapturesCorePlayerStateComponents()
        {
            (_, SaveableEntity coreEntity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Core", "coreValue", isCorePlayerState: true);
            (_, SaveableEntity nonCoreEntity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "NonCore", "nonCoreValue", isCorePlayerState: false);

            SavingSystem.CopyCorePlayerStateToSave(_tempSaveFileA);

            JObject savedState = SavingSystem.ManualGetFullState(_tempSaveFileA);
            Assert.IsTrue(savedState.ContainsKey(coreEntity.GetUniqueIdentifier()));
            Assert.IsFalse(savedState.ContainsKey(nonCoreEntity.GetUniqueIdentifier()));
            // onlyCorePlayerState skips the last-scene stamp entirely - see SavingSystem.CaptureState
            Assert.IsFalse(savedState.ContainsKey("lastScene"));
        }
        #endregion

        #region ManualGetStateEntityToken
        [Test]
        public void ManualGetStateEntityToken_ExistingEntry_ReturnsToken()
        {
            (_, SaveableEntity entity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Player", "value1");
            SavingSystem.Save(_tempSaveFileA);

            JToken token = SavingSystem.ManualGetStateEntityToken(_tempSaveFileA, entity);

            Assert.IsNotNull(token);
        }

        [Test]
        public void ManualGetStateEntityToken_NoMatchingEntry_ReturnsNull()
        {
            (_, SaveableEntity entity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Player", "value1");
            SavingSystem.ManualSave(_tempSaveFileA, new JObject()); // save file with no entry for this entity

            JToken token = SavingSystem.ManualGetStateEntityToken(_tempSaveFileA, entity);

            Assert.IsNull(token);
        }
        #endregion
    }
}
