using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;
using LowDefMustard.Core;

namespace LowDefMustard.Saving.Editor
{
    public class SaveableEntityCardData
    {
        // Cached References
        private readonly SaveableEntity saveableEntity;
        private readonly JObject cachedFullSaveState;
        private readonly HashSet<string> saveableEntityGUIDs;
        private readonly Action repaintCallback;
        
        // State
        private readonly string entityName;
        private readonly Func<string> getCurrentSaveName;
        public string entityID { get; private set; }
        private JObject saveableEntityStateDict;        
        private readonly Dictionary<string, SaveableSubCardData> subCards = new();
        
        // UI State
        private Box cardView;
        private Action cachedSelectCallback;
        private bool isGameObjectSelected = false;
        private bool isSaveStateSynced = true;
        private bool shouldRepaintOnNextSave = false;
        private bool isChildCard = false;
        
        // Const Tunables
        private const float _smallButtonWidth = 100f;
        private const float _standardButtonWidth = 175f;
        private const float _largeButtonWidth = 250f;
        [NoAutoStaticsCleanup] private static readonly Color _selectEntityButtonColor = Color.cornflowerBlue;
        [NoAutoStaticsCleanup] private static readonly Color _saveEntityButtonColor = Color.chocolate;
        [NoAutoStaticsCleanup] private static readonly Color _childSaveEntityButtonColor = Color.darkGoldenRod;
        [NoAutoStaticsCleanup] private static readonly Color _gameObjectSelectedColor = Color.steelBlue / 1.5f;
        [NoAutoStaticsCleanup] private static readonly Color _desyncColor = Color.paleVioletRed / 1.5f;

        #region StaticRegistration
        [NoAutoStaticsCleanup] private static readonly PriorityRegistry<SaveableEntity> _entitySortRegistry = new();
        public static void RegisterEntityCardPriority(Func<SaveableEntity, bool> match, int priority) => _entitySortRegistry.Register(match, priority);
        public static void UnregisterEntityCardPriority(Func<SaveableEntity, bool> match) => _entitySortRegistry.Unregister(match);
        public static int GetEntitySortPriority(SaveableEntity saveableEntity) => _entitySortRegistry.GetPriority(saveableEntity);
        #endregion
        
        public SaveableEntityCardData(SaveableEntity saveableEntity, JObject cachedFullSaveState, HashSet<string> saveableEntityGUIDs, Action repaintCallback, Func<string> getCurrentSaveName)
        {
            // Cached References
            this.saveableEntity = saveableEntity;
            this.cachedFullSaveState = cachedFullSaveState;
            this.saveableEntityGUIDs = saveableEntityGUIDs;
            this.repaintCallback = repaintCallback;
            this.getCurrentSaveName = getCurrentSaveName;
            
            if (saveableEntity == null) { return; }
            saveableEntityStateDict = new JObject();
            if (cachedFullSaveState.TryGetValue(saveableEntity.GetUniqueIdentifier(), out JToken saveableEntityState))
            {
                SaveableEntity.TryGetStateDictionary(saveableEntityState, out saveableEntityStateDict);
            }
            
            entityName = saveableEntity.gameObject.name;
            entityID = saveableEntity.GetUniqueIdentifier();
            if (saveableEntity.transform.parent != null) { entityName = $"{saveableEntity.transform.parent.gameObject.name}/{entityName}"; }

            List<ISaveableBase> saveables = saveableEntity.GetSaveableComponents().OrderBy(SaveableSubCardData.GetEntitySortPriority).ThenBy(saveable => saveable.GetType().Name).ToList();
            foreach (ISaveableBase saveable in saveables)
            {
                string typeString = saveable.GetType().ToString(); // Type ToString does not require CultureInvariant
                SaveState saveState = null;
                if (saveableEntityStateDict.ContainsKey(typeString)) { saveState = saveableEntityStateDict[typeString]?.ToObject<SaveState>(); }
                subCards[typeString] = SaveableSubCardData.CreateTypeSpecificSubCard(saveable, saveState);
            }
            
            Selection.selectionChanged -= OnEntitySelected;
            Selection.selectionChanged += OnEntitySelected;
            this.saveableEntityGUIDs.Add(entityID);
        }
        
