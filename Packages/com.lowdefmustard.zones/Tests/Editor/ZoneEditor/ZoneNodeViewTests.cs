using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEditor;
using LowDefMustard.Utils.Tests;
using LowDefMustard.Zones.Editor;

namespace LowDefMustard.Zones.Tests.Editor
{
    public class ZoneNodeViewTests
    {
        // Tested:
        //  - Constructor - null node / graph view is safe;  style from the node rect;  no delete button on the root
        //  - RefreshLinkButton text by linking state;  ManualMoveZoneNode
        //  - Buttons - link (begin / cancel / complete), add child, delete;  the ID field requests a rename only on a new value
        // Not Tested:
        //  - "select ref" button - opens the zone's scene (ZoneTools.OpenSceneAndAct, see ZoneToolsTests)

        // State
        private readonly TestObjectTracker tracker = new();
        private EditorWindow window;
        private ZoneNode zoneNode;
        private Zone zone;
        private TestZoneGraphView graphView;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            zone = tracker.Create<Zone>();
            zone.preventLocalizationForTests = true;
            zoneNode = tracker.Create<ZoneNode>("node-1");
            zoneNode.preventLocalizationForTests = true;
            graphView = new TestZoneGraphView();
        }

        [TearDown]
        public void TearDown()
        {
            HeadlessEditorWindow.Close(window);
            tracker.DestroyAll();
        }
        #endregion
        
        #region PrivateMethods
        private (ZoneNodeView view, Button linkButton, Button addButton, Button deleteButton) CreateAttachedView()
        {
            window = HeadlessEditorWindow.CreateOffscreenWindow();
            var view = new ZoneNodeView(zoneNode, zone, graphView);
            window.rootVisualElement.Add(view);

            Button linkButton = QueryLinkButton(view);
            Button addButton = QueryAddButton(view);
            Button deleteButton = QueryDeleteButton(view);
            return (view, linkButton, addButton, deleteButton);
        }
        
        private static Button QueryLinkButton(VisualElement view) => view.Q<Button>("linkButton");
        private static Button QueryAddButton(VisualElement view) => view.Q<Button>("addButton");
        private static Button QueryDeleteButton(ZoneNodeView view) => view.Q<Button>("removeButton");
        #endregion

        #region Tests
        [Test]
        public void Constructor_NullZoneNode_DoesNotThrowOrAddChildren()
        {
            var view = new ZoneNodeView(null, zone, graphView);

            Assert.AreEqual(0, view.childCount);
        }

        [Test]
        public void Constructor_NullZoneGraphView_DoesNotThrowOrAddChildren()
        {
            var view = new ZoneNodeView(zoneNode, zone, null);

            Assert.AreEqual(0, view.childCount);
        }

        [Test]
        public void Constructor_SetsStyleFromNodeRect()
        {
            zoneNode.SetPosition(new Vector2(12f, 34f));
            var view = new ZoneNodeView(zoneNode, zone, graphView);

            Assert.AreEqual(12f, view.style.left.value.value);
            Assert.AreEqual(34f, view.style.top.value.value);
            Assert.AreEqual(zoneNode.GetRect().width, view.style.width.value.value);
            Assert.AreEqual(zoneNode.GetRect().height, view.style.height.value.value);
        }

        [Test]
        public void Constructor_IsRootNode_OmitsDeleteButton()
        {
            graphView.isRootNodeResult = true;

            var view = new ZoneNodeView(zoneNode, zone, graphView);

            Button deleteButton = QueryDeleteButton(view);
            Assert.IsNull(deleteButton);
        }

        [Test]
        public void Constructor_NotRootNode_IncludesDeleteButton()
        {
            graphView.isRootNodeResult = false;

            var view = new ZoneNodeView(zoneNode, zone, graphView);

            Button deleteButton = QueryDeleteButton(view);
            Assert.IsNotNull(deleteButton);
        }

        [Test]
        public void RefreshLinkButton_NotLinking_ShowsLinkText()
        {
            graphView.isLinking = false;
            var view = new ZoneNodeView(zoneNode, zone, graphView);

            view.RefreshLinkButton();

            Assert.AreEqual("link", QueryLinkButton(view).text);
        }

        [Test]
        public void RefreshLinkButton_LinkingFromThisNode_ShowsCancelText()
        {
            graphView.isLinking = true;
            graphView.linkingParentNode = zoneNode;
            var view = new ZoneNodeView(zoneNode, zone, graphView);

            view.RefreshLinkButton();

            Assert.AreEqual("---", QueryLinkButton(view).text);
        }

