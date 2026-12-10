using Frankie.Combat;
using Frankie.Core;
using Frankie.Stats;
using UnityEngine;

namespace Frankie.Control
{
    // Note:
    // This specifically applies to handling the Player object in Start/GameOver/GameWin menu screens
    
    public class PlayerMenuHandler : MonoBehaviour
    {
        // Tunables
        [SerializeField][Tooltip("false for GameOver screen")] private bool destroyPlayerOnStart = true;
        
        // Editor Field References
        internal const string destroyPlayerOnStartField = nameof(destroyPlayerOnStart);
        
        #region UnityMethods
        private void Start()
        {
            HandlePlayerExistence(true);
        }
        
        private void OnDestroy()
        {
            HandlePlayerExistence(false);
        }
        #endregion
        
        #region EventHandling
        private void HandlePlayerExistence(bool onEnter)
        {
            PlayerStateMachine playerStateMachine = Player.FindPlayerStateMachine();
            if (playerStateMachine == null) { return; }

            if (destroyPlayerOnStart)
            {
                if (onEnter) { Destroy(playerStateMachine.gameObject); }
                return;
            }
            
            playerStateMachine.ClearQueuedActions(); // Actions queued before game over are moot ~ ensure cleared before we move back into world on (e.g.) continue
            HealParty(playerStateMachine);
            playerStateMachine.EnterWorld();
            LockPlayer(playerStateMachine, onEnter);
        }
        #endregion

        #region PrivateStatic
        private static void HealParty(PlayerStateMachine playerStateMachine)
        {
            if (playerStateMachine == null) { return; }
            Party party = playerStateMachine.GetParty();
            if (party == null) { return; }
            
            foreach (BaseStats member in party.GetMembers())
            {
                if (member.TryGetComponent(out CombatParticipant combatParticipant))
                {
                    combatParticipant.Revive(false);
                }
            }
        }
        
        private static void LockPlayer(PlayerStateMachine playerStateMachine, bool enable)
        {
            if (playerStateMachine == null) { return; }
            
            if (enable)
            {
                // Lock menus, but allow player movement
                playerStateMachine.EnterCutscene(true, true);
                if (playerStateMachine.TryGetComponent(out PlayerMover playerMover)) { playerMover.SetLookDirection(Vector2.down); }
            }
            else
            {
                playerStateMachine.EnterWorld();
            }
        }
        #endregion
    }
}
