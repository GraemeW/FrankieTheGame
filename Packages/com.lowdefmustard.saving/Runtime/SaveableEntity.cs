using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using LowDefMustard.Core;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace LowDefMustard.Saving
{
    [ExecuteAlways]
    public class SaveableEntity : MonoBehaviour
    {
        // Tunables
        [SerializeField] private string uniqueIdentifier = "";
        [NoAutoStaticsCleanup] private static readonly Dictionary<string, SaveableEntity> _globalLookupForEditorDebug = new();
        
        // State
        private bool forcePreventSave = false;
        
        // Editor Field References
        internal const string uniqueIdentifierField = nameof(uniqueIdentifier);
        
        #region PublicPropertyMethods
        public string GetUniqueIdentifier()
        {
            if (string.IsNullOrWhiteSpace(uniqueIdentifier)) { uniqueIdentifier = Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture); }
            return uniqueIdentifier;
        }
        public void ForcePreventSave() => forcePreventSave = true;
        public bool IsSaveRestricted() => forcePreventSave;
        
        public List<ISaveableBase> GetSaveableComponents() => GetComponents<ISaveableBase>().ToList();
        
        public static bool TryGetStateDictionary(JToken state, out JObject stateDictionary)
        {
            stateDictionary = null;
            if (state == null) { return false; }

            if (state is not JObject stateObject) { LDMLog.Warning(LDMLogCategory.Saving, "Save data for an entity is malformed (expected a JSON object). Skipping its restore."); return false; }
            stateDictionary = (JObject)stateObject.DeepClone();
            return true;
        }
        #endregion
        
        #region CaptureRestoreMethods
        public bool TryCaptureState(JToken existingTokenState, out JToken updatedTokenState, bool onlyCorePlayerState = false)
        {
            updatedTokenState = existingTokenState ?? new JObject();
            if (IsSaveRestricted()) { return false; }
            
            foreach (ISaveableBase saveable in GetComponents<ISaveableBase>())
            {
                // Core Player State captures, e.g. for GameOver saves (skip saving position, etc.)
                if (onlyCorePlayerState && !saveable.IsCorePlayerState()) { continue; }

                SaveState saveState = saveable.CaptureState();
                if (saveState == null) { continue; }
                updatedTokenState[GetStateKey(saveable)] = JToken.FromObject(saveState);
            }

            return !updatedTokenState.IsNullOrEmpty();
        }

        public void RestoreState(JToken state, LoadPriority loadPriority)
        {
            if (!TryGetStateDictionary(state, out JObject stateDictionary)) { return; }

            foreach ((ISaveableBase saveable, SaveState saveState) in MatchSaveableToState(GetComponents<ISaveableBase>(), stateDictionary))
            {
                if (saveState.GetLoadPriority() == loadPriority)
                {
                    saveable.RestoreState(saveState);
                }
            }
        }

        public void ApplyFinishingTouches()
        {
            foreach (ISaveableBase saveable in GetComponents<ISaveableBase>())
            {
                saveable.ApplyFinishingTouches();
            }
        }
        #endregion

        #region PrivateInternalMethods
        internal static string GetStateKey(ISaveableBase saveable) => GetStateKey(saveable.GetType());
        internal static string GetStateKey(Type saveableType) => saveableType.ToString(); // Type ToString does not require CultureInvariant

        private static IEnumerable<(ISaveableBase, SaveState)> MatchSaveableToState(IEnumerable<ISaveableBase> saveableEntries, JObject stateDictionary)
        {
            foreach (ISaveableBase saveable in saveableEntries)
            {
                string typeString = GetStateKey(saveable);
                if (!stateDictionary.ContainsKey(typeString)) { continue; }
                if (!stateDictionary[typeString].TryToObject(out SaveState saveState)) { LDMLog.Warning(LDMLogCategory.Saving, $"Save data for '{typeString}' is malformed. Skipping its restore."); continue; }

                yield return (saveable, saveState);
            }
        }
        
        public static JObject ManualCaptureSaveState(JObject stateDictionary, string typeString, SaveState updatedSaveState)
        {
            JObject updatedStateDictionary = stateDictionary ?? new JObject();
            updatedStateDictionary[typeString] = JToken.FromObject(updatedSaveState);
            return updatedStateDictionary;
        }
        #endregion
        
        #region EditorMethods
#if UNITY_EDITOR
        private void Update()
        {
            if (Application.IsPlaying(gameObject)) { return; }
            if (string.IsNullOrEmpty(gameObject.scene.path)) { return; }
            if (StageUtility.GetStage(gameObject) != StageUtility.GetMainStage()) { return; }

            var serializedObject = new SerializedObject(this);
            SerializedProperty property = serializedObject.FindProperty(uniqueIdentifierField);

            if (string.IsNullOrWhiteSpace(uniqueIdentifier) || !IsUnique(property.stringValue))
            {
                if (!IsUnique(property.stringValue)) { LDMLog.Warning(LDMLogCategory.Saving, $"Saveable entity '{gameObject.name}' has a duplicate GUID ('{uniqueIdentifier}'). Generating a new one.", gameObject); }
                property.stringValue = Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture);
                serializedObject.ApplyModifiedProperties();
            }

            _globalLookupForEditorDebug[property.stringValue] = this;
        }
        
        private bool IsUnique(string candidate)
        {
            if (!_globalLookupForEditorDebug.TryGetValue(candidate, out SaveableEntity value)) { return true; }
            if (value == this) { return true; }
            if (_globalLookupForEditorDebug[candidate] == null || _globalLookupForEditorDebug[candidate].GetUniqueIdentifier() != candidate)
            {
                _globalLookupForEditorDebug.Remove(candidate);
                return true;
            }
            return false;
        }
#endif
        #endregion
    }
}
