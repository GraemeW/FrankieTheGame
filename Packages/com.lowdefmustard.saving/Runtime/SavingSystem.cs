using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using LowDefMustard.Core;
using Object = UnityEngine.Object;

namespace LowDefMustard.Saving
{
    public static class SavingSystem
    {
        // Constants
        private const string _saveFileExtension = ".sav";
        private const string _tempFileExtension = ".tmp"; // Atomic writes:  <file>.sav.tmp, then swapped in
        private const string _saveLastScene = "lastScene";
        private const bool _encryptionEnabled = true;

        // Editor Hooks
#if UNITY_EDITOR
        [NoAutoStaticsCleanup] public static Func<string, bool> editorIsSceneLoadable; // Set by the project's editor code, e.g. against its scene load mechanism (Addressables)
        [NoAutoStaticsCleanup] public static Func<string> editorGetActiveSceneKey; // Set by the project's editor code ~ the active scene's key, for the Save Editor
#endif

        #region DataStructures
        [Serializable]
        private class SaveSuper
        {
            public bool encryptionEnabled;
            public string payload;

            public SaveSuper(bool encryptionEnabled, string payload)
            {
                this.encryptionEnabled = encryptionEnabled;
                this.payload = payload;
            }
        }
        #endregion

        #region Getters
        private static string GetPathFromSaveFile(string saveFile) => Path.Combine(Application.persistentDataPath, saveFile + ".sav");
        
        public static IEnumerable<string> ListSaves()
        {
            List<string> saveFiles = Directory.EnumerateFiles(Application.persistentDataPath).ToList();
            foreach (var path in saveFiles.Where(path => Path.GetExtension(path) == _saveFileExtension))
            {
                yield return Path.GetFileNameWithoutExtension(path);
            }
        }
        
        public static List<SaveableEntity> GetValidSaveableEntities()
        {
            List<SaveableEntity> saveableEntities = Object.FindObjectsByType<SaveableEntity>(FindObjectsInactive.Include).Where(saveableEntity => !saveableEntity.IsSaveRestricted()).ToList();
            foreach (SaveableEntity saveableEntity in saveableEntities.Where(saveableEntity => !saveableEntity.gameObject.activeSelf))
            {
                // Manually toggle enable/disable to ensure base properties set
                saveableEntity.gameObject.SetActive(true);
                saveableEntity.gameObject.SetActive(false);
            }
            LDMLog.Info(LDMLogCategory.Saving, $"Found {saveableEntities.Count} saveable entities.");
            return saveableEntities;
        }
        
        public static JObject ManualGetFullState(string saveFile) => LoadFile(saveFile);

        public static JToken ManualGetStateEntityToken(string saveFile, SaveableEntity saveableEntity) => GetStateEntityToken(LoadFile(saveFile), saveableEntity);

        public static IEnumerable<SaveState> ManualGetSavedStates(JObject fullState, Type saveableType)
        {
            // Every entity's saved state for one ISaveable type ~ reads a save without its entities (e.g. to preload what a restore will need)
            if (fullState == null || saveableType == null) { yield break; }
            
            string stateKey = SaveableEntity.GetStateKey(saveableType);
            foreach (JProperty entityEntry in fullState.Properties())
            {
                if (entityEntry.Value is not JObject stateDictionary) { continue; } // e.g. the last scene entry
                if (stateDictionary[stateKey].TryToObject(out SaveState saveState)) { yield return saveState; }
            }
        }
        
        public static bool HasLastScene(string saveFile) => !string.IsNullOrWhiteSpace(saveFile) && !string.IsNullOrWhiteSpace(ManualGetLastScene(LoadFile(saveFile)));
        
        public static bool TryGetLastScene(string saveFile, out string sceneKey) => TryGetLastScene(LoadFile(saveFile), saveFile, out sceneKey);
        public static bool TryGetLastScene(JObject state, string saveFile, out string sceneKey)
        {
            sceneKey = ManualGetLastScene(state);
            if (!string.IsNullOrWhiteSpace(sceneKey)) { return true; }

            LDMLog.Warning(LDMLogCategory.Saving, $"Save '{saveFile}' has no last scene, so it can't be loaded.");
            return false;
        }
        
