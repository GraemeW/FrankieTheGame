using System.Collections.Generic;
using NUnit.Framework;
using Unity.GraphToolkit.Editor;
using LowDefMustard.Utils.Tests;
using Frankie.Speech;
using Frankie.Speech.Editor;

namespace Frankie.Tests.Editor
{
    public class DialogueGraphRollSetsTests
    {
        // Tested:
        //  - Find - Entry splits roll (any speaker), AI line splits roll, player choices + single targets don't
        //  - Find - condition nodes flatten into their parent's split (incl. their wires), condition-only loops terminate
        //  - SpeechGraphNode - Weight option always defined (default 1, survives the line leaving + rejoining a split)
        //  - DialogueGraph IsRolled / GetSpeakerColour - line visuals read by SpeechGraphNodeView (rolled per Find, colour per speaker type / AI character)
        // Not Tested:
        //  - SpeechGraphNodeView + wire dashing in the graph window (visual / undo, checked manually)

        // State
        private TempAssetFolder tempFolder;
        private DialogueGraph graph;
        private EntryGraphNode entry;
        private readonly HashSet<SpeechGraphNode> rolledLines = new();
        private readonly HashSet<(IPort output, IPort input)> rolledConnections = new();

        #region Setup
        [SetUp]
        public void SetUp()
        {
            tempFolder = new TempAssetFolder(nameof(DialogueGraphRollSetsTests));
            graph = GraphDatabase.CreateGraph<DialogueGraph>(tempFolder.Path($"{TestContext.CurrentContext.Test.Name}.{DialogueGraph.assetExtension}"));
            entry = graph.AddEntry();
            rolledLines.Clear();
            rolledConnections.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            graph = null;
            tempFolder.Dispose();
        }
        #endregion

        #region Helpers
        private void Find() => DialogueGraphRollSets.Find(graph, rolledLines, rolledConnections);
        #endregion

        #region Tests
        [Test]
        public void Find_EntrySplit_RollsWhateverTheSpeaker()
        {
            SpeechGraphNode first = graph.AddLine("First", SpeakerType.PlayerSpeaker);
            SpeechGraphNode second = graph.AddLine("Second", SpeakerType.PlayerSpeaker);
            graph.Connect(entry, first);
            graph.Connect(entry, second);

            Find();

            CollectionAssert.AreEquivalent(new[] { first, second }, rolledLines);
            CollectionAssert.AreEquivalent(new[] { DialogueGraphTestBuilders.GetConnection(entry, first), DialogueGraphTestBuilders.GetConnection(entry, second) }, rolledConnections);
        }

        [Test]
        public void Find_SingleTargets_DontRoll()
        {
            SpeechGraphNode opener = graph.AddLine("Opener");
            SpeechGraphNode reply = graph.AddLine("Reply");
            graph.Connect(entry, opener);
            graph.Connect(opener, reply);

            Find();

            CollectionAssert.IsEmpty(rolledLines);
            CollectionAssert.IsEmpty(rolledConnections);
        }

        [Test]
        public void Find_LineSplit_RollsUnlessAPlayerChoice()
        {
            SpeechGraphNode opener = graph.AddLine("Opener");
            SpeechGraphNode aiA = graph.AddLine("AI A");
            SpeechGraphNode aiB = graph.AddLine("AI B");
            SpeechGraphNode choiceA = graph.AddLine("Choice A", SpeakerType.PlayerSpeaker);
            SpeechGraphNode choiceB = graph.AddLine("Choice B", SpeakerType.PlayerSpeaker);
            graph.Connect(entry, opener);
            graph.Connect(opener, aiA);
            graph.Connect(opener, aiB);
            graph.Connect(aiA, choiceA);
            graph.Connect(aiA, choiceB);

            Find();

            CollectionAssert.AreEquivalent(new[] { aiA, aiB }, rolledLines);
        }