        #region FactoryMethods
        public SaveableEntityCardData BuildFromCharacterPrefabWithCache(GameObject characterPrefab)
        {
            return BuildFromCharacterPrefab(characterPrefab, cachedFullSaveState, saveableEntityGUIDs, repaintCallback, getCurrentSaveName);
        }
        
        private static SaveableEntityCardData BuildFromCharacterPrefab(GameObject characterPrefab, JObject cachedFullSaveState, HashSet<string> saveableEntityGUIDs, Action repaintCallback, Func<string> getCurrentSaveName)
        {
            if (characterPrefab == null) { return null; }
            var characterSaveableEntity = characterPrefab.GetComponent<SaveableEntity>();
            if (characterSaveableEntity == null || saveableEntityGUIDs.Contains(characterSaveableEntity.GetUniqueIdentifier())) { return null; }
            
            var characterSaveableEntityCardData = new SaveableEntityCardData(characterSaveableEntity, cachedFullSaveState, saveableEntityGUIDs, repaintCallback, getCurrentSaveName);
            characterSaveableEntityCardData.SelfReferenceInSubCards();
            characterSaveableEntityCardData.isChildCard = true;
            return characterSaveableEntityCardData;
        }
        #endregion

        #region Getters
        public bool TryGetSaveableSubCardData<T>(out T matchTypeSubCardData)
        {
            matchTypeSubCardData = default;
            foreach (SaveableSubCardData subCardData in subCards.Values)
            {
                if (subCardData is not T matchedType) { continue; }
                matchTypeSubCardData = matchedType;
                return true;
            }
            return false;
        }

        private bool HasPlayerMoverWithAlteredPosition()
        {
            return subCards.Values.Any(subCardData => subCardData.IsPlayerMoverSubCard() && !subCardData.IsSaveStateSynced());
        }
        #endregion
        
        #region SettersUtility
        public void SelfReferenceInSubCards()
        {
            // Call separately because doing so in construction is unsafe
            foreach (SaveableSubCardData subCardData in subCards.Values)
            {
                subCardData.SetSaveableEntityCardData(this);
            }
        }
        
        public void SetSelectCallback(Action selectCallback) => cachedSelectCallback = selectCallback;
        public void SetShouldRepaint() => shouldRepaintOnNextSave = true;

        public void ResetSaveableSyncFlag()
        {
            foreach (SaveableSubCardData subCardData in subCards.Values)
            {
                subCardData.ResetSyncFlag();
                subCardData.Redraw();
            }
        }

        public bool RemoveFromGUIDs(string saveableEntityID) => saveableEntityGUIDs.Remove(saveableEntityID);
        
        private void SelectAndFocusGameObject()
        {
            if (saveableEntity == null) { return; }
            
            Selection.activeGameObject = saveableEntity.gameObject;
            if (SceneView.lastActiveSceneView != null) { SceneView.lastActiveSceneView.FrameSelected(); }
        }
        #endregion
        
        #region Saving
        public void SaveSaveableEntity(bool saveCachedStateToFile, Action playerPositionChangeCallback = null)
        {
            if (cachedFullSaveState == null) { return; }
            
            JObject stateToAdd = saveableEntityStateDict;
            string uniqueIdentifier = entityID;
            if (stateToAdd == null || string.IsNullOrWhiteSpace(uniqueIdentifier)) { return; }

            bool hasPlayerMoved = HasPlayerMoverWithAlteredPosition();
            UpdateSaveableEntityCardData();
            SavingSystem.ManualAddOverWriteToState(cachedFullSaveState, stateToAdd, uniqueIdentifier);
            if (saveCachedStateToFile && getCurrentSaveName != null)
            {
                ResetSaveableSyncFlag();
                SavingSystem.ManualSave(getCurrentSaveName.Invoke(), cachedFullSaveState);
            }
            
            if (hasPlayerMoved) { playerPositionChangeCallback?.Invoke(); }
            if (saveCachedStateToFile && shouldRepaintOnNextSave)
            {
                repaintCallback?.Invoke();
                shouldRepaintOnNextSave = false;
            }
        }
        
