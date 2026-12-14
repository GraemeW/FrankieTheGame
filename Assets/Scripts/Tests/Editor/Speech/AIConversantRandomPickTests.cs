using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using LowDefMustard.Utils.Tests;
using Frankie.Speech;

namespace Frankie.Tests.Editor
{
    public class AIConversantRandomPickTests
    {
        // Tested:
        //  - TryPickRandomNode - records the pick against its candidates, single candidate moves no credit, nothing to pick
        //  - TryPickRandomNode - keyed by node ID (copies share credit, the picked instance comes from the candidates), other branch points keep their credit
        //  - TryPickRandomNode - a line picked lately loses out to one that has not been
        //  - TryPickRandomNode - pick weight scales a line's odds + its share of the draw
        // Not Tested:
        //  - DialogueController routing (DialogueStateFlowTests)

        // Const Tunables
        private const float _tolerance = 0.0001f;

        // State
        private readonly TestObjectTracker tracker = new();
        private Scene previewScene;
        private AIConversant conversant;
        private Random.State savedRandomState;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            savedRandomState = Random.state;
            previewScene = SceneTestUtility.CreatePreviewScene();
            conversant = SceneTestUtility.CreateComponentInScene<AIConversant>(previewScene, "AIConversantRandomPickTests_Conversant");
            tracker.Track(conversant.gameObject);
        }

        [TearDown]
        public void TearDown()
        {
            tracker.DestroyAll();
            SceneTestUtility.ClosePreviewScene(previewScene);
            Random.state = savedRandomState;
        }
        #endregion

        #region Helpers
        private void AssertCredits(params (DialogueNode node, float credit)[] expected)
        {
            foreach ((DialogueNode node, float credit) in expected) { Assert.AreEqual(credit, conversant.GetRandomNodeCredit(node), _tolerance, node.GetNodeID()); }
        }
        #endregion

        #region Tests
        [Test]
        public void TryPickRandomNode_RecordsPickAgainstItsCandidates()
        {
            // Equal weights, so a roll below half lands on the first candidate
            DialogueNode lineA = tracker.CreateDialogueNode("A");
            DialogueNode lineB = tracker.CreateDialogueNode("B");
            RandomRollPinner.Pin(0.5f, below: true);

            Assert.IsTrue(conversant.TryPickRandomNode(new List<DialogueNode> { lineA, lineB }, out DialogueNode pickedNode));

            Assert.AreSame(lineA, pickedNode);
            AssertCredits((lineA, -0.5f), (lineB, 0.5f));
        }

        [Test]
        public void TryPickRandomNode_SingleCandidate_PicksItWithNoCreditChange()
        {
            DialogueNode line = tracker.CreateDialogueNode("Only");

            Assert.IsTrue(conversant.TryPickRandomNode(new List<DialogueNode> { line }, out DialogueNode pickedNode));

            Assert.AreSame(line, pickedNode);
            AssertCredits((line, 0f));
        }

        [Test]
        public void TryPickRandomNode_NothingToPick_ReturnsFalse()
        {
            Assert.IsFalse(conversant.TryPickRandomNode(null, out DialogueNode nullPick));
            Assert.IsNull(nullPick);
            Assert.IsFalse(conversant.TryPickRandomNode(new List<DialogueNode>(), out DialogueNode emptyPick));
            Assert.IsNull(emptyPick);
            Assert.IsFalse(conversant.TryPickRandomNode(new List<DialogueNode> { null }, out DialogueNode nullEntryPick));
            Assert.IsNull(nullEntryPick);
        }

        [Test]
        public void TryPickRandomNode_SameNodeID_CopiesShareCredit()
        {
            // Built-in + Addressables copies of one dialogue ~ same node IDs, separate instances
            DialogueNode lineA = tracker.CreateDialogueNode("A");
            DialogueNode lineACopy = tracker.CreateDialogueNode("A");
            DialogueNode lineB = tracker.CreateDialogueNode("B");
            RandomRollPinner.Pin(0.5f, below: true);
            conversant.TryPickRandomNode(new List<DialogueNode> { lineA, lineB }, out DialogueNode _);

            AssertCredits((lineACopy, -0.5f));

            RandomRollPinner.Pin(0.1f, below: true);
            Assert.IsTrue(conversant.TryPickRandomNode(new List<DialogueNode> { lineACopy, lineB }, out DialogueNode pickedNode));
            Assert.AreSame(lineACopy, pickedNode);
        }

        [Test]
        public void TryPickRandomNode_OtherBranchPoints_KeepTheirCredit()
        {
            DialogueNode lineA = tracker.CreateDialogueNode("A");
            DialogueNode lineB = tracker.CreateDialogueNode("B");
            DialogueNode lineC = tracker.CreateDialogueNode("C");
            DialogueNode lineD = tracker.CreateDialogueNode("D");
            RandomRollPinner.Pin(0.5f, below: true);
            conversant.TryPickRandomNode(new List<DialogueNode> { lineA, lineB }, out DialogueNode _);

            RandomRollPinner.Pin(0.5f, below: true);
            conversant.TryPickRandomNode(new List<DialogueNode> { lineC, lineD }, out DialogueNode _);

            AssertCredits((lineA, -0.5f), (lineB, 0.5f), (lineC, -0.5f), (lineD, 0.5f));
        }

        [Test]
        public void TryPickRandomNode_PickWeight_ScalesOddsAndShare()
        {
            // A at 3 of 4 covers rolls below 0.75 ~ 0.6 would otherwise land on B under even weights
            DialogueNode lineA = tracker.CreateDialogueNode("A", 3);
            DialogueNode lineB = tracker.CreateDialogueNode("B");
            RandomRollPinner.Pin(0.6f, below: true);

            Assert.IsTrue(conversant.TryPickRandomNode(new List<DialogueNode> { lineA, lineB }, out DialogueNode pickedNode));

            Assert.AreSame(lineA, pickedNode);
            AssertCredits((lineA, -0.25f), (lineB, 0.25f));
        }

        [Test]
        public void TryPickRandomNode_LineSaidLately_LosesOutToOneThatWasnt()
        {
            // After A: credits A -0.5 / B +0.5 at strength 1 ~ A's share drops to 1 / (1 + e) ≈ 27%
            //  - A roll of 0.3 lands on A under pure random (50%), on B once balanced
            DialogueNode lineA = tracker.CreateDialogueNode("A");
            DialogueNode lineB = tracker.CreateDialogueNode("B");
            var candidates = new List<DialogueNode> { lineA, lineB };
            RandomRollPinner.Pin(0.5f, below: true);
            conversant.TryPickRandomNode(candidates, out DialogueNode _);

            RandomRollPinner.Pin(0.3f, below: false);
            Assert.IsTrue(conversant.TryPickRandomNode(candidates, out DialogueNode pickedNode));

            Assert.AreSame(lineB, pickedNode);
        }
        #endregion
    }
}
