using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Unity.GraphToolkit.Editor;
using LowDefMustard.Utils.Tests;
using Frankie.Speech;
using Frankie.Speech.Editor;

namespace Frankie.Tests.Editor
{
    public class SpeechGraphNodeViewTests
    {
        // Tested:
        //  - SpeechGraphNodeView in an open graph window - Weight field in the node's options, shown on rolled lines only
        //  - Header + zoomed-out (cached) header tinted w/ the line's speaker colour
        //  - Node face Weight edit - saved to the line, clamped to 1
        //  - Canary for Graph Toolkit renaming the node elements the view relies on (#node-options, #colorLineFill, .ge-node__cache)
        // Not Tested:
        //  - Undo / redo refresh (graph undo crashes the editor headless, checked manually)
        //  - Culling re-home (needs nodes scrolled out of view)

        // Const Tunables
        private const float _timeoutSeconds = 10f;
        private const string _rolledAIName = "Rolled AI";
        private const string _rolledPlayerName = "Rolled Player";
        private const string _singleName = "Single";
        private const string _titleName = "title";
        private const string _nodeOptionsName = "node-options";
        private const string _colourLineFillName = "colorLineFill";
        private const string _cacheClass = "ge-node__cache";
        private const string _colourLineClass = "ge-node__color-line";
        private const string _nodeClass = "ge-node";

        // State
        private TempAssetFolder tempFolder;
        private string graphPath; // Per test:  reusing one path breaks while the previous graph is still loaded
        private EditorWindow window;

        #region Setup
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            DialogueGraphLocalizationSync.suppressed = true;
            tempFolder = new TempAssetFolder(nameof(SpeechGraphNodeViewTests));

            graphPath = tempFolder.Path($"{TestContext.CurrentContext.Test.Name}.{DialogueGraph.assetExtension}");
            var graph = GraphDatabase.CreateGraph<DialogueGraph>(graphPath);
            EntryGraphNode entry = graph.AddEntry();
            SpeechGraphNode rolledAI = graph.AddLine("A", SpeakerType.AISpeaker, _rolledAIName);
            SpeechGraphNode rolledPlayer = graph.AddLine("B", SpeakerType.PlayerSpeaker, _rolledPlayerName);
            SpeechGraphNode single = graph.AddLine("C", SpeakerType.AISpeaker, _singleName);
            entry.Position = new Vector2(0, 0); // Kept close ~ nodes out of view are culled (no elements to read)
            rolledAI.Position = new Vector2(250, -150);
            rolledPlayer.Position = new Vector2(250, 150);
            single.Position = new Vector2(550, -150);
            graph.Connect(entry, rolledAI);
            graph.Connect(entry, rolledPlayer);
            graph.Connect(rolledAI, single);
            GraphDatabase.SaveGraph(graph);
            AssetDatabase.OpenAsset(AssetDatabase.LoadMainAssetAtPath(graphPath));

            yield return TestWait.Until(() => DialogueGraphTestBuilders.FindGraphWindow(graphPath) != null, _timeoutSeconds);
            window = DialogueGraphTestBuilders.FindGraphWindow(graphPath);
            Assert.IsNotNull(window, "Dialogue graph window didn't open");
            yield return TestWait.Until(() => new[] { _rolledAIName, _rolledPlayerName, _singleName }.All(name => GetNodeElement(name) != null && GetWeightField(name) != null), _timeoutSeconds);
            yield return TestWait.Frames(5); // Settle layout + Graph Toolkit's markers
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null) { window.Close(); }
            window = null;

            tempFolder.Dispose();
            DialogueGraphLocalizationSync.suppressed = false;
        }
        #endregion

        #region Helpers
        private DialogueGraph GetGraph() => (DialogueGraph)((IGraphWindow)window).Graph;
        private SpeechGraphNode GetLine(string speakerName) => GetGraph().GetNodes().OfType<SpeechGraphNode>().Single(line => line.GetSpeakerName() == speakerName);
        private VisualElement GetNodeElement(string speakerName) => window.rootVisualElement.Query(className: _nodeClass).Where(node => node.Q<Label>(_titleName)?.text == speakerName).First();
        private IntegerField GetWeightField(string speakerName) => GetNodeElement(speakerName)?.Query<IntegerField>().Where(field => field.label == "Weight").First();
        private static bool IsShown(VisualElement element) => element.resolvedStyle.display == DisplayStyle.Flex;

        private void AssertHeaderColour(string speakerName, Color expected)
        {
            VisualElement fill = GetNodeElement(speakerName).Q(_colourLineFillName);
            Assert.IsNotNull(fill, $"Graph Toolkit's #{_colourLineFillName} not found ~ renamed?");
            Assert.IsTrue(IsShown(fill), $"{speakerName}: header strip hidden");
            Assert.AreEqual(expected, fill.resolvedStyle.backgroundColor, speakerName);
        }
        #endregion

        #region Tests
        [Test]
        public void WeightField_SitsInNodeOptions()
        {
            foreach (string speakerName in new[] { _rolledAIName, _rolledPlayerName, _singleName })
            {
                Assert.AreEqual(_nodeOptionsName, GetWeightField(speakerName).parent.name, $"{speakerName}: Graph Toolkit's #{_nodeOptionsName} not found ~ renamed?");
            }
        }

        [Test]
        public void WeightField_ShownOnRolledLinesOnly()
        {
            Assert.IsTrue(IsShown(GetWeightField(_rolledAIName)));
            Assert.IsTrue(IsShown(GetWeightField(_rolledPlayerName)), "Entry splits roll whatever the speaker");
            Assert.IsFalse(IsShown(GetWeightField(_singleName)), "Single target");
        }

        [Test]
        public void Header_TintedWithSpeakerColour()
        {
            AssertHeaderColour(_rolledAIName, DialogueGraphPalette.aiSpeakers[0]);
            AssertHeaderColour(_rolledPlayerName, DialogueGraphPalette.player);
        }


        [Test]
        public void CachedHeader_TintedWithSpeakerColour()
        {
            VisualElement cacheLine = GetNodeElement(_rolledPlayerName).Q(className: _cacheClass)?.Q(className: _colourLineClass);
            Assert.IsNotNull(cacheLine, $"Graph Toolkit's .{_cacheClass} .{_colourLineClass} not found ~ renamed?");
            Assert.AreEqual(DialogueGraphPalette.player, cacheLine.resolvedStyle.backgroundColor);
        }

        [UnityTest]
        public IEnumerator WeightField_Edit_SavesToLine()
        {
            GetWeightField(_rolledAIName).value = 3;
            yield return TestWait.Until(() => GetLine(_rolledAIName).GetPickWeight() == 3, _timeoutSeconds);
            Assert.AreEqual(3, GetLine(_rolledAIName).GetPickWeight());
        }

        [UnityTest]
        public IEnumerator WeightField_BelowOne_ClampsToOne()
        {
            IntegerField field = GetWeightField(_rolledAIName);
            field.value = 0;
            yield return TestWait.Frames(2);
            Assert.AreEqual(1, field.value);
            Assert.AreEqual(1, GetLine(_rolledAIName).GetPickWeight());
        }
        #endregion
    }
}
