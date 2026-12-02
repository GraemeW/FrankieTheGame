using UnityEngine;
using LowDefMustard.Core;
using Frankie.Core;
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
            Fader.FadeToSceneType(SceneType.GameOver);
        }

        public void TriggerGameWin(PlayerStateMachine playerStateMachine)
        {
            LDMLog.Important(LDMLogCategory.World, "Game won.");
            playerStateMachine.EnterCutscene();
            Fader.FadeToSceneType(SceneType.GameWin);
        }
        #endregion
    }
}
