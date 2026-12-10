#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using LowDefMustard.Utils.Tests;
using Frankie.Control;
using Frankie.Core;
using Frankie.Speech;

namespace Frankie.Tests
{
    public class PlayerMenuHandlerTests
    {
        // Tested:
        //  - Game over handler (keeps the player) - clears actions queued before game over, so leaving the screen (e.g. Continue) ends in the world
        // Not Tested:
        //  - The death sequence's own queued cutscene ~ a dialogue queued behind the cutscene stands in (same queue, and it survives the screen's same-frame World -> Cutscene)
        //  - The start / game win handler (destroys the player) ~ nothing queued survives it
        //  - HealParty ~ the rig's party is alive

        // State
        private readonly TestObjectTracker tracker = new();
        private PlayerStateRig rig;

        #region Setup
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            rig = new PlayerStateRig();
            yield return rig.Build();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return rig.TearDown();
            tracker.DestroyAll();
        }
        #endregion

        #region Helpers
        private GameObject SpawnGameOverHandler()
        {
            GameObject handlerObject = tracker.CreateGameObject("GameOverPlayerMenuHandler");
            handlerObject.SetActive(false);
            var handler = handlerObject.AddComponent<PlayerMenuHandler>();
            SerializedFieldInjector.SetValue(handler, PlayerMenuHandler.destroyPlayerOnStartField, false);
            handlerObject.SetActive(true);
            return handlerObject;
        }
        #endregion

        #region Tests
        [UnityTest]
        public IEnumerator GameOverHandler_StaleQueuedAction_LeavingEndsInWorld()
        {
            AIConversant conversant = rig.SpawnConversant("TestNPC");
            rig.playerStateMachine.EnterCutscene();
            rig.playerStateMachine.EnterDialogue(conversant, tracker.CreateSingleLineDialogue()); // Queued behind the cutscene, as the death sequence's requests are
            GameObject handlerObject = SpawnGameOverHandler();
            yield return PlayerStateRig.Settle();
            Assert.AreEqual(PlayerStateType.InCutScene, rig.GetState(), "Game over screen should hold the player in its cutscene");

            Object.Destroy(handlerObject);
            yield return PlayerStateRig.Settle(10);

            Assert.AreEqual(PlayerStateType.InWorld, rig.GetState(), "A stale queued action popped after leaving the game over screen");
        }
        #endregion
    }
}
#endif
