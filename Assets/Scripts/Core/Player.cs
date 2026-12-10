using UnityEngine;
using LowDefMustard.Core;
using LowDefMustard.Saving;
using Frankie.Saving;
using Frankie.Stats;
using Frankie.Zones;

namespace Frankie.Core
{
    [RequireComponent(typeof(PlayerStateMachine))]
    [RequireComponent(typeof(PartyCombatConduit))]
    public class Player : MonoBehaviour, ISaveableGroupRoot
    {
        // Cached References
        private PlayerStateMachine playerStateMachine;
        private PartyCombatConduit partyCombatConduit;

        #region StaticFind
        private const string _playerTag = "Player";
        private const string _playerLayerName = "Player";
        private const string _immunePlayerLayerName = "ImmunePlayer";
        private const string _ignoreRaycastLayerName = "Ignore Raycast";
        private const string _playerInteractionProbeLayerName = "PlayerInteractionProbe";
        public static int GetPlayerLayer() => LayerMask.NameToLayer(_playerLayerName);
        public static int GetImmunePlayerLayer() => LayerMask.NameToLayer(_immunePlayerLayerName);
        public static int GetIgnoreRaycastLayer() => LayerMask.NameToLayer(_ignoreRaycastLayerName);
        public static int GetPlayerInteractionProbeLayer() => LayerMask.NameToLayer(_playerInteractionProbeLayerName);
        
        public static GameObject FindPlayerObject() => GameObject.FindGameObjectWithTag(_playerTag);
        public static Player FindPlayer()
        {
            var playerGameObject = FindPlayerObject();
            return playerGameObject != null ? playerGameObject.GetComponent<Player>() : null;
        }
        public static PlayerStateMachine FindPlayerStateMachine()
        {
            var playerGameObject = FindPlayerObject();
            return playerGameObject != null ? playerGameObject.GetComponent<PlayerStateMachine>() : null;
        }
        #endregion

        #region UnityMethods
        private void Awake()
        {
            playerStateMachine = GetComponent<PlayerStateMachine>();
            partyCombatConduit = GetComponent<PartyCombatConduit>();
            VerifySingleton();
        }

        private void OnEnable()
        {
            playerStateMachine.playerStateChanged += HandlePlayerStateChanged;
        }

        private void OnDisable()
        {
            playerStateMachine.playerStateChanged -= HandlePlayerStateChanged;
        }
        #endregion

        #region PrivateMethods
        private void VerifySingleton()
        {
            // Singleton through standard approach -- do not use persistent object spawner for player
            int numberOfPlayers = FindObjectsByType<Player>().Length;
            if (numberOfPlayers > 1)
            {
                gameObject.SetActive(false);
                Destroy(gameObject);
            }
            else
            {
                DontDestroyOnLoad(gameObject);
            }
        }

        private void HandlePlayerStateChanged(PlayerStateType playerState, IPlayerStateInfo playerStateInfo)
        {
            // On player state change, load game over -- skip cutscene transition to allow for player locking
                // Early return on cutscene required or endless loop b/w cutscene state change -> enter cutscene   
            // Note:  This will naturally call on combat end during transition
            if (playerState == PlayerStateType.InCutScene) { return; }
            if (partyCombatConduit.IsAnyMemberAlive()) { return; }
            
            playerStateMachine.EnterCutscene(true, false);
            Fader.FadeToSceneType(SceneType.GameOver, OnGameOverLoadFailed);
        }

        private void OnGameOverLoadFailed()
        {
            LDMLog.Warning(LDMLogCategory.Core, "The game completion scene didn't load. Returning to the start screen.", this);
            SaveFileManager.LoadStartScene();
        }
        #endregion
    }
}
