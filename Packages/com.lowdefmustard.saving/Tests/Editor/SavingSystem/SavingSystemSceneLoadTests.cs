using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LowDefMustard.Saving.Tests.Editor
{
    public class SavingSystemSceneLoadTests
    {
        // Tested:
        //  - TryGetLastScene - returns the saved scene key;  no saved scene (or no save file) warns + returns false
        //      - state overload reads a held state (null / no scene warns + returns false)
        //  - ManualUpdateLastScene - warns only when the editorIsSceneLoadable hook reports the scene as not loadable
        // Not Tested:
        //  - editorIsSceneLoadable hook (the project's Addressables check) - set by project editor code, stubbed here

        // Const
        private const string _tempSaveFile = "_TEMP_SavingSystemSceneLoad_SafeToDelete";
        private const string _savedSceneName = "SavingSystemSceneLoadTests_SavedScene";

        // State
        private System.Func<string, bool> originalIsSceneLoadable;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            originalIsSceneLoadable = SavingSystem.editorIsSceneLoadable;
            SavingSystem.editorIsSceneLoadable = null;
        }

        [TearDown]
        public void TearDown()
        {
            SavingSystem.editorIsSceneLoadable = originalIsSceneLoadable;
            TempSaveFiles.Delete(_tempSaveFile);
        }
        #endregion

        #region Tests
        [Test]
        public void TryGetLastScene_SavedScene_ReturnsSceneKey()
        {
            var state = new JObject();
            SavingSystem.ManualUpdateLastScene(state, _savedSceneName);
            SavingSystem.ManualSave(_tempSaveFile, state);

            Assert.IsTrue(SavingSystem.TryGetLastScene(_tempSaveFile, out string sceneKey));
            Assert.AreEqual(_savedSceneName, sceneKey);
        }

        [Test]
        public void TryGetLastScene_NoSavedScene_WarnsAndReturnsFalse()
        {
            SavingSystem.ManualSave(_tempSaveFile, new JObject());
            LogAssert.Expect(LogType.Warning, new Regex("has no last scene, so it can't be loaded"));

            Assert.IsFalse(SavingSystem.TryGetLastScene(_tempSaveFile, out _));
        }

        [Test]
        public void TryGetLastScene_NoSaveFile_WarnsAndReturnsFalse()
        {
            LogAssert.Expect(LogType.Warning, new Regex("has no last scene, so it can't be loaded"));

            Assert.IsFalse(SavingSystem.TryGetLastScene(_tempSaveFile, out _));
        }

        [Test]
        public void TryGetLastScene_HeldState_ReturnsItsSceneKey()
        {
            var state = new JObject();
            SavingSystem.ManualUpdateLastScene(state, _savedSceneName);

            Assert.IsTrue(SavingSystem.TryGetLastScene(state, out string sceneKey));
            Assert.AreEqual(_savedSceneName, sceneKey);
        }

        [Test]
        public void TryGetLastScene_HeldStateWithoutScene_WarnsAndReturnsFalse()
        {
            LogAssert.Expect(LogType.Warning, new Regex("has no last scene, so it can't be loaded"));
            LogAssert.Expect(LogType.Warning, new Regex("has no last scene, so it can't be loaded"));

            Assert.IsFalse(SavingSystem.TryGetLastScene(new JObject(), out _));
            Assert.IsFalse(SavingSystem.TryGetLastScene((JObject)null, out _));
        }

        [Test]
        public void ManualUpdateLastScene_HookReportsNotLoadable_LogsWarning()
        {
            SavingSystem.editorIsSceneLoadable = _ => false;
            LogAssert.Expect(LogType.Warning, new Regex($"Last scene set to '{_savedSceneName}'"));

            SavingSystem.ManualUpdateLastScene(new JObject(), _savedSceneName);
        }

        [Test]
        public void ManualUpdateLastScene_HookReportsLoadable_NoWarning()
        {
            SavingSystem.editorIsSceneLoadable = _ => true;

            SavingSystem.ManualUpdateLastScene(new JObject(), _savedSceneName);

            LogAssert.NoUnexpectedReceived();
        }
        #endregion
    }
}
