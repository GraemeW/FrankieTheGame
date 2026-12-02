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
    public class MultiZonePanManipulatorTests
    {
        // Tested:
        //  - Mouse down - middle button or Alt + left starts the pan + captures the mouse;  plain left doesn't
        //  - Drag - invokes onDelta w/ the mouse movement (only after a mouse down);  mouse up releases the capture

        // State
        private EditorWindow window;

        #region Setup
        [TearDown]
        public void TearDown()
        {
            HeadlessEditorWindow.Close(window);
        }
        #endregion

        #region PrivateMethods
        private MultiZonePanManipulator SetUpAttachedManipulator(System.Action<Vector2> onDelta)
        {
            window = HeadlessEditorWindow.CreateOffscreenWindow();
            var manipulator = new MultiZonePanManipulator(onDelta);
            window.rootVisualElement.AddManipulator(manipulator);
            return manipulator;
        }
        #endregion

        #region Tests
        [Test]
        public void AddManipulator_SetsTarget_NoPanelRequired()
        {
            var element = new VisualElement();
            var manipulator = new MultiZonePanManipulator(_ => { });

            element.AddManipulator(manipulator);

            Assert.AreSame(element, manipulator.target);
        }
        
        [UnityTest]
        public IEnumerator MouseDown_MiddleButton_StartsPanAndCapturesMouse()
        {
            SetUpAttachedManipulator(_ => { });
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            HeadlessEditorWindow.SendMouseDown(window.rootVisualElement, new Vector2(50, 50), button: 2);

            Assert.IsTrue(window.rootVisualElement.HasMouseCapture());
        }

        [UnityTest]
        public IEnumerator MouseDown_LeftButtonWithAlt_StartsPanAndCapturesMouse()
        {
            SetUpAttachedManipulator(_ => { });
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            HeadlessEditorWindow.SendMouseDown(window.rootVisualElement, new Vector2(50, 50), button: 0, altKey: true);

            Assert.IsTrue(window.rootVisualElement.HasMouseCapture());
        }

        [UnityTest]
        public IEnumerator MouseDown_LeftButtonWithoutAlt_DoesNotStartPan()
        {
            SetUpAttachedManipulator(_ => { });
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            HeadlessEditorWindow.SendMouseDown(window.rootVisualElement, new Vector2(50, 50), button: 0);

            Assert.IsFalse(window.rootVisualElement.HasMouseCapture());
        }

        [UnityTest]
        public IEnumerator MouseDownThenDrag_InvokesOnDeltaWithMouseMovement()
        {
            Vector2? receivedDelta = null;
            SetUpAttachedManipulator(delta => receivedDelta = delta);
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            HeadlessEditorWindow.SendMouseDown(window.rootVisualElement, new Vector2(50, 50), button: 2);
            HeadlessEditorWindow.SendMouseDrag(window.rootVisualElement, new Vector2(80, 65), button: 2);

            Assert.AreEqual(new Vector2(30, 15), receivedDelta);
        }

        [UnityTest]
        public IEnumerator MouseDrag_WithoutPriorMouseDown_DoesNotInvokeOnDelta()
        {
            bool invoked = false;
            SetUpAttachedManipulator(_ => invoked = true);
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            HeadlessEditorWindow.SendMouseDrag(window.rootVisualElement, new Vector2(999, 999), button: 2);

            Assert.IsFalse(invoked);
        }

        [UnityTest]
        public IEnumerator MouseUp_ReleasesMouseCapture()
        {
            SetUpAttachedManipulator(_ => { });
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            HeadlessEditorWindow.SendMouseDown(window.rootVisualElement, new Vector2(50, 50), button: 2);
            HeadlessEditorWindow.SendMouseUp(window.rootVisualElement, new Vector2(60, 60), button: 2);

            Assert.IsFalse(window.rootVisualElement.HasMouseCapture());
        }
        #endregion
    }
}
