using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Core;
using LowDefMustard.Saving;
using LowDefMustard.Zones;
using Frankie.Core;
using Frankie.Zones;
using Frankie.Stats;

namespace Frankie.Saving
{
    public static partial class SaveFileManager
    {
        // Constants
        private const string _defaultSaveFile = "save";
        private const string _sessionFile = "session";
        
        // Static State
        [AutoStaticsCleanup] private static string _continuingSaveName;
        
        // Events
        [AutoStaticsCleanup] public static event Action gameListUpdated;

        #region Getters
        public static string GetSaveNameForIndex(int index) => string.Concat(_defaultSaveFile, "_", index.ToString(CultureInfo.InvariantCulture));
        public static string GetCurrentSaveName() => PlayerPrefsController.CurrentSaveKeyExists() ? PlayerPrefsController.GetCurrentSave() : null;
        public static bool HasSave(string matchSave) => ListSaves().Any(saveName => string.Equals(matchSave, saveName));
        public static bool HasContinuableSave() => SavingSystem.HasLastScene(GetCurrentSaveName());
        public static IEnumerable<string> ListSaves(bool includeSession = true) => includeSession ? SavingSystem.ListSaves() : SavingSystem.ListSaves().Where(saveName => saveName != _sessionFile).ToList();
        
        public static bool GetInfoFromSave(string saveName, out string characterName, out int level)
        {
            characterName = "Frankie";
            level = 0;
            if (PlayerPrefsController.CurrentSaveLeaderKeyExists(saveName)) { characterName = PlayerPrefsController.GetCurrentSaveLeader(saveName); }
            if (PlayerPrefsController.CurrentSaveLevelKeyExists(saveName)) { level = PlayerPrefsController.GetCurrentSaveLevel(saveName); }
            return true;
        }

        public static void LoadStartScene(Action onLoadFailed = null)
        {
            SceneLoader.LoadSceneByType(SceneType.Start, new SceneLoadRequest(null, 0f, onLoadFailed));
            Fader.FadeOutFromPeak();
        }
        #endregion
        
        #region Setters
        public static void SetCurrentSave(string saveName, bool announceGameListUpdate = true)
        {
            if (string.IsNullOrEmpty(saveName)) { return; }
            PlayerPrefsController.SetCurrentSave(saveName);
            PlayerPrefsController.AnnounceFrameColour(saveName);
            if (announceGameListUpdate) { gameListUpdated?.Invoke(); }
        }
        #endregion

        #region Loading
        public static IEnumerator PreloadCharactersForLoadedScene() => CharacterPrefabScenePreload.PreloadForLoadedScene(_continuingSaveName ?? _sessionFile);
        
        public static void NewGame(string saveName, Action onNewGameFailed = null)
        {
            if (!TryStartNewGame(saveName, onNewGameFailed)) { onNewGameFailed?.Invoke(); }
        }

        public static void LoadGame(string saveName, Action onLoadFailed = null)
        {
            if (!TryStartLoadGame(saveName, onLoadFailed)) { onLoadFailed?.Invoke(); }
        }

        public static void Continue(Action onContinueFailed = null)
        {
            if (!TryStartContinue(onContinueFailed)) { onContinueFailed?.Invoke(); }
        }
        #endregion
        
        #region Sessions
        public static void LoadSession() => SavingSystem.LoadWithinScene(_sessionFile);

        public static void SaveSession()
        {
            if (!SceneLoaderBase.TryGetCurrentSceneGuid(out string sceneGuid)) { return; }
            SavingSystem.Save(_sessionFile, sceneGuid);
        }
        
        public static void AppendToSession(SaveableEntity saveableEntity) => SavingSystem.Append(_sessionFile, saveableEntity);

        public static void RestorePropertiesFromSession(SaveableEntity saveableEntity)
        {
            if (saveableEntity == null) { return; }
            saveableEntity.RestoreState(SavingSystem.ManualGetStateEntityToken(_sessionFile, saveableEntity), LoadPriority.ObjectProperty);
        }
        #endregion

        #region Saving
        public static void SaveCorePlayerStateToSave()
        {
            string saveName = GetCurrentSaveName();
            if (string.IsNullOrEmpty(saveName)) { return; }
            
            UpdateSavePrefs(saveName);
            SavingSystem.CopyCorePlayerStateToSave(saveName);
        }

        public static void Save(bool announceGameListUpdate = true)
        {
            string saveName = GetCurrentSaveName();
            if (string.IsNullOrEmpty(saveName)) { return; }
            if (!SceneLoaderBase.TryGetCurrentSceneGuid(out string sceneGuid)) { return; }
            
            UpdateSavePrefs(saveName);
            SavingSystem.CopySessionToSave(_sessionFile, saveName, sceneGuid);
            LDMLog.Important(LDMLogCategory.Saving, $"Saved the game to '{saveName}'.");
            if (announceGameListUpdate) { gameListUpdated?.Invoke(); }
        }
        
