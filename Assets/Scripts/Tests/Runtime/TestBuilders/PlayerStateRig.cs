#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using LowDefMustard.Utils.Tests;
using Frankie.Combat;
using Frankie.Core;
using Frankie.Speech;
using Frankie.World;
using Frankie.Zones;
using Object = UnityEngine.Object;

namespace Frankie.Tests
{
    internal sealed class PlayerStateRig
    {
        // Spawns the Player, WorldUIRoot and Fader prefabs into the test scene
        //  -> Controllers come from the Player's prefab references (dialogue, battle, menus)
        // Editor-only:  prefabs load through AssetDatabase

        // Const Tunables (note that paths are necessarily string ref and brittle, must be updated w/ project layout/re-configuration)
        private const string _playerPrefabPath = "Assets/Game/Core/Player.prefab";
        private const string _worldUIRootPrefabPath = "Assets/Game/UI/Utilities/WorldUIRoot.prefab";
        private const string _faderPrefabPath = "Assets/Game/Core/CoreDep/Fader/Fader.prefab";
        
        private const int _settleFrames = 2;
        public const float waitTimeoutSeconds = 5f; // Play mode flows (dialogue, menus) take longer than TestWait's editor default

        // State
        private readonly List<GameObject> spawnedObjects = new();
        public readonly List<PlayerStateType> observedStates = new();
        public PlayerStateMachine playerStateMachine { get; private set; }
        public WorldUIRoot worldUIRoot { get; private set; }
        public Fader fader { get; private set; }

        #region Lifecycle
        public IEnumerator Build()
        {
            worldUIRoot = Spawn(_worldUIRootPrefabPath).GetComponent<WorldUIRoot>();
            fader = Spawn(_faderPrefabPath).GetComponent<Fader>();
            playerStateMachine = Spawn(_playerPrefabPath).GetComponent<PlayerStateMachine>();
            playerStateMachine.playerStateChanged += RecordState;
            yield return Settle();
        }

        public IEnumerator TearDown()
        {
            if (playerStateMachine != null) { playerStateMachine.playerStateChanged -= RecordState; }
            foreach (GameObject spawnedObject in spawnedObjects) { if (spawnedObject != null) { Object.Destroy(spawnedObject); } }
            spawnedObjects.Clear();
            foreach (DialogueController dialogueController in Object.FindObjectsByType<DialogueController>()) { Object.Destroy(dialogueController.gameObject); }
            foreach (BattleController battleController in Object.FindObjectsByType<BattleController>()) { Object.Destroy(battleController.gameObject); }
            CombatTestBuilders.ResetBattleEventBus(); // Destroying a controller skips BattleTornDown
            observedStates.Clear();
            yield return null;
        }

        public void KeepAcrossSceneLoads()
        {
            Object.DontDestroyOnLoad(worldUIRoot.gameObject);
            Object.DontDestroyOnLoad(fader.gameObject);
        }

        public GameObject Track(GameObject gameObject)
        {
            spawnedObjects.Add(gameObject);
            return gameObject;
        }
        #endregion

        #region Helpers
        public PlayerStateType GetState() => playerStateMachine.GetPlayerStateType();

        public static IEnumerator Settle(int frames = _settleFrames)
        {
            yield return TestWait.Frames(frames);
        }

        private GameObject Spawn(string prefabPath)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) { throw new InvalidOperationException($"Missing rig prefab at '{prefabPath}'"); }
            return Track(Object.Instantiate(prefab));
        }

        private void RecordState(PlayerStateType playerStateType, IPlayerStateInfo playerStateInfo) => observedStates.Add(playerStateType);
        #endregion
    }
}
#endif
