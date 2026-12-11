using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Saving;
using Frankie.Saving;

namespace Frankie.Tests.Editor
{
    public class SaveFileManagerContinueTests
    {
        // Tested:
        //  - Continue refused up front (no current save;  a save with no last scene) - calls the failure callback exactly once, and a null callback is safe
        //  - LoadGame of a save with no last scene - calls the failure callback exactly once (via Continue)
        //  - HasContinuableSave - false with no current save or one with no last scene;  true with a last scene
        // Not Tested:
        //  - A started load that then fails (RestoreLoadedSave's path) - needs a live scene loader + Addressables scene load
        //  - The menus' input hand-back (StartMenu / LoadGameMenu / GameOverMenu) - needs the UIBox + controller stack;  checked manually
        // Notes:
        //  - The current save lives in PlayerPrefs ~ we snapshot in SetUp and put back in TearDown
        //  - The missing save name never exists on disk, so the save's last-scene lookup reads an empty state;  the real save is written to a temp file + deleted in TearDown

        // Const
        private const string _missingSaveName = "SaveFileManagerContinueTests_NoSuchSave";
        private const string _tempSaveName = "SaveFileManagerContinueTests_TempSave";
        private const string _tempSceneKey = "00000000000000000000000000000003"; // Never loaded ~ only needs to be non-blank
        [NoAutoStaticsCleanup] private static readonly Regex _noLastSceneWarning = new("has no last scene, so it can't be loaded");

        // State
        private bool hadCurrentSave;
        private string originalCurrentSave;
        private int failedCount;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            hadCurrentSave = PlayerPrefsController.CurrentSaveKeyExists();
            originalCurrentSave = hadCurrentSave ? PlayerPrefsController.GetCurrentSave() : null;
            failedCount = 0;
        }

        [TearDown]
        public void TearDown()
        {
            if (hadCurrentSave) { SaveFileManager.SetCurrentSave(originalCurrentSave, false); } // Also re-announces its frame colour
            else { PlayerPrefsController.DeleteCurrentSave(); }
            SavingSystem.Delete(_tempSaveName);
        }
        #endregion

        #region Helpers
        private void OnFailed() => failedCount++;
        #endregion

        #region Tests
        [Test]
        public void Continue_NoCurrentSave_CallsFailedOnce()
        {
            PlayerPrefsController.DeleteCurrentSave();

            SaveFileManager.Continue(OnFailed);

            Assert.AreEqual(1, failedCount);
        }

        [Test]
        public void Continue_SaveWithNoLastScene_CallsFailedOnce()
        {
            SaveFileManager.SetCurrentSave(_missingSaveName, false);
            LogAssert.Expect(LogType.Warning, _noLastSceneWarning);

            SaveFileManager.Continue(OnFailed);

            Assert.AreEqual(1, failedCount);
        }

        [Test]
        public void Continue_SaveWithNoLastScene_NullCallback_DoesNotThrow()
        {
            SaveFileManager.SetCurrentSave(_missingSaveName, false);
            LogAssert.Expect(LogType.Warning, _noLastSceneWarning);

            Assert.DoesNotThrow(() => SaveFileManager.Continue());
        }

        [Test]
        public void LoadGame_SaveWithNoLastScene_CallsFailedOnce()
        {
            LogAssert.Expect(LogType.Warning, _noLastSceneWarning);

            SaveFileManager.LoadGame(_missingSaveName, OnFailed);

            Assert.AreEqual(1, failedCount);
            Assert.AreEqual(_missingSaveName, SaveFileManager.GetCurrentSaveName(), "Precondition:  LoadGame sets the current save before continuing");
        }

        [Test]
        public void HasContinuableSave_NoCurrentSave_IsFalse()
        {
            PlayerPrefsController.DeleteCurrentSave();

            Assert.IsFalse(SaveFileManager.HasContinuableSave());
        }

        [Test]
        public void HasContinuableSave_SaveWithNoLastScene_IsFalse()
        {
            SaveFileManager.SetCurrentSave(_missingSaveName, false);

            Assert.IsFalse(SaveFileManager.HasContinuableSave());
        }

        [Test]
        public void HasContinuableSave_SaveWithLastScene_IsTrue()
        {
            SavingSystem.Save(_tempSaveName, _tempSceneKey);
            SaveFileManager.SetCurrentSave(_tempSaveName, false);

            Assert.IsTrue(SaveFileManager.HasContinuableSave());
        }
        #endregion
    }
}
