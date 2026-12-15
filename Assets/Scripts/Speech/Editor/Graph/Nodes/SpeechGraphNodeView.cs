using UnityEngine;
using UnityEngine.UIElements;
using Unity.GraphToolkit.Editor;

namespace Frankie.Speech.Editor
{
    // ReSharper disable once UnusedType.Global ~ used implicitly
    internal sealed class SpeechGraphNodeView : NodeView<SpeechGraphNode>
    {
        // Const Tunables
        private const string _colourLineFillName = "colorLineFill";
        private const string _nodeOptionsName = "node-options";
        private const string _cacheClass = "ge-node__cache";
        private const string _colourLineClass = "ge-node__color-line";

        // State
        private IntegerField pickWeightField;

        #region NodeViewMethods
        public override void OnViewBuilt()
        {
            pickWeightField = new IntegerField("Weight") { isDelayed = true, tooltip = SpeechGraphNode.pickWeightTooltip }; // secondary field mirrors the AddOption<int> field (UI ~ stores nothing)
            pickWeightField.RegisterValueChangedCallback(OnPickWeightEdited);
            PlacePickWeightField();
        }

        public override void OnViewAttached()
        {
            Refresh(); // Undo / redo can land while detached
            Node.visualsChanged += Refresh;
        }

        public override void OnViewDetached() => Node.visualsChanged -= Refresh;

        public override void OnCullingChanged(bool cullingEnabled)
        {
            if (cullingEnabled) { return; }
            Refresh(); // Culling clears the root ~ re-home the field
        }
        #endregion

        #region PrivateMethods
        private void Refresh()
        {
            if (pickWeightField == null || Node.Graph is not DialogueGraph graph) { return; }
            PlacePickWeightField();
            pickWeightField.SetValueWithoutNotify(Node.GetPickWeight());
            pickWeightField.style.display = graph.IsRolled(Node) ? DisplayStyle.Flex : DisplayStyle.None;
            ApplyHeaderColour(graph.GetSpeakerColour(Node));
        }

        private void OnPickWeightEdited(ChangeEvent<int> changeEvent)
        {
            int pickWeight = Mathf.Max(SpeechGraphNode.defaultPickWeight, changeEvent.newValue);
            if (pickWeight != changeEvent.newValue) { pickWeightField.SetValueWithoutNotify(pickWeight); }
            if (pickWeight != Node.GetPickWeight()) { Node.RecordPickWeight(pickWeight); } // mirror onto the actual field
        }

        private void PlacePickWeightField()
        {
            VisualElement host = View.Root.Q(_nodeOptionsName) ?? View.Root;
            if (pickWeightField.parent != host) { host.Add(pickWeightField); }
        }

        private void ApplyHeaderColour(Color colour)
        {
            VisualElement fill = View.Root.Q(_colourLineFillName);
            if (fill != null)
            {
                fill.style.display = DisplayStyle.Flex; // Graph Toolkit hides the fill unless the node has its own DefaultColor
                fill.style.flexGrow = 1;
                fill.style.backgroundColor = colour;
            }

            VisualElement cacheLine = View.Root.Q(className: _cacheClass)?.Q(className: _colourLineClass); // Zoomed-out (cached) node
            if (cacheLine != null) { cacheLine.style.backgroundColor = colour; }
        }
        #endregion
    }
}
