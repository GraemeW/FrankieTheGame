using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Saving.Tests.Editor
{
    public class SavingSystemCorruptFileTests
    {
        // Tested:
        //  - Unreadable save file (garbage, cut off mid-JSON, the wrong envelope shape, undecryptable payload, a non-object payload) - Warning -> empty state -> LoadWithinScene restores nothing
        //  - Malformed entity entry (not an object) or component entry (not a SaveState) - Warning -> skip -> rest still restore
        //  - ManualGetLastScene - a last scene that isn't a string reads as blank
        //  - Save over an unreadable file - writes a fresh, readable file
        //  - Atomic write - no temp file left after a save;  a stale temp file is replaced;  ListSaves ignores temp files
        // Not Tested:
        //  - File-system errors (locked file, permissions, full disk) - out of scope, no Try API to guard them with
        //  - A crash mid-write - can't be simulated;  covered by design (temp file + swap)
        // Notes:
        //  - Corrupt files are written raw to the save path (TempSaveFiles.PathFor);  the temp file is that path + ".tmp"

        // Const
        private const string _tempSaveFile = "_TEMP_SavingSystemCorruptFile_SafeToDelete";
        private const string _sceneKey = "SavingSystemCorruptFileTests_SceneKey";
        [NoAutoStaticsCleanup] private static readonly Regex _unreadableWarning = new($"Save file '{_tempSaveFile}' is unreadable");
        [NoAutoStaticsCleanup] private static readonly Regex _malformedEntityWarning = new("Save data for an entity is malformed");
        [NoAutoStaticsCleanup] private static readonly Regex _malformedComponentWarning = new("Save data for '.*' is malformed");

        // State
        private readonly TestObjectTracker tracker = new();

        #region Setup
        [TearDown]
        public void TearDown()
        {
            tracker.DestroyAll();
            TempSaveFiles.Delete(_tempSaveFile);
            if (File.Exists(TempPath())) { File.Delete(TempPath()); }
        }
        #endregion

        #region Helpers
        private static string SavePath() => TempSaveFiles.PathFor(_tempSaveFile);
        private static string TempPath() => SavePath() + ".tmp";
        private static void WriteRaw(string text) => File.WriteAllText(SavePath(), text);
        private static string Envelope(bool isEncrypted, string payload) => new JObject { ["encryptionEnabled"] = isEncrypted, ["payload"] = payload }.ToString();
        private static string ComponentStateKey() => typeof(TestSaveableComponent).ToString();

        private string ValidSaveText()
        {
            SaveableTestBuilders.SpawnSaveableEntity(tracker, "Source", "value");
            SavingSystem.Save(_tempSaveFile, _sceneKey);
            tracker.DestroyAll();
            return File.ReadAllText(SavePath());
        }

        private static string[] UnreadableFiles(string validSaveText) => new[]
        {
            "\u0000\u0001 garbage ÿ",
            validSaveText[..(validSaveText.Length / 2)], // Cut off mid-JSON
            "[1, 2, 3]", // Valid JSON, not an envelope
            "{\"someKey\": 1}", // An object, but no payload
            Envelope(true, "!!! not base64 !!!"),
            Envelope(true, System.Convert.ToBase64String(new byte[32])), // Valid base64, garbage ciphertext
            Envelope(false, "[1, 2]"), // Payloads that aren't JSON objects
            Envelope(false, "42"),
        };
        #endregion

        #region UnreadableFile
        [Test]
        public void ManualGetFullState_UnreadableFile_WarnsAndReturnsEmptyState()
        {
            string validSaveText = ValidSaveText();
            foreach (string fileText in UnreadableFiles(validSaveText))
            {
                WriteRaw(fileText);
                LogAssert.Expect(LogType.Warning, _unreadableWarning);

                JObject state = SavingSystem.ManualGetFullState(_tempSaveFile);

                Assert.IsNotNull(state, fileText);
                Assert.IsFalse(state.Properties().Any(), fileText);
            }
        }

        [Test]
        public void LoadWithinScene_UnreadableFile_RestoresNothing()
        {
            string validSaveText = ValidSaveText();
            (_, _, TestSaveableComponent component) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Target", null);
            foreach (string fileText in UnreadableFiles(validSaveText))
            {
                WriteRaw(fileText);
                LogAssert.Expect(LogType.Warning, _unreadableWarning);

                Assert.DoesNotThrow(() => SavingSystem.LoadWithinScene(_tempSaveFile), fileText);
                Assert.IsFalse(component.restoreStateWasCalled, fileText);
            }
        }

        [Test]
        public void TryGetLastScene_UnreadableFile_ReturnsFalse()
        {
            WriteRaw("garbage");
            LogAssert.Expect(LogType.Warning, _unreadableWarning);
            LogAssert.Expect(LogType.Warning, new Regex("has no last scene, so it can't be loaded"));

            Assert.IsFalse(SavingSystem.TryGetLastScene(_tempSaveFile, out string sceneKey));
            Assert.IsEmpty(sceneKey);
        }

        [Test]
        public void Save_OverUnreadableFile_WritesFreshReadableFile()
        {
            WriteRaw("garbage");
            (_, SaveableEntity entity, _) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Player", "value");
            LogAssert.Expect(LogType.Warning, _unreadableWarning);

            SavingSystem.Save(_tempSaveFile, _sceneKey);

            JObject state = SavingSystem.ManualGetFullState(_tempSaveFile);
            Assert.IsTrue(state.ContainsKey(entity.GetUniqueIdentifier()));
            Assert.AreEqual(_sceneKey, SavingSystem.ManualGetLastScene(state));
        }
        #endregion

        #region MalformedEntries
        [Test]
        public void LoadWithinScene_EntityEntryNotAnObject_SkipsItOthersRestore()
        {
            (_, SaveableEntity badEntity, TestSaveableComponent badComponent) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Bad", null);
            (_, SaveableEntity goodEntity, TestSaveableComponent goodComponent) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Good", "value");
            Assert.IsTrue(goodEntity.TryCaptureState(null, out JToken goodState));
            SavingSystem.ManualSave(_tempSaveFile, new JObject { [badEntity.GetUniqueIdentifier()] = "not an object", [goodEntity.GetUniqueIdentifier()] = goodState });
            LogAssert.Expect(LogType.Warning, _malformedEntityWarning); // Once per restore pass
            LogAssert.Expect(LogType.Warning, _malformedEntityWarning);

            SavingSystem.LoadWithinScene(_tempSaveFile);

            Assert.IsFalse(badComponent.restoreStateWasCalled);
            Assert.IsTrue(goodComponent.restoreStateWasCalled);
        }

        [Test]
        public void LoadWithinScene_ComponentEntryNotASaveState_SkipsItOthersRestore()
        {
            (_, SaveableEntity badEntity, TestSaveableComponent badComponent) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Bad", null);
            (_, SaveableEntity goodEntity, TestSaveableComponent goodComponent) = SaveableTestBuilders.SpawnSaveableEntity(tracker, "Good", "value");
            Assert.IsTrue(goodEntity.TryCaptureState(null, out JToken goodState));
            var badState = new JObject { [ComponentStateKey()] = "not a save state" };
            SavingSystem.ManualSave(_tempSaveFile, new JObject { [badEntity.GetUniqueIdentifier()] = badState, [goodEntity.GetUniqueIdentifier()] = goodState });
            LogAssert.Expect(LogType.Warning, _malformedComponentWarning); // Once per restore pass
            LogAssert.Expect(LogType.Warning, _malformedComponentWarning);

            SavingSystem.LoadWithinScene(_tempSaveFile);

            Assert.IsFalse(badComponent.restoreStateWasCalled);
            Assert.IsTrue(goodComponent.restoreStateWasCalled);
        }

        [Test]
        public void ManualGetLastScene_LastSceneNotAString_ReturnsBlank()
        {
            var state = new JObject { ["lastScene"] = new JObject { ["nested"] = 1 } };

            Assert.IsEmpty(SavingSystem.ManualGetLastScene(state));
        }
        #endregion

        #region AtomicWrite
        [Test]
        public void Save_LeavesNoTempFile()
        {
            SavingSystem.ManualSave(_tempSaveFile, new JObject { ["key"] = "first" });
            SavingSystem.ManualSave(_tempSaveFile, new JObject { ["key"] = "second" }); // Over an existing file (File.Replace path)

            Assert.IsFalse(File.Exists(TempPath()));
            Assert.AreEqual("second", SavingSystem.ManualGetFullState(_tempSaveFile)["key"]?.Value<string>());
        }

        [Test]
        public void Save_StaleTempFile_IsReplaced()
        {
            File.WriteAllText(TempPath(), "stale, from a crash mid-write");

            SavingSystem.ManualSave(_tempSaveFile, new JObject { ["key"] = "value" });

            Assert.IsFalse(File.Exists(TempPath()));
            Assert.AreEqual("value", SavingSystem.ManualGetFullState(_tempSaveFile)["key"]?.Value<string>());
        }

        [Test]
        public void ListSaves_IgnoresTempFiles()
        {
            File.WriteAllText(TempPath(), "stale, from a crash mid-write");

            CollectionAssert.DoesNotContain(SavingSystem.ListSaves().ToList(), _tempSaveFile);
            CollectionAssert.DoesNotContain(SavingSystem.ListSaves().ToList(), _tempSaveFile + ".sav");
        }
        #endregion
    }
}
