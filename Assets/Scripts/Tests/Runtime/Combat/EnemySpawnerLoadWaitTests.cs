#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.TestTools;
using LowDefMustard.Utils.Tests;
using Frankie.Combat.Spawner;
using Frankie.Stats;

namespace Frankie.Tests
{
    [PrebuildSetup(typeof(ScratchAddressablePrefabFixtureSetup))]
    [PostBuildCleanup(typeof(ScratchAddressablePrefabFixtureSetup))]
    public class EnemySpawnerLoadWaitTests
    {
        // Tested:
        //  - SpawnEnemies w/ the enemy prefab already loaded - spawns at once
        //  - SpawnEnemies w/ the enemy prefab still loading - waits, then spawns once loaded
        //  - Repeated SpawnEnemies while waiting - one spawn (the wait isn't restarted or doubled)
        //  - OnDisable while waiting - cancels the spawn
        // Not Tested:
        //  - Scene-load preload (ICharacterPrefabUser gathering) - via CharacterPrefabScenePreloadTests
        //  - spawnOnVisible / timeBetweenSpawns gating - unchanged by the load wait
        // Notes:
        //  - Enemy under test is an in-memory CharacterProperties whose NPC prefab is the bare scratch prefab
        //  - Releases every CharacterPrefabCache entry around each test (the cache is global) ~ a released prefab is what makes the spawn wait

        // Const
        private const string _enemyName = "ScratchTest_SpawnerEnemy";
        private const float _loadTimeoutSeconds = 5f;

        // State
        private readonly TestObjectTracker tracker = new();
        private CharacterProperties enemy;
        private EnemySpawner spawner;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            CharacterPrefabCache.ReleaseAll();

            enemy = tracker.Create<CharacterProperties>(_enemyName);
            SerializedFieldInjector.SetValue(enemy, CharacterProperties.characterNPCPrefabField, new AssetReferenceGameObject(ScratchAddressablePrefabFixtureSetup.GetScratchPrefabGuid()));

            GameObject spawnerObject = tracker.CreateGameObject("EnemySpawnerLoadWaitTests_Spawner");
            spawnerObject.SetActive(false);
            spawner = spawnerObject.AddComponent<EnemySpawner>();
            SerializedFieldInjector.SetValue(spawner, EnemySpawner.spawnOnEnableField, false);
            var spawnConfiguration = new SpawnConfiguration { maxQuantity = 1, enemyConfigurations = new[] { new EnemyConfiguration { minimum = 1, maximum = 1, characterProperties = enemy } } };
            SerializedFieldInjector.SetValueArray(spawner, EnemySpawner.spawnConfigurationsField, new SpawnConfigurationProbabilityPair(spawnConfiguration, 1));
            spawnerObject.SetActive(true);
        }

        [TearDown]
        public void TearDown()
        {
            tracker.DestroyAll();
            CharacterPrefabCache.ReleaseAll();
        }
        #endregion

        #region Helpers
        private int GetSpawnedCount() => spawner.transform.childCount;

        private IEnumerator WaitForEnemyLoaded()
        {
            yield return TestWait.Until(() => CharacterPrefabCache.IsReady(new[] { enemy }), _loadTimeoutSeconds);
            yield return TestWait.Frames(3); // The spawner's wait resumes on its own coroutine
        }
        #endregion

        #region Tests
        [UnityTest]
        public IEnumerator SpawnEnemies_PrefabLoaded_SpawnsImmediately()
        {
            yield return CharacterPrefabCache.Preload(new[] { enemy });

            spawner.SpawnEnemies();

            Assert.AreEqual(1, GetSpawnedCount());
        }

        [UnityTest]
        public IEnumerator SpawnEnemies_PrefabStillLoading_SpawnsOnceLoaded()
        {
            Assert.IsFalse(CharacterPrefabCache.IsReady(new[] { enemy }), "Precondition:  the enemy prefab should be released");

            spawner.SpawnEnemies();
            Assert.AreEqual(0, GetSpawnedCount(), "Spawned before the prefab loaded");

            yield return WaitForEnemyLoaded();
            Assert.AreEqual(1, GetSpawnedCount());
        }

        [UnityTest]
        public IEnumerator SpawnEnemies_RepeatedWhileWaiting_SpawnsOnce()
        {
            spawner.SpawnEnemies();
            spawner.SpawnEnemies();
            yield return null;
            spawner.SpawnEnemies();

            yield return WaitForEnemyLoaded();
            Assert.AreEqual(1, GetSpawnedCount(), "A repeated call while waiting spawned again");
        }

        [UnityTest]
        public IEnumerator OnDisable_WhileWaiting_CancelsSpawn()
        {
            spawner.SpawnEnemies();
            spawner.gameObject.SetActive(false);
            CharacterPrefabCache.StartPreload(new[] { enemy }); // Keeps the load going regardless of the cancelled wait

            yield return WaitForEnemyLoaded();
            Assert.AreEqual(0, GetSpawnedCount(), "Spawned after the spawner was disabled");
        }
        #endregion
    }
}
#endif
