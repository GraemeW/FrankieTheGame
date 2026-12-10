using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEditor;
using UnityEditor.UIElements;
using LowDefMustard.Utils.Tests;
using LowDefMustard.Zones.Editor;

namespace LowDefMustard.Zones.Tests.Editor
{
    public class SceneReferencePropertyDrawerTests
    {
        // Tested:
        //  - CreatePropertyGUI - the row (unbound asset field, no editable name / path);  shows the asset or a mixed value for multi-select
        //      - repair - resyncs a stale GUID silently;  re-links a lost asset by GUID, then path, then exact name;  warns + leaves it unlinked on duplicate names / nothing found
        //      - no repair for a never-set reference, a multi-select or a prefab instance (no override);  a prefab asset is healed
        //  - Asset field change - writes (or clears) asset, name + path on every target;  clear button;  an external change refreshes the field (property tracking)

        // Const Tunables
        private const string _zonesLogPrefix = @"\[Zones\]\S* ";
        private const string _alphaName = "ScratchDrawer_Alpha";
        private const string _alphaExtendedName = "ScratchDrawer_AlphaExtended";
        private const string _betaName = "ScratchDrawer_Beta";
        private const string _dupName = "ScratchDrawer_Dup";
        private const string _missingPath = "Assets/ScratchDrawer_DoesNotExist/Nope.unity";
        private const float _trackingTimeoutSeconds = 3f;

        // State
        private TempAssetFolder tempFolder;
        private string alphaPath;
        private string alphaExtendedPath;
        private string betaPath;
        private string prefabPath;
        private SceneAsset alphaScene;
        private SceneAsset alphaExtendedScene;
        private SceneAsset betaScene;
        private readonly TestObjectTracker tracker = new();
        private readonly List<SerializedObject> serializedObjects = new();
        private EditorWindow window;

        #region Setup
        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            tempFolder = new TempAssetFolder(nameof(SceneReferencePropertyDrawerTests));
            alphaPath = tempFolder.Path($"{_alphaName}.unity");
            alphaExtendedPath = tempFolder.Path($"{_alphaExtendedName}.unity");
            betaPath = tempFolder.Path($"{_betaName}.unity");
            prefabPath = tempFolder.Path("ScratchDrawerHost.prefab");

            alphaScene = CreateSceneAsset(alphaPath);
            alphaExtendedScene = CreateSceneAsset(alphaExtendedPath);
            betaScene = CreateSceneAsset(betaPath);
            CreateSceneAsset($"{tempFolder.CreateSubfolder("Dup1")}/{_dupName}.unity");
            CreateSceneAsset($"{tempFolder.CreateSubfolder("Dup2")}/{_dupName}.unity");
            SceneTestUtility.ResetToEmptyScene();
            AssetDatabase.Refresh();
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            SceneTestUtility.ResetToEmptyScene();
            tempFolder.Dispose();
        }

        [TearDown]
        public void TearDown()
        {
            HeadlessEditorWindow.Close(window);
            foreach (SerializedObject serializedObject in serializedObjects) { serializedObject.Dispose(); }
            serializedObjects.Clear();
            tracker.DestroyAll();
            AssetDatabase.DeleteAsset(prefabPath);
        }
        #endregion

        #region PrivateMethods
        private static SceneAsset CreateSceneAsset(string path)
        {
            SceneTestUtility.CreateSavedScene(path);
            AssetDatabase.ImportAsset(path);
            return AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
        }

        private SceneReferenceHost CreateHost(SceneAsset sceneAsset, string sceneName, string scenePath)
        {
            GameObject hostObject = tracker.CreateGameObject("SceneReferenceHost");
            var host = hostObject.AddComponent<SceneReferenceHost>();
            host.sceneReference = new SceneReference(sceneName) { sceneAsset = sceneAsset, scenePath = scenePath };
            return host;
        }

        private SerializedProperty GetSceneReferenceProperty(params Object[] targets)
        {
            var serializedObject = new SerializedObject(targets);
            serializedObjects.Add(serializedObject);
            return serializedObject.FindProperty(nameof(SceneReferenceHost.sceneReference));
        }