        public static string ManualGetLastScene(JObject state)
        {
            if (state == null) { return string.Empty; }
            return state[_saveLastScene].TryToObject(out string sceneKey) ? sceneKey : string.Empty;
        }
        #endregion
        
        #region PublicMethods
        public static void LoadWithinScene(JObject fullState) => RestoreState(fullState);
        public static void LoadWithinScene(string saveFile)
        {
            JObject state = LoadFile(saveFile);
            RestoreState(state);
        }

        public static void Save(string saveFile, string sceneKey = null)
        {
            JObject state = LoadFile(saveFile);
            CaptureState(state, sceneKey);
            SaveFile(saveFile, state);
        }

        public static void CopySessionToSave(string sessionFile, string saveFile, string sceneKey) // null sceneKey -> keeps current save scene
        {
            JObject state = LoadFile(sessionFile);
            CaptureState(state, sceneKey);
            SaveFile(saveFile, state);
        }

        public static void CopySaveToSession(string saveFile, string sessionFile, string sceneKey) // null sceneKey -> keeps current save scene
        {
            JObject state = LoadFile(saveFile);
            CaptureState(state, sceneKey);
            SaveFile(sessionFile, state);
        }

        public static void CopySaveToSession(JObject saveState, string sessionFile, string sceneKey)
        {
            JObject state = saveState != null ? (JObject)saveState.DeepClone() : new JObject();
            CaptureState(state, sceneKey);
            SaveFile(sessionFile, state);
        }

        public static void CopySaveToSave(string inputSaveFile, string copySaveFile)
        {
            JObject state = LoadFile(inputSaveFile);
            SaveFile(copySaveFile, state);
        }

        public static void Append(string sessionFile, SaveableEntity saveableEntity)
        {
            JObject state = LoadFile(sessionFile);
            CaptureIndividualState(state, saveableEntity);
            LDMLog.Info(LDMLogCategory.Saving, $"Appended entity state to '{sessionFile}'.");
            SaveFile(sessionFile, state);
        }

        public static void CopyCorePlayerStateToSave(string saveFile)
        {
            JObject state = LoadFile(saveFile);
            CaptureState(state, null, true);
            SaveFile(saveFile, state);
        }

        public static void Delete(string saveFile)
        {
            File.Delete(GetPathFromSaveFile(saveFile));
            LDMLog.Info(LDMLogCategory.Saving, $"Deleted save file '{saveFile}'.");
        }

        public static void ManualUpdateLastScene(JObject state, string sceneKey)
        {
            if (string.IsNullOrEmpty(sceneKey)) { LDMLog.Warning(LDMLogCategory.Saving, "Invalid sceneKey (null or empty).  Skipping manual update."); return; }
#if UNITY_EDITOR
            if (editorIsSceneLoadable != null && !editorIsSceneLoadable(sceneKey)) { LDMLog.Warning(LDMLogCategory.Saving, $"Last scene set to '{sceneKey}', but it can't be loaded by that key at runtime. The save may not load correctly."); }
#endif
            state[_saveLastScene] = sceneKey;
        }

        public static void ManualAddOverWriteToState(JObject state, JToken stateToAdd, string uniqueIdentifier)
        {
            if (string.IsNullOrEmpty(uniqueIdentifier)) { return; }
            stateToAdd ??= new JObject();
            state[uniqueIdentifier] = stateToAdd;
        }

        public static void ManualSave(string saveFile, JObject state)
        {
            SaveFile(saveFile, state);
        }
        #endregion

        #region PrivateMethods
        private static JToken GetStateEntityToken(JObject fullState, SaveableEntity saveableEntity)
        {
            return fullState.TryGetValue(saveableEntity.GetUniqueIdentifier(), out JToken value) ? value : null;
        }

        private static JObject LoadFile(string saveFile)
        {
            string path = GetPathFromSaveFile(saveFile);
            if (!File.Exists(path))
            {
                LDMLog.Info(LDMLogCategory.Saving, $"No save file '{saveFile}' found. Using an empty state.");
                return new JObject();
            }
            if (!TryReadState(File.ReadAllText(path), out JObject state, out string failedStage))
            {
                LDMLog.Warning(LDMLogCategory.Saving, $"Save file '{saveFile}' is unreadable ({failedStage}). Using an empty state.");
                return new JObject();
            }
            
            return state;
        }