        public static void CreateSave(string saveName, bool announceGameListUpdate = true) // Completely empty w/out state
        {
            if (string.IsNullOrWhiteSpace(saveName)) { return; }
            if (HasSave(saveName)) { LDMLog.Warning(LDMLogCategory.Saving, $"Save '{saveName}' already exists. Not overwriting it."); return; }
            
            SavingSystem.ManualSave(saveName, new JObject());
            LDMLog.Important(LDMLogCategory.Saving, $"Created the empty save '{saveName}'.");
            if (announceGameListUpdate) { gameListUpdated?.Invoke(); }
        }
        
        public static void CopySave(string newSave, bool announceGameListUpdate = true)
        {
            string saveName = GetCurrentSaveName();
            if (string.IsNullOrEmpty(saveName)) { return; }
            
            CopySave(saveName, newSave, announceGameListUpdate);
        }

        public static void CopySave(string existingSaveName, string newSaveName, bool announceGameListUpdate = true)
        {
            if (string.IsNullOrEmpty(existingSaveName)  || string.IsNullOrWhiteSpace(newSaveName)) { return; }
            if (!HasSave(existingSaveName)) { return; }
            
            SavingSystem.CopySaveToSave(existingSaveName, newSaveName);

            if (GetInfoFromSave(existingSaveName, out string characterName, out int level))
            {
                PlayerPrefsController.SetCurrentSaveLeader(characterName, newSaveName);
                PlayerPrefsController.SetCurrentSaveLevel(level, newSaveName);
            }
            if (announceGameListUpdate) { gameListUpdated?.Invoke(); }
        }
        #endregion

        #region Deleting
        public static void Delete(bool announceGameListUpdate = true)
        {
            string saveName = GetCurrentSaveName();
            if (string.IsNullOrEmpty(saveName)) { return; }
            
            SavingSystem.Delete(saveName);
            if (announceGameListUpdate) { gameListUpdated?.Invoke(); }
        }

        public static void Delete(string saveName, bool announceGameListUpdate = true)
        {
            SavingSystem.Delete(saveName);
            if (announceGameListUpdate) { gameListUpdated?.Invoke(); }
        }

        public static void DeleteSession()
        {
            SavingSystem.Delete(_sessionFile);
        }
        #endregion

        #region PrivateUtility
        private static void UpdateSavePrefs(string saveName)
        {
            Player player = Player.FindPlayer();
            if (player == null) return;
            
            var party = player.GetComponent<Party>();
            string characterName = party.GetPartyLeaderName();
            int level = party.TryGetPartyLeader(out BaseStats partyLeader) ? partyLeader.GetLevel() : 1;

            PlayerPrefsController.SetCurrentSaveLeader(characterName, saveName);
            PlayerPrefsController.SetCurrentSaveLevel(level, saveName);
        }

        private static bool IsLoadInProgress(string request)
        {
            if (!SceneLoaderBase.IsCurrentlyLoading()) { return false; }
            LDMLog.Info(LDMLogCategory.Saving, $"Already loading a scene. Ignoring the request to {request}.");
            return true;
        }

        private static bool TryStartNewGame(string saveName, Action onNewGameFailed)
        {
            if (IsLoadInProgress($"start a new game in '{saveName}'")) { return false; }
            DeleteSession();

            SetCurrentSave(saveName);
            SceneLoader.LoadSceneByType(SceneType.Naming, new SceneLoadRequest(null, 0f, onNewGameFailed));
            return true;
        }

        private static bool TryStartLoadGame(string saveName, Action onLoadFailed)
        {
            if (IsLoadInProgress($"load save '{saveName}'")) { return false; }
            SetCurrentSave(saveName);
            return TryStartContinue(onLoadFailed);
        }

        private static bool TryStartContinue(Action onContinueFailed)
        {
            string saveName = GetCurrentSaveName();
            if (string.IsNullOrEmpty(saveName)) { return false; }
            
            // Every check runs before the session is replaced
            if (IsLoadInProgress($"continue from save '{saveName}'")) { return false; }
            if (!SavingSystem.TryGetLastScene(saveName, out string sceneGuid)) { return false; }
            SceneLoaderBase sceneLoader = SceneLoaderBase.FindSceneLoader();
            if (sceneLoader == null) { LDMLog.Warning(LDMLogCategory.Saving, $"No scene loader found. Cannot continue from save '{saveName}'."); return false; }
            
            DeleteSession();
            SavingSystem.CopySaveToSession(saveName, _sessionFile, null);
            _continuingSaveName = saveName;
            Fader.HoldAtPeak(); // Covers the load until the restore complete
            if (sceneLoader.TryLoadScene(sceneGuid, isLoaded => RestoreLoadedSave(saveName, isLoaded, onContinueFailed))) { return true; }
            
            _continuingSaveName = null;
            Fader.FadeOutFromPeak();
            return false;
        }

        private static void RestoreLoadedSave(string saveName, bool isLoaded, Action onContinueFailed)
        {
            _continuingSaveName = null;
            if (isLoaded)
            {
                SavingSystem.LoadWithinScene(saveName);
                LDMLog.Important(LDMLogCategory.Saving, $"Loaded save '{saveName}'.");
            }
            else { LDMLog.Warning(LDMLogCategory.Saving, $"Save '{saveName}' didn't load its scene, so its state wasn't restored."); }
            Fader.FadeOutFromPeak(); // Always ~ releases Continue's hold
            if (!isLoaded) { onContinueFailed?.Invoke(); }
        }
        #endregion
    }
}