        private void UpdateSaveableEntityCardData()
        {
            saveableEntityStateDict ??= new JObject();
            LDMLog.Info(LDMLogCategory.Saving, $"Updating {saveableEntityStateDict.Count} saveable entries for entity '{entityName}'.");
            foreach (KeyValuePair<string, SaveableSubCardData> typeDataPair in subCards)
            {
                if (string.IsNullOrWhiteSpace(typeDataPair.Key)) { continue; }
                SaveState saveState = typeDataPair.Value.saveState;
                if (saveState == null) { continue; }
                
                saveableEntityStateDict = SaveableEntity.ManualCaptureSaveState(saveableEntityStateDict, typeDataPair.Key, saveState);
            }
        }
        #endregion
        
        #region DrawUIMethods
        public Box DrawSaveableEntityCard(Action saveCallback)
        {
            if (cardView != null)
            {
                cardView.Clear();
                cardView = null;
            }
            cardView = new Box { style = { marginBottom = 4 } };
            
            var entitySubHeader = new Box();
            
            var gameObjectRow = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.SpaceBetween } };
            entitySubHeader.Add(gameObjectRow);
            
            gameObjectRow.Add(new Label($"GameObject:  {entityName}"));
            
            var focusGameObjectButton = new Button { text = "Select Entity", style = { width = _smallButtonWidth, backgroundColor = _selectEntityButtonColor, color = Color.white } };
            focusGameObjectButton.RegisterCallback<ClickEvent>(_ => SelectAndFocusGameObject());
            gameObjectRow.Add(focusGameObjectButton);
            
            entitySubHeader.Add(new Label($"ID:  {entityID}"));
            cardView.Add(entitySubHeader);
            
            var saveEntityButton = new Button { text = "Save Entity", style = { width = _standardButtonWidth, backgroundColor = isChildCard ? _childSaveEntityButtonColor : _saveEntityButtonColor, color = Color.white } };
            entitySubHeader.Add(saveEntityButton);

            foreach (KeyValuePair<string, SaveableSubCardData> keyValuePair in subCards)
            {
                Box subCard = DrawISaveableSubCard(keyValuePair.Key, keyValuePair.Value);
                cardView.Add(subCard);
            }
            
            saveEntityButton.RegisterCallback<ClickEvent>(_ => saveCallback?.Invoke());
            isGameObjectSelected = saveableEntity != null && Selection.activeGameObject == saveableEntity.gameObject;
            UpdateSelectedColor();
            
            return cardView;
        }
        
        private Box DrawISaveableSubCard(string typeString, SaveableSubCardData saveableSubCardData)
        {
            var subCardView = new Box { style = { marginTop = 2, marginLeft = 8 } };
            subCardView.Add(new Label($"Component:  {typeString}"));
            saveableSubCardData.DrawIntoSubCardView(subCardView);
            return subCardView;
        }
        
        private void OnEntitySelected()
        {
            if (saveableEntity == null || cardView == null) { return; }
            isGameObjectSelected = Selection.activeGameObject == saveableEntity.gameObject;
            UpdateSelectedColor();
            if (isGameObjectSelected) { cachedSelectCallback?.Invoke(); }
        }

        private void UpdateSelectedColor()
        {
            if (!isSaveStateSynced)
            {
                cardView.style.backgroundColor = _desyncColor;
                return;
            }
            cardView.style.backgroundColor = isGameObjectSelected ? _gameObjectSelectedColor : StyleKeyword.Null;
        }

        public void SetIsDataSynced(bool isSynced)
        {
            isSaveStateSynced = isSynced;
            UpdateSelectedColor();
        }
        #endregion
    }
}
