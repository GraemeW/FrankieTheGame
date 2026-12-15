using System.Collections.Generic;
using System.Linq;
using Unity.GraphToolkit.Editor;

namespace Frankie.Speech.Editor
{
    internal static class DialogueGraphRollSets
    {
        // Mirrors DialogueController's random picks:
        //  - Entry with 2+ lines -> rolled (whatever the speaker)
        //  - Line with 2+ next lines -> rolled, unless all Player lines (i.e. then it becomes a player choice)

        #region PublicMethods
        public static void Find(DialogueGraph graph, HashSet<SpeechGraphNode> rolledLines, HashSet<(IPort output, IPort input)> rolledConnections)
        {
            var lines = new List<SpeechGraphNode>();
            var connections = new List<(IPort output, IPort input)>();
            foreach (INode source in graph.GetNodes().Where(node => node is EntryGraphNode or SpeechGraphNode))
            {
                lines.Clear();
                connections.Clear();
                CollectTargets(source, lines, connections, new HashSet<INode>());
                if (!IsRolled(source, lines)) { continue; }

                rolledLines.UnionWith(lines);
                rolledConnections.UnionWith(connections);
            }
        }
        #endregion

        #region PrivateMethods
        private static bool IsRolled(INode source, List<SpeechGraphNode> lines)
        {
            if (lines.Count < 2) { return false; }
            return source is EntryGraphNode || lines.Any(line => line.GetSpeakerType() != SpeakerType.PlayerSpeaker);
        }

        private static void CollectTargets(INode node, List<SpeechGraphNode> lines, List<(IPort output, IPort input)> connections, HashSet<INode> visitedConditions)
        {
            var connectedPorts = new List<IPort>();
            foreach (IPort outputPort in node.GetOutputPorts())
            {
                connectedPorts.Clear();
                outputPort.GetConnectedPorts(connectedPorts);
                foreach (IPort inputPort in connectedPorts)
                {
                    switch (inputPort.GetNode())
                    {
                        case SpeechGraphNode line:
                            connections.Add((outputPort, inputPort));
                            if (!lines.Contains(line)) { lines.Add(line); }
                            break;
                        case ConditionGraphNode condition:
                            connections.Add((outputPort, inputPort));
                            if (visitedConditions.Add(condition)) { CollectTargets(condition, lines, connections, visitedConditions); }
                            break;
                    }
                }
            }
        }
        #endregion
    }
}