        private static bool TryReadState(string fileText, out JObject state, out string failedStage)
        {
            state = null;
            failedStage = "not a save file";
            if (!JTokenExtensions.TryParse(fileText, out JObject saveSuperToken) || !saveSuperToken.TryToObject(out SaveSuper saveSuper)) { return false; }

            string payload = saveSuper.payload;
            if (saveSuper.encryptionEnabled)
            {
                failedStage = "can't decrypt";
                if (!SymmetricEncryptor.TryDecryptToString(payload, out payload)) { return false; }
            }

            failedStage = "save data isn't a JSON object";
            return JTokenExtensions.TryParse(payload, out state);
        }

        private static void SaveFile(string saveFile, JObject state)
        {
            // Atomic:  write a temp file, then swap it in ~ a crash mid-write can't leave a truncated save (a stale temp file is overwritten next time)
            string path = GetPathFromSaveFile(saveFile);
            string tempPath = path + _tempFileExtension;
            LDMLog.Info(LDMLogCategory.Saving, $"Writing save file '{saveFile}' (path: '{path}').");
            
            using (StreamWriter textWriter = File.CreateText(tempPath))
            {
                // Note - When using standard SerializeObject() methods, default setting for JsonSerializationSettings is:  InvariantCulture
                // See:  https://www.newtonsoft.com/json/help/html/P_Newtonsoft_Json_JsonSerializerSettings_Culture.htm
                
                string payload = JsonConvert.SerializeObject(state, Formatting.None);
                if (_encryptionEnabled)
                {
                    payload = SymmetricEncryptor.EncryptString(payload);
                }
                JToken saveSuper = JToken.FromObject(new SaveSuper(_encryptionEnabled, payload));
                using (JsonTextWriter writer = new JsonTextWriter(textWriter))
                {
                    writer.Formatting = Formatting.Indented;
                    saveSuper.WriteTo(writer);
                }
            }

            if (File.Exists(path)) { File.Replace(tempPath, path, null); }
            else { File.Move(tempPath, path); }
        }

        private static void CaptureState(JObject state, string sceneKey, bool onlyCorePlayerState = false)
        {
            foreach (SaveableEntity saveable in GetValidSaveableEntities())
            {
                if (!state.TryGetValue(saveable.GetUniqueIdentifier(), out JToken existingTokenState)) { existingTokenState = new JObject(); }
                if (!saveable.TryCaptureState(existingTokenState, out JToken updatedTokenState, onlyCorePlayerState)) { continue; }
                state[saveable.GetUniqueIdentifier()] = updatedTokenState;
            }

            if (!onlyCorePlayerState && !string.IsNullOrWhiteSpace(sceneKey)) { state[_saveLastScene] = sceneKey; } // Blank keeps the existing last scene
        }

        private static void CaptureIndividualState(JObject state, SaveableEntity saveable)
        {
            if (saveable == null) { return; }
            if (saveable.IsSaveRestricted()) { return; }
            
            if (!state.TryGetValue(saveable.GetUniqueIdentifier(), out JToken existingTokenState)) { existingTokenState = new JObject(); }
            if (!saveable.TryCaptureState(existingTokenState, out JToken updatedTokenState)) { return; }
            state[saveable.GetUniqueIdentifier()] = updatedTokenState;
        }

        private static void RestoreState(JObject state)
        {
            if (state == null) { return; }
            
            // First Pass -- Object instantiation
            List<SaveableEntity> saveableEntities = GetValidSaveableEntities();
            foreach (SaveableEntity saveable in saveableEntities)
            {
                string id = saveable.GetUniqueIdentifier();
                if (state.TryGetValue(id, out JToken value))
                {
                    saveable.RestoreState(value, LoadPriority.ObjectInstantiation);
                }
            }

            // Second Pass -- Property loading
            saveableEntities = GetValidSaveableEntities();
            foreach (SaveableEntity saveable in saveableEntities)
            {
                string id = saveable.GetUniqueIdentifier();
                if (state.TryGetValue(id, out JToken value))
                {
                    saveable.RestoreState(value, LoadPriority.ObjectProperty);
                }
            }
            
            // Finishing Touches -- Dependent on property loading
            foreach (SaveableEntity saveable in saveableEntities)
            {
                saveable.ApplyFinishingTouches();
            }
        }
        #endregion
    }
}
