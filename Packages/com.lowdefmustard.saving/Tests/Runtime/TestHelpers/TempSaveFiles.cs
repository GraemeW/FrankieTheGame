using System.IO;
using UnityEngine;

namespace LowDefMustard.Saving.Tests
{
    public static class TempSaveFiles
    {
        // Note:  Mirrors SavingSystem's save path (persistentDataPath/<saveFile>.sav)

        public static string PathFor(string saveFile) => Path.Combine(Application.persistentDataPath, saveFile + ".sav");

        public static void Delete(params string[] saveFiles)
        {
            foreach (string saveFile in saveFiles)
            {
                string path = PathFor(saveFile);
                if (File.Exists(path)) { File.Delete(path); }
            }
        }
    }
}
