using UnityEngine;
using LowDefMustard.Core;
using Frankie.Core;
using Frankie.Saving;
using Frankie.Zones;

namespace Frankie.World
{
    public class WorldGameCompletion : MonoBehaviour
    {
        #region PublicMethods
        public void TriggerGameOver(PlayerStateMachine playerStateMachine)
        {
            LDMLog.Important(LDMLogCategory.World, "Game over.");
            playerStateMachine.EnterCutscene();
            Fader.FadeToSceneType(SceneType.GameOver, ReturnToStartOnFailedLoad);
        }

        public void TriggerGameWin(PlayerStateMachine playerStateMachine)
        {
            LDMLog.Important(LDMLogCategory.World, "Game won.");
            playerStateMachine.EnterCutscene();
            Fader.FadeToSceneType(SceneType.GameWin, ReturnToStartOnFailedLoad);
        }
        #endregion

        #region PrivateMethods
        private void ReturnToStartOnFailedLoad()
        {
            // Fall back to the start screen rather than leaving the player stuck
            LDMLog.Warning(LDMLogCategory.World, $"The game completion scene didn't load. Returning to the start screen.", this);
            SaveFileManager.LoadStartScene();
        }
        #endregion
    }
}
