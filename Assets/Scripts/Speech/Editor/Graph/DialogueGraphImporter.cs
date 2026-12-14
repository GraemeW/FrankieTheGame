using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using UnityEditor;
using UnityEditor.AssetImporters;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;
using Frankie.Stats;
using Frankie.Utils.Localization;

namespace Frankie.Speech.Editor
{
    [ScriptedImporter(6, DialogueGraph.assetExtension)]
    internal sealed partial class DialogueGraphImporter : ScriptedImporter
    {
        // Emits the runtime Dialogue (main object) + one sub-asset per speech / condition node
        //  - sub-asset identifier = Graph Toolkit node ID -> fileIDs (e.g. DialogueTrigger.triggerNode) survive edits + reimports
        //  - Entry is authoring-only, its targets become the dialogue's entry node IDs
        // Note:    Localization tables are synced from the graph window, not here
        // Note2:   Plz bump the version on any change to the emitted data

        // Const Tunables
        private const string _dialogueIdentifier = "Dialogue";

        // State
        [AutoStaticsCleanup] public static bool isImporting; // Graph hooks skip the importer's own graph instance

        #region UnityMethods
        public override void OnImportAsset(AssetImportContext context)
        {
            isImporting = true;
            try { Import(context); }
            finally { isImporting = false; }
        }
        #endregion

        #region Import
        private static void Import(AssetImportContext context)
        {
            var graph = GraphDatabase.LoadGraphForImporter<DialogueGraph>(context.assetPath);
            if (graph == null)
            {
                context.LogImportError($"Dialogue graph '{context.assetPath}' could not be loaded, so no dialogue was imported");
                return;
            }

            string dialogueName = Path.GetFileNameWithoutExtension(context.assetPath);
            var dialogueNodes = new List<DialogueNode>();
            var conditionNodes = new List<DialogueConditionNode>();
            var rolledLines = new HashSet<SpeechGraphNode>();
            DialogueGraphRollSets.Find(graph, rolledLines, new HashSet<(IPort output, IPort input)>());
            foreach (INode node in graph.GetNodes())
            {
                switch (node)
                {
                    case SpeechGraphNode speechNode:
                        dialogueNodes.Add(BuildDialogueNode(context, speechNode, dialogueName, rolledLines.Contains(speechNode)));
                        break;
                    case ConditionGraphNode conditionGraphNode:
                        conditionNodes.Add(BuildConditionNode(conditionGraphNode));
                        break;
                }
            }

            var dialogue = ScriptableObject.CreateInstance<Dialogue>();
            dialogue.name = dialogueName;
            dialogue.Initialize(dialogueNodes, conditionNodes, GetEntryNodeIDs(graph));

            context.AddObjectToAsset(_dialogueIdentifier, dialogue);
            foreach (DialogueNode dialogueNode in dialogueNodes) { context.AddObjectToAsset(dialogueNode.GetNodeID(), dialogueNode); }
            foreach (DialogueConditionNode conditionNode in conditionNodes) { context.AddObjectToAsset(conditionNode.GetNodeID(), conditionNode); }
            context.SetMainObject(dialogue);
        }
        #endregion
        
        #region PrivateUtility
        private static string GetNodeID(INode node) => ((Node)node).ID.ToString();
        
        private static IEnumerable<string> GetEntryNodeIDs(DialogueGraph graph)
        {
            // Matches DialogueGraph's entry fix: extras are removed in favour of the first connected entry
            List<EntryGraphNode> entryNodes = graph.GetNodes().OfType<EntryGraphNode>().ToList();
            EntryGraphNode entryNode = entryNodes.FirstOrDefault(node => ((INode)node).IsConnected) ?? entryNodes.FirstOrDefault();
            return entryNode != null ? GetTargetIDs(entryNode) : Enumerable.Empty<string>();
        }