        [Test]
        public void RefreshLinkButton_LinkingFromUnrelatedNode_ShowsChildText()
        {
            var otherNode = tracker.Create<ZoneNode>("other-node");
            otherNode.preventLocalizationForTests = true;
            
            graphView.isLinking = true;
            graphView.linkingParentNode = otherNode;
            var view = new ZoneNodeView(zoneNode, zone, graphView);

            view.RefreshLinkButton();

            Assert.AreEqual("child", QueryLinkButton(view).text);
        }

        [Test]
        public void RefreshLinkButton_LinkingFromRelatedNode_ShowsUnlinkText()
        {
            var parentNode = tracker.Create<ZoneNode>("parent-node");
            parentNode.preventLocalizationForTests = true;
            
            parentNode.AddChild(zoneNode.GetNodeID());
            graphView.isLinking = true;
            graphView.linkingParentNode = parentNode;
            var view = new ZoneNodeView(zoneNode, zone, graphView);

            view.RefreshLinkButton();

            Assert.AreEqual("unlink", QueryLinkButton(view).text);
        }

        [Test]
        public void ManualMoveZoneNode_MovesNodeAndUpdatesStyle()
        {
            zoneNode.SetPosition(new Vector2(10f, 10f));
            var view = new ZoneNodeView(zoneNode, zone, graphView);

            view.ManualMoveZoneNode(new Vector2(5f, -2f));

            Assert.AreEqual(new Vector2(15f, 8f), zoneNode.GetPosition());
            Assert.AreEqual(15f, view.style.left.value.value);
            Assert.AreEqual(8f, view.style.top.value.value);
        }

        [UnityTest]
        public IEnumerator LinkButtonClick_NotLinking_CallsBeginLinking()
        {
            (_, Button linkButton, _, _) = CreateAttachedView();
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            HeadlessEditorWindow.SendClick(linkButton);
            yield return null;

            Assert.AreSame(zoneNode, graphView.beginLinkingNode);
        }

        [UnityTest]
        public IEnumerator LinkButtonClick_LinkingFromSelf_CallsCancelLinking()
        {
            graphView.isLinking = true;
            graphView.linkingParentNode = zoneNode;
            (_, Button linkButton, _, _) = CreateAttachedView();
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            HeadlessEditorWindow.SendClick(linkButton);
            yield return null;

            Assert.AreEqual(1, graphView.cancelLinkingCallCount);
        }

        [UnityTest]
        public IEnumerator LinkButtonClick_LinkingFromOtherNode_CallsCompleteLinking()
        {
            var otherNode = tracker.Create<ZoneNode>("other-node");
            otherNode.preventLocalizationForTests = true;
            
            graphView.isLinking = true;
            graphView.linkingParentNode = otherNode;
            (_, Button linkButton, _, _) = CreateAttachedView();
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            HeadlessEditorWindow.SendClick(linkButton);
            yield return null;

            Assert.AreSame(zoneNode, graphView.completeLinkingNode);
        }

        [UnityTest]
        public IEnumerator AddButtonClick_CallsRequestCreateChild()
        {
            (_, _, Button addButton, _) = CreateAttachedView();
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            HeadlessEditorWindow.SendClick(addButton);
            yield return null;

            Assert.AreSame(zoneNode, graphView.requestCreateChildNode);
        }

        [UnityTest]
        public IEnumerator DeleteButtonClick_CallsRequestDelete()
        {
            graphView.isRootNodeResult = false;
            (_, _, _, Button deleteButton) = CreateAttachedView();
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            HeadlessEditorWindow.SendClick(deleteButton);
            yield return null;

            Assert.AreSame(zoneNode, graphView.requestDeleteNode);
        }

        [UnityTest]
        public IEnumerator OverrideIDField_ChangedToNewValue_CallsRequestNodeIDChange()
        {
            (ZoneNodeView view, _, _, _) = CreateAttachedView();
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            var idField = view.Q<TextField>();
            idField.value = "new-id"; // TextField's own value setter dispatches a real ChangeEvent through the panel
            yield return null;

            Assert.AreSame(zoneNode, graphView.requestNodeIDChangeNode);
            Assert.AreEqual("new-id", graphView.requestNodeIDChangeNewID);
        }

        [UnityTest]
        public IEnumerator OverrideIDField_ChangedToSameValue_DoesNotCallRequestNodeIDChange()
        {
            (ZoneNodeView view, _, _, _) = CreateAttachedView();
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            var idField = view.Q<TextField>();
            idField.value = zoneNode.GetNodeID(); // Setting to its own already-current value
            yield return null;

            Assert.IsNull(graphView.requestNodeIDChangeNode);
        }
        #endregion
    }
}
