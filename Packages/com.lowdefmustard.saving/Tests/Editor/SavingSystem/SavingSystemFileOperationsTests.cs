using Newtonsoft.Json.Linq;
using NUnit.Framework;
using System.IO;
using System.Linq;

namespace LowDefMustard.Saving.Tests.Editor
{
    public class SavingSystemFileOperationsTests
    {
        // Tested:
        //  - File methods that work on JObject state alone - ManualSave, ManualGetFullState (empty for a missing file), Delete, ListSaves, CopySaveToSave

        // Distinct disposable names per test to avoid cross-test file collisions
        private const string _tempSaveFileA = "_TEMP_SavingSystemFileOpsA_SafeToDelete";
        private const string _tempSaveFileB = "_TEMP_SavingSystemFileOpsB_SafeToDelete";

        private static string PathFor(string saveFile) => TempSaveFiles.PathFor(saveFile);

        [TearDown]
        public void TearDown()
        {
            TempSaveFiles.Delete(_tempSaveFileA, _tempSaveFileB);
        }

        [Test]
        public void ManualGetFullState_NonexistentFile_ReturnsEmptyJObject()
        {
            JObject state = SavingSystem.ManualGetFullState(_tempSaveFileA);

            Assert.IsNotNull(state);
            Assert.IsFalse(state.Properties().Any());
        }

        [Test]
        public void Delete_RemovesFileFromDisk()
        {
            SavingSystem.ManualSave(_tempSaveFileA, new JObject { ["key"] = "value" });
            Assert.IsTrue(File.Exists(PathFor(_tempSaveFileA)));

            SavingSystem.Delete(_tempSaveFileA);

            Assert.IsFalse(File.Exists(PathFor(_tempSaveFileA)));
        }

        [Test]
        public void ListSaves_ReflectsSaveAndDelete()
        {
            SavingSystem.ManualSave(_tempSaveFileA, new JObject());
            CollectionAssert.Contains(SavingSystem.ListSaves().ToList(), _tempSaveFileA);

            SavingSystem.Delete(_tempSaveFileA);
            CollectionAssert.DoesNotContain(SavingSystem.ListSaves().ToList(), _tempSaveFileA);
        }

        [Test]
        public void CopySaveToSave_DuplicatesStateUnderNewFileName()
        {
            var originalState = new JObject { ["someKey"] = "someValue" };
            SavingSystem.ManualSave(_tempSaveFileA, originalState);

            SavingSystem.CopySaveToSave(_tempSaveFileA, _tempSaveFileB);

            Assert.IsTrue(File.Exists(PathFor(_tempSaveFileB)));
            JObject copiedState = SavingSystem.ManualGetFullState(_tempSaveFileB);
            Assert.AreEqual("someValue", copiedState["someKey"]?.ToObject<string>());
        }
    }
}