        private static List<string> GetTargetIDs(INode node)
        {
            // Wire order = child order (i.e. choice order)
            var targetIDs = new List<string>();
            var connectedPorts = new List<IPort>();
            foreach (IPort outputPort in node.GetOutputPorts())
            {
                connectedPorts.Clear();
                outputPort.GetConnectedPorts(connectedPorts);
                foreach (INode target in connectedPorts.Select(connectedPort => connectedPort.GetNode()))
                {
                    if (target is not (SpeechGraphNode or ConditionGraphNode)) { continue; }
                    string targetID = GetNodeID(target);
                    if (!targetIDs.Contains(targetID)) { targetIDs.Add(targetID); }
                }
            }
            return targetIDs;
        }

        private static DialogueNode BuildDialogueNode(AssetImportContext context, SpeechGraphNode speechNode, string dialogueName, bool isRolled)
        {
            int depth = speechNode.GetDepth();
            int breadth = speechNode.GetBreadth();

            var dialogueNode = ScriptableObject.CreateInstance<DialogueNode>();
            dialogueNode.name = DialogueNodeLabels.Line(depth, breadth, GetSpeakerLabel(context, speechNode), speechNode.GetText());
            dialogueNode.Initialize(GetNodeID(speechNode), speechNode.GetSpeakerType(), speechNode.GetCharacter(), depth, breadth,
                MakeLocalizedString(dialogueName, depth, breadth, DialogueLineKeys.speakerField), MakeLocalizedString(dialogueName, depth, breadth, DialogueLineKeys.textField), GetTargetIDs(speechNode), GetDialogueVariables(speechNode), isRolled ? speechNode.GetPickWeight() : SpeechGraphNode.defaultPickWeight);
            return dialogueNode;
        }

        private static IEnumerable<ScriptableObject> GetDialogueVariables(SpeechGraphNode speechNode)
        {
            // Note:  non-implementers become null (kept in place so later indices still line up) ~ the graph warns about them
            return speechNode.GetVariables().Select(variable => variable is IDialogueVariable ? variable : null);
        }
        
        private static DialogueConditionNode BuildConditionNode(ConditionGraphNode conditionGraphNode)
        {
            var conditionNode = ScriptableObject.CreateInstance<DialogueConditionNode>();
            conditionNode.name = DialogueNodeLabels.Condition(GetNodeID(conditionGraphNode));
            conditionNode.Initialize(GetNodeID(conditionGraphNode), conditionGraphNode.BuildCondition(), GetTargetIDs(conditionGraphNode));
            return conditionNode;
        }

        private static string GetSpeakerLabel(AssetImportContext context, SpeechGraphNode speechNode)
        {
            if (!string.IsNullOrWhiteSpace(speechNode.GetSpeakerName())) { return speechNode.GetSpeakerName(); }
            if (speechNode.GetCharacter() != null) { return GetCharacterLabel(context, speechNode.GetCharacter()); }
            return speechNode.GetSpeakerType() switch
            {
                SpeakerType.PlayerSpeaker => "Player",
                SpeakerType.NarratorDirection => "Narrator",
                _ => ""
            };
        }

        private static string GetCharacterLabel(AssetImportContext context, CharacterProperties character)
        {
            DependOn(context, character);
            if (LocalizationTool.TryGetEnglishTable(LocalizationTableType.Core, out StringTable englishTable))
            {
                DependOn(context, englishTable);
                DependOn(context, englishTable.SharedData);
            }

            string displayName = LocalizationTool.GetEnglishEntry(LocalizationTableType.Core, character.GetLocalizationEntries()[0]);
            return string.IsNullOrWhiteSpace(displayName) ? character.name : displayName;
        }
        
        private static LocalizedString MakeLocalizedString(string dialogueName, int depth, int breadth, string field)
        {
            // Unassigned position (line never connected) ~ no key, the line has no table entry yet
            if (depth == SpeechGraphNode.unassignedPosition || breadth == SpeechGraphNode.unassignedPosition) { return new LocalizedString(); }
            return LocalizationTool.MakeLocalizedString(LocalizationTableType.Speech, DialogueLineKeys.Get(dialogueName, depth, breadth, field));
        }
        
        private static void DependOn(AssetImportContext context, Object asset)
        {
            string assetPath = AssetDatabase.GetAssetPath(asset);
            if (!string.IsNullOrEmpty(assetPath)) { context.DependsOnSourceAsset(assetPath); }
        }
        #endregion
    }
}
