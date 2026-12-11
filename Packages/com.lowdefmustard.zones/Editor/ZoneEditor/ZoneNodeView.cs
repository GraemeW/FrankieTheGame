using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Core;
using LowDefMustard.Utils.Editor;

namespace LowDefMustard.Zones.Editor
{
    public class ZoneNodeView : VisualElement
    {
        // Tunables
        private const float _standardButtonSize = 100f;
        private const float _smallButtonSize = 50f;
        private const float _headerHeight = 28f;
        private const float _borderWidth = 1f;
        [NoAutoStaticsCleanup] private static readonly Color _headerColour = Color.gray1;
        [NoAutoStaticsCleanup] private static readonly Color _bodyColour = Color.gray2;
        [NoAutoStaticsCleanup] private static readonly Color _externalZoneBodyColour = Color.cornflowerBlue * 0.75f;

        // State
        private readonly ZoneNode zoneNode;
        private readonly Zone zone;
        private readonly IZoneGraphView zoneGraphView;
        private readonly Button linkButton;

        public ZoneNodeView(ZoneNode zoneNode, Zone zone, IZoneGraphView zoneGraphView)
        {
            this.zoneNode = zoneNode;
            this.zone = zone;
            this.zoneGraphView = zoneGraphView;
            if (zoneNode == null || zone == null || zoneGraphView == null) { return; }
            
            InitializeNodeStyle();

            VisualElement nodeHeader = MakeNodeHeader();
            nodeHeader.AddManipulator(new StandardNodeDragManipulator(this, zoneNode, OnPositionChangedLive, OnPositionChangedComplete, () => zoneGraphView.zoomFactor));
            Add(nodeHeader);
            
            var idLabel = new Label($"--Unique ID: {zoneNode.GetNodeID()}--");
            nodeHeader.Add(idLabel);

            var headerSpacer = new VisualElement { style = { height = 10 } };
            Add(headerSpacer);
            
            var overrideIDField = new TextField("Override ID:")
            {
                value = zoneNode.GetNodeID(), 
                isDelayed = true,
                labelElement = { style = { minWidth = 80, width = 80} }
            };
            overrideIDField.RegisterValueChangedCallback(changeEvent =>
            {
                if (changeEvent.newValue == zoneNode.GetNodeID()) { return; }
                this.zoneGraphView.RequestNodeIDChange(zoneNode, changeEvent.newValue);
            });
            Add(overrideIDField);

            var selectReferenceButton = new Button { text = "select ref", style = { width = _standardButtonSize } };
            selectReferenceButton.RegisterCallback<ClickEvent>(TryOpenSceneSelectReference);
            Add(selectReferenceButton);
            
            var cardSpacer = new VisualElement { style = { flexGrow = 1 } };
            Add(cardSpacer);
            
            var buttonRow = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            Add(buttonRow);

            linkButton = MakeLinkButton();
            linkButton.RegisterCallback<ClickEvent>(OnLinkButtonClicked);
            buttonRow.Add(linkButton);
            RefreshLinkButton();
            
            var buttonSpacer = new VisualElement { style = { flexGrow = 1 } };
            buttonRow.Add(buttonSpacer);

            if (!zoneGraphView.IsRootNode(zoneNode))
            {
                Button deleteButton = MakeAddRemoveButton(false);
                deleteButton.RegisterCallback<ClickEvent>(_ => this.zoneGraphView.RequestDelete(zoneNode));
                buttonRow.Add(deleteButton);
            }

            Button addButton = MakeAddRemoveButton(true);
            addButton.RegisterCallback<ClickEvent>(_ => this.zoneGraphView.RequestCreateChild(zoneNode));
            buttonRow.Add(addButton);
            
            var bottomSpacer = new VisualElement { style = { height = 5 } };
            Add(bottomSpacer);
        }