        private static VisualElement BuildDrawerUI(SerializedProperty property) => new SceneReferencePropertyDrawer().CreatePropertyGUI(property);

        private void Attach(VisualElement element)
        {
            window = HeadlessEditorWindow.CreateOffscreenWindow();
            window.rootVisualElement.Add(element);
        }

        private static void AssertReference(SceneReferenceHost host, SceneAsset expectedAsset, string expectedName, string expectedPath)
        {
            if (expectedAsset == null) { Assert.IsTrue(host.sceneReference.sceneAsset == null, "sceneAsset should be empty"); }
            else { Assert.AreEqual(expectedAsset, host.sceneReference.sceneAsset); }
            Assert.AreEqual(expectedName, host.sceneReference.SceneName);
            Assert.AreEqual(expectedPath, host.sceneReference.scenePath);
            string expectedGuid = expectedAsset != null ? AssetDatabase.AssetPathToGUID(expectedPath) : string.Empty;
            Assert.AreEqual(expectedGuid, host.sceneReference.sceneGuid ?? string.Empty, "sceneGuid should follow the scene asset");
        }

        private static Regex RepairedLog(string path) => new(_zonesLogPrefix + "Repaired scene reference for .* \\(path: '" + Regex.Escape(path) + "'\\)\\.$");
        #endregion

        #region StructureTests
        [Test]
        public void CreatePropertyGUI_BuildsRowWithDrawerFields()
        {
            SceneReferenceHost host = CreateHost(alphaScene, _alphaName, alphaPath);
            SerializedProperty property = GetSceneReferenceProperty(host);

            VisualElement root = BuildDrawerUI(property);
            
            Assert.AreEqual(3, root.childCount);
            var field = root[0] as ObjectField;
            VisualElement indicator = root[1];
            var clearButton = root[2] as Button;
            Assert.IsNotNull(field);
            Assert.IsNotNull(indicator);
            Assert.IsNotNull(clearButton);

            Assert.AreEqual(typeof(SceneAsset), field.objectType);
            Assert.IsFalse(field.allowSceneObjects);
            Assert.AreEqual(property.displayName, field.label);
            Assert.IsTrue(field.ClassListContains(BaseField<Object>.alignedFieldUssClassName));
        }

        [Test]
        public void CreatePropertyGUI_SceneAssetFieldIsDeliberatelyUnbound()
        {
            SceneReferenceHost host = CreateHost(alphaScene, _alphaName, alphaPath);

            VisualElement root = BuildDrawerUI(GetSceneReferenceProperty(host));

            Assert.IsTrue(string.IsNullOrEmpty(root.Q<ObjectField>().bindingPath));
        }

        [Test]
        public void CreatePropertyGUI_DoesNotExposeSceneNameOrPathForEditing()
        {
            SceneReferenceHost host = CreateHost(alphaScene, _alphaName, alphaPath);

            VisualElement root = BuildDrawerUI(GetSceneReferenceProperty(host));

            Assert.AreEqual(0, root.Query<TextField>().ToList().Count);
        }

        [Test]
        public void CreatePropertyGUI_ExistingSceneAsset_ShowsItInFieldAndLeavesReferenceUntouched()
        {
            SceneReferenceHost host = CreateHost(alphaScene, _alphaName, alphaPath);

            VisualElement root = BuildDrawerUI(GetSceneReferenceProperty(host));

            Assert.AreEqual(alphaScene, root.Q<ObjectField>().value);
            AssertReference(host, alphaScene, _alphaName, alphaPath);
        }

        [Test]
        public void CreatePropertyGUI_MultipleObjectsWithDifferentScenes_ShowsMixedValue()
        {
            SceneReferenceHost hostA = CreateHost(alphaScene, _alphaName, alphaPath);
            SceneReferenceHost hostB = CreateHost(betaScene, _betaName, betaPath);

            VisualElement root = BuildDrawerUI(GetSceneReferenceProperty(hostA, hostB));

            Assert.IsTrue(root.Q<ObjectField>().showMixedValue);
        }