        [Test]
        public void Find_ConditionNodes_FlattenIntoTheirParentsSplit()
        {
            SpeechGraphNode gated = graph.AddLine("Gated");
            SpeechGraphNode open = graph.AddLine("Open");
            ConditionGraphNode gate = graph.AddCondition();
            graph.Connect(entry, gate);
            graph.Connect(gate, gated);
            graph.Connect(entry, open);

            Find();

            CollectionAssert.AreEquivalent(new[] { gated, open }, rolledLines);
            CollectionAssert.AreEquivalent(new[] { DialogueGraphTestBuilders.GetConnection(entry, gate), DialogueGraphTestBuilders.GetConnection(gate, gated), DialogueGraphTestBuilders.GetConnection(entry, open) }, rolledConnections);
        }

        [Test]
        public void Find_ConditionOnlyLoop_Terminates()
        {
            ConditionGraphNode gateA = graph.AddCondition();
            ConditionGraphNode gateB = graph.AddCondition();
            SpeechGraphNode line = graph.AddLine("Line");
            graph.Connect(entry, gateA);
            graph.Connect(gateA, gateB);
            graph.Connect(gateB, gateA);
            graph.Connect(gateB, line);

            Find();

            CollectionAssert.IsEmpty(rolledLines);
        }

        [Test]
        public void Line_WeightOption_AlwaysDefined_DefaultOne()
        {
            SpeechGraphNode line = graph.AddLine("Hello");

            Assert.IsTrue(line.HasOptionsDefined(SpeechGraphNode.pickWeightOption));
            Assert.AreEqual(1, line.GetPickWeight());
        }

        [Test]
        public void Line_Weight_SurvivesLeavingAndRejoiningSplit()
        {
            SpeechGraphNode lineA = graph.AddLine("A");
            SpeechGraphNode lineB = graph.AddLine("B");
            graph.Connect(entry, lineA);
            graph.Connect(entry, lineB);
            lineA.SetPickWeight(3);

            (IPort output, IPort input) = DialogueGraphTestBuilders.GetConnection(entry, lineB);
            graph.Disconnect(output, input);
            Find();
            Assert.IsFalse(rolledLines.Contains(lineA), "Single target once B leaves");
            Assert.AreEqual(3, lineA.GetPickWeight(), "Kept while unrolled");

            graph.Connect(entry, lineB);
            rolledLines.Clear();
            rolledConnections.Clear();
            Find();
            Assert.IsTrue(rolledLines.Contains(lineA), "Rolled again once B rejoins");
            Assert.AreEqual(3, lineA.GetPickWeight());
        }

        [Test]
        public void IsRolled_MatchesRollSets()
        {
            SpeechGraphNode lineA = graph.AddLine("A");
            SpeechGraphNode lineB = graph.AddLine("B");
            SpeechGraphNode lineC = graph.AddLine("C");
            graph.Connect(entry, lineA);
            graph.Connect(entry, lineB);
            graph.Connect(lineA, lineC);

            Assert.IsTrue(graph.IsRolled(lineA));
            Assert.IsTrue(graph.IsRolled(lineB));
            Assert.IsFalse(graph.IsRolled(lineC), "Single target");
        }

        [Test]
        public void GetSpeakerColour_FollowsSpeakerType()
        {
            SpeechGraphNode player = graph.AddLine("P", SpeakerType.PlayerSpeaker);
            SpeechGraphNode ai = graph.AddLine("A");
            SpeechGraphNode narrator = graph.AddLine("N", SpeakerType.NarratorDirection);

            Assert.AreEqual(DialogueGraphPalette.player, graph.GetSpeakerColour(player));
            Assert.AreEqual(DialogueGraphPalette.aiSpeakers[0], graph.GetSpeakerColour(ai), "AI without a character");
            Assert.AreEqual(DialogueGraphPalette.narrator, graph.GetSpeakerColour(narrator));
        }
        #endregion
    }
}