        public void RefreshLinkButton()
        {
            if (zoneNode == null) { return; }
            
            if (!zoneGraphView.isLinking)
            {
                linkButton.text = "link";
            }
            else if (zoneGraphView.GetLinkingParentNode() == zoneNode)
            {
                linkButton.text = "---";
            }
            else
            {
                linkButton.text = Zone.IsRelated(zoneGraphView.GetLinkingParentNode(), zoneNode) ? "unlink" : "child";
            }
        }

        public void ManualMoveZoneNode(Vector2 delta)
        {
            if (zoneNode == null) { return; }
            
            Vector2 newPosition = zoneNode.GetPosition() + delta;
            zoneNode.SetPosition(newPosition);
            style.left = newPosition.x;
            style.top = newPosition.y;
        }
        
        #region EventHandling

        private void TryOpenSceneSelectReference(ClickEvent clickEvent)
        {
            ZoneTools.OpenSceneAndAct(zone, TrySelectReference);
            return;

            // Local Functions
            void TrySelectReference()
            {
                GameObject foundGameObject = (
                    from zoneHandler in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include).OfType<ZoneHandlerBase>()
                    where zoneHandler.GetZoneNode() != null && zoneHandler.GetZoneNode().GetNodeID() == zoneNode.GetNodeID()
                    select zoneHandler.gameObject).FirstOrDefault();

                if (foundGameObject == null)
                {
                    LDMLog.Warning(LDMLogCategory.Zones, $"No zone handler in the open scene is linked to zone node '{zoneNode.GetNodeID()}'. Hook one up to select it from here.");
                    return;
                }

                Selection.activeGameObject = foundGameObject;
                var sceneView = SceneView.lastActiveSceneView;
                if (sceneView != null) { sceneView.FrameSelected(); }
                LDMLog.Info(LDMLogCategory.Zones, $"Selected '{foundGameObject.name}' for zone node '{zoneNode.GetNodeID()}'.", foundGameObject);
            }
        }

        private void OnPositionChangedLive()
        {
            zoneGraphView.NotifyNodeMoved();
            zoneGraphView.UpdateGroupsForNode(zoneNode);
        }

        private void OnPositionChangedComplete()
        {
            zoneGraphView.UpdateGroupsForNode(zoneNode, true);
        }

        private void OnLinkButtonClicked(ClickEvent clickEvent)
        {
            if (!zoneGraphView.isLinking)
            {
                zoneGraphView.BeginLinking(zoneNode);
            }
            else if (zoneGraphView.GetLinkingParentNode() == zoneNode)
            {
                zoneGraphView.CancelLinking();
            }
            else
            {
                zoneGraphView.CompleteLinking(zoneNode);
            }
        }
        #endregion
        
        #region PrivateMethods
        private void InitializeNodeStyle()
        {
            if (zoneNode == null) { return; }
            Rect rect = zoneNode.GetRect();
            style.position = Position.Absolute;
            style.left = rect.x;
            style.top = rect.y;
            style.width = rect.width;
            style.height = rect.height;
            style.backgroundColor = zoneNode.HasLinkedSceneReference() ? _externalZoneBodyColour : _bodyColour;
            style.borderTopWidth = style.borderBottomWidth = style.borderLeftWidth = style.borderRightWidth = _borderWidth;
            style.borderTopColor = style.borderBottomColor = style.borderLeftColor = style.borderRightColor = Color.black;
            style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
        }
        
        private static VisualElement MakeNodeHeader()
        {
            return new VisualElement
            {
                name = "drag-header",
                style =
                {
                    height = _headerHeight,
                    backgroundColor = _headerColour,
                    justifyContent = Justify.Center
                }
            };
        }
        
        private static Button MakeLinkButton()
        {
            return new Button()
            {
                name = "linkButton",
                text = "link",
                style =
                {
                    width = _standardButtonSize
                }
            };
        }

        private static Button MakeAddRemoveButton(bool add)
        {
            return new Button()
            {
                name = add ? "addButton" : "removeButton",
                text = add ? "+" : "-",
                style =
                {
                    width = _smallButtonSize
                }
            };
        }
        #endregion
    }
}