        [Test]
        public void CreatePropertyGUI_MultipleObjectsWithSameScene_DoesNotShowMixedValue()
        {
            SceneReferenceHost hostA = CreateHost(alphaScene, _alphaName, alphaPath);
            SceneReferenceHost hostB = CreateHost(alphaScene, _alphaName, alphaPath);

            VisualElement root = BuildDrawerUI(GetSceneReferenceProperty(hostA, hostB));

            Assert.IsFalse(root.Q<ObjectField>().showMixedValue);
        }
        #endregion

        #region RelinkTests
        [Test]
        public void CreatePropertyGUI_SceneAssetWithStaleGuid_ResyncsGuidWithoutLog()
        {
            SceneReferenceHost host = CreateHost(alphaScene, _alphaName, alphaPath);
            host.sceneReference.sceneGuid = AssetDatabase.AssetPathToGUID(betaPath);

            BuildDrawerUI(GetSceneReferenceProperty(host));

            AssertReference(host, alphaScene, _alphaName, alphaPath);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void CreatePropertyGUI_NullAssetWithValidGuidButStaleNameAndPath_ReLinksByGuid()
        {
            // e.g. the scene was renamed / moved:  the GUID still finds it
            SceneReferenceHost host = CreateHost(null, "StaleName", _missingPath);
            host.sceneReference.sceneGuid = AssetDatabase.AssetPathToGUID(betaPath);

            LogAssert.Expect(LogType.Log, RepairedLog(betaPath));
            BuildDrawerUI(GetSceneReferenceProperty(host));

            AssertReference(host, betaScene, _betaName, betaPath);
        }

        [Test]
        public void CreatePropertyGUI_NullAssetWithValidPath_ReLinksAssetAndResyncsNameAndPath()
        {
            SceneReferenceHost host = CreateHost(null, "StaleName", alphaPath);
            SerializedProperty property = GetSceneReferenceProperty(host);

            LogAssert.Expect(LogType.Log, RepairedLog(alphaPath));
            VisualElement root = BuildDrawerUI(property);

            AssertReference(host, alphaScene, _alphaName, alphaPath);
            Assert.AreEqual(alphaScene, root.Q<ObjectField>().value);
        }

        [Test]
        public void CreatePropertyGUI_NullAssetWithStalePathButValidName_ReLinksByNameAndResyncsPath()
        {
            SceneReferenceHost host = CreateHost(null, _betaName, _missingPath);
            SerializedProperty property = GetSceneReferenceProperty(host);

            LogAssert.Expect(LogType.Log, RepairedLog(betaPath));
            VisualElement root = BuildDrawerUI(property);

            AssertReference(host, betaScene, _betaName, betaPath);
            Assert.AreEqual(betaScene, root.Q<ObjectField>().value);
        }

        [Test]
        public void CreatePropertyGUI_NullAssetWithNameOnly_ReLinksToExactNameMatchNotLongerNames()
        {
            // "ScratchDrawer_AlphaExtended" also matches the asset search for "ScratchDrawer_Alpha", but isn't an exact name match
            SceneReferenceHost host = CreateHost(null, _alphaName, string.Empty);
            SerializedProperty property = GetSceneReferenceProperty(host);

            LogAssert.Expect(LogType.Log, RepairedLog(alphaPath));
            BuildDrawerUI(property);

            AssertReference(host, alphaScene, _alphaName, alphaPath);
            Assert.AreNotEqual(alphaExtendedScene, host.sceneReference.sceneAsset);
        }

        [Test]
        public void CreatePropertyGUI_NullAssetWithDuplicateSceneNames_WarnsAndLeavesReferenceUnlinked()
        {
            SceneReferenceHost host = CreateHost(null, _dupName, string.Empty);
            SerializedProperty property = GetSceneReferenceProperty(host);

            LogAssert.Expect(LogType.Warning, new Regex(_zonesLogPrefix + "Found duplicate scenes named '" + _dupName + "'"));
            LogAssert.Expect(LogType.Warning, new Regex(_zonesLogPrefix + "Could not repair scene reference for "));
            VisualElement root = BuildDrawerUI(property);

            Assert.IsTrue(host.sceneReference.sceneAsset == null);
            Assert.AreEqual(_dupName, host.sceneReference.SceneName);
            Assert.IsTrue(root.Q<ObjectField>().value == null);
        }

        [Test]
        public void CreatePropertyGUI_NullAssetWithNothingFindable_WarnsAndLeavesReferenceUnlinked()
        {
            SceneReferenceHost host = CreateHost(null, "ScratchDrawer_DoesNotExist", _missingPath);
            SerializedProperty property = GetSceneReferenceProperty(host);

            LogAssert.Expect(LogType.Warning, new Regex(_zonesLogPrefix + "Could not repair scene reference for .* \\(path: '" + Regex.Escape(_missingPath) + "', name: 'ScratchDrawer_DoesNotExist'\\)\\. Re-link it manually\\.$"));
            BuildDrawerUI(property);

            Assert.IsTrue(host.sceneReference.sceneAsset == null);
            Assert.AreEqual("ScratchDrawer_DoesNotExist", host.sceneReference.SceneName);
            Assert.AreEqual(_missingPath, host.sceneReference.scenePath);
        }

        [Test]
        public void CreatePropertyGUI_NeverSetReference_DoesNotAttemptRepair()
        {
            SceneReferenceHost host = CreateHost(null, null, null);

            VisualElement root = BuildDrawerUI(GetSceneReferenceProperty(host));

            LogAssert.NoUnexpectedReceived(); // An attempted repair would have warned that nothing could be found
            Assert.IsTrue(host.sceneReference.sceneAsset == null);
            Assert.IsFalse(host.sceneReference.IsSet());
            Assert.IsTrue(root.Q<ObjectField>().value == null);
        }

        [Test]
        public void CreatePropertyGUI_MultipleObjectsSelected_DoesNotRelinkEither()
        {
            SceneReferenceHost hostA = CreateHost(null, _alphaName, alphaPath);
            SceneReferenceHost hostB = CreateHost(null, _alphaName, alphaPath);

            BuildDrawerUI(GetSceneReferenceProperty(hostA, hostB));

            LogAssert.NoUnexpectedReceived();
            Assert.IsTrue(hostA.sceneReference.sceneAsset == null);
            Assert.IsTrue(hostB.sceneReference.sceneAsset == null);
        }

        [Test]
        public void CreatePropertyGUI_PrefabInstance_DoesNotRelinkOrAddOverride()
        {
            SceneReferenceHost prefabSource = CreateHost(null, _alphaName, alphaPath);
            GameObject prefabAsset = PrefabUtility.SaveAsPrefabAsset(prefabSource.gameObject, prefabPath);
            var instanceObject = tracker.Track((GameObject)PrefabUtility.InstantiatePrefab(prefabAsset));
            var instanceHost = instanceObject.GetComponent<SceneReferenceHost>();

            BuildDrawerUI(GetSceneReferenceProperty(instanceHost));

            LogAssert.NoUnexpectedReceived();
            Assert.IsTrue(instanceHost.sceneReference.sceneAsset == null);
            Assert.IsFalse(PrefabUtility.HasPrefabInstanceAnyOverrides(instanceObject, false));
        }

        [Test]
        public void CreatePropertyGUI_PrefabAsset_HealsTheAssetReference()
        {
            SceneReferenceHost prefabSource = CreateHost(null, _alphaName, alphaPath);
            GameObject prefabAsset = PrefabUtility.SaveAsPrefabAsset(prefabSource.gameObject, prefabPath);
            var prefabHost = prefabAsset.GetComponent<SceneReferenceHost>();

            LogAssert.Expect(LogType.Log, RepairedLog(alphaPath));
            BuildDrawerUI(GetSceneReferenceProperty(prefabHost));

            Assert.AreEqual(alphaScene, prefabHost.sceneReference.sceneAsset);
        }
        #endregion

        #region CallbackTests
        [UnityTest]
        public IEnumerator AssetFieldChanged_ToScene_WritesAssetNameAndPath()
        {
            SceneReferenceHost host = CreateHost(alphaScene, _alphaName, alphaPath);
            VisualElement root = BuildDrawerUI(GetSceneReferenceProperty(host));
            Attach(root);
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            root.Q<ObjectField>().value = betaScene;
            yield return null;

            AssertReference(host, betaScene, _betaName, betaPath);
        }

        [UnityTest]
        public IEnumerator AssetFieldChanged_ToNull_ClearsAssetNameAndPath()
        {
            SceneReferenceHost host = CreateHost(alphaScene, _alphaName, alphaPath);
            VisualElement root = BuildDrawerUI(GetSceneReferenceProperty(host));
            Attach(root);
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            root.Q<ObjectField>().value = null;
            yield return null;

            AssertReference(host, null, string.Empty, string.Empty);
        }

        [UnityTest]
        public IEnumerator AssetFieldChanged_MultipleDifferentValues_AppliesToEveryTarget()
        {
            SceneReferenceHost hostA = CreateHost(alphaScene, _alphaName, alphaPath);
            SceneReferenceHost hostB = CreateHost(betaScene, _betaName, betaPath);
            VisualElement root = BuildDrawerUI(GetSceneReferenceProperty(hostA, hostB));
            Attach(root);
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            root.Q<ObjectField>().value = alphaExtendedScene;
            yield return null;

            AssertReference(hostA, alphaExtendedScene, _alphaExtendedName, alphaExtendedPath);
            AssertReference(hostB, alphaExtendedScene, _alphaExtendedName, alphaExtendedPath);
        }

        [UnityTest]
        public IEnumerator ClearButtonClick_ClearsReferenceAndField()
        {
            SceneReferenceHost host = CreateHost(alphaScene, _alphaName, alphaPath);
            VisualElement root = BuildDrawerUI(GetSceneReferenceProperty(host));
            Attach(root);
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            HeadlessEditorWindow.SendClick(root.Q<Button>());
            yield return null;

            AssertReference(host, null, string.Empty, string.Empty);
            Assert.IsTrue(root.Q<ObjectField>().value == null);
        }

        [UnityTest]
        public IEnumerator ClearButtonClick_WhenAlreadyEmpty_LeavesReferenceEmpty()
        {
            SceneReferenceHost host = CreateHost(null, null, null);
            VisualElement root = BuildDrawerUI(GetSceneReferenceProperty(host));
            Attach(root);
            yield return HeadlessEditorWindow.WaitUntilSettled(window);

            HeadlessEditorWindow.SendClick(root.Q<Button>());
            yield return null;

            Assert.IsTrue(host.sceneReference.sceneAsset == null);
            Assert.IsFalse(host.sceneReference.IsSet());
            Assert.IsTrue(root.Q<ObjectField>().value == null);
        }

        [UnityTest]
        public IEnumerator ExternalChangeToSceneAsset_RefreshesFieldViaPropertyTracking()
        {
            SceneReferenceHost host = CreateHost(alphaScene, _alphaName, alphaPath);
            SerializedProperty property = GetSceneReferenceProperty(host);
            VisualElement root = BuildDrawerUI(property);
            Attach(root);
            yield return HeadlessEditorWindow.WaitUntilSettled(window);
            var field = root.Q<ObjectField>();

            // Changed through a second SerializedObject, like an inspector elsewhere editing the same object
            var otherSerializedObject = new SerializedObject(host);
            serializedObjects.Add(otherSerializedObject);
            otherSerializedObject.FindProperty($"{nameof(SceneReferenceHost.sceneReference)}.{nameof(SceneReference.sceneAsset)}").objectReferenceValue = betaScene;
            otherSerializedObject.ApplyModifiedPropertiesWithoutUndo();

            // Property tracking polls on the editor's schedule, so wait (bounded) rather than assuming a frame count
            yield return TestWait.Until(() =>
            {
                property.serializedObject.Update();
                return field.value == betaScene;
            }, _trackingTimeoutSeconds);

            Assert.AreEqual(betaScene, field.value);
        }
        #endregion
    }
}
