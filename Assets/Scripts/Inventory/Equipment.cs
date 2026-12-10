using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using LowDefMustard.Saving;
using Frankie.Stats;

namespace Frankie.Inventory
{
    [RequireComponent(typeof(Knapsack))]
    [RequireComponent(typeof(WearablesLink))]
    public class Equipment : MonoBehaviour, ISaveable<Dictionary<EquipLocation, EquipableItemBase>>, IModifierProvider
    {
        // State
        private readonly Dictionary<EquipLocation, EquipableItemBase> equippedItems = new();

        // Cached References
        private Knapsack knapsack;
        private WearablesLink wearablesLink;

        // Events
        public event Action<bool> equipmentUpdated; // isEquipChange(bool) : true = explicit equip / unequip; false = reconcile

        // Static
        public static IEnumerable<StatComparison> GetStatComparisons(BaseStats baseStats, Equipment equipment, EquipableItemBase equipableItem, EquipLocation equipLocation)
        {
            Dictionary<Stat, float> activeStatSheetWithModifiers = baseStats.GetActiveStatSheet();
            Dictionary<Stat, float> statDeltas = equipment.CompareEquipableItem(equipLocation, equipableItem);
            
            foreach (KeyValuePair<Stat, float> statEntry in activeStatSheetWithModifiers)
            {
                Stat stat = statEntry.Key;
                if (BaseStats.GetNonModifyingStats().Contains(stat)) { continue; }

                float oldValue = baseStats.GetStat(stat); // Pull from actual stat, since active stat sheet does not contain modifiers
                float newValue = oldValue;
                if (statDeltas.TryGetValue(stat, out var delta)) { newValue += delta; }
                yield return new StatComparison(stat, oldValue, newValue);
            }
        }

        #region UnityMethods
        private void Awake()
        {
            knapsack = GetComponent<Knapsack>();
            wearablesLink = GetComponent<WearablesLink>();
        }

        private void Start()
        {
            ReconcileEquipment(true);
        }
        #endregion

        #region CheckEquipment
        public bool HasItemInSlot(EquipLocation equipLocation) => equippedItems.ContainsKey(equipLocation);
        public EquipableItemBase GetItemInSlot(EquipLocation equipLocation) => equippedItems.GetValueOrDefault(equipLocation);
        public IEnumerable<EquipLocation> GetAllPopulatedSlots() => equippedItems.Keys;

        public Dictionary<Stat, float> CompareEquipableItem(EquipLocation equipLocation, EquipableItemBase equipableItem)
        {
            var comparisonStatSheet = new Dictionary<Stat, float>();

            foreach (Stat stat in Enum.GetValues(typeof(Stat)))
            {
                if (BaseStats.GetNonModifyingStats().Contains(stat)) { continue; }

                comparisonStatSheet[stat] = 0f;
            }

            if (equippedItems.TryGetValue(equipLocation, out EquipableItemBase currentlyEquippedItem))
            {
                foreach (BaseStatModifier baseStatModifier in currentlyEquippedItem.GetBaseStatModifiers())
                {
                    comparisonStatSheet[baseStatModifier.stat] -= (baseStatModifier.minValue + baseStatModifier.maxValue) / 2;
                }
            }

            foreach (BaseStatModifier baseStatModifier in equipableItem.GetBaseStatModifiers())
            {
                comparisonStatSheet[baseStatModifier.stat] += (baseStatModifier.minValue + baseStatModifier.maxValue) / 2;
            }
            return comparisonStatSheet;
        }
        #endregion

        #region ModifyEquipment
        public bool AddEquipment(EquipableItemBase equipableItem, bool announceUpdate)
        {
            if (knapsack == null || !knapsack.HasItem(equipableItem)) { return false; }
            if (!equipableItem.CanUseItem(this)) { return false; }
            EquipLocation equipLocation = equipableItem.GetEquipLocation();

            // Swap
            if (HasItemInSlot(equipLocation))
            {
                RemoveEquipment(equipLocation, false);
            }
            // Add
            equippedItems[equipLocation] = equipableItem;
            if (equipableItem is WearableItem wearableItem) { wearablesLink.SpawnWearable(wearableItem); }

            if (announceUpdate) { equipmentUpdated?.Invoke(true); }
            return true;
        }

        public void RemoveEquipment(EquipLocation equipLocation, bool announceUpdate)
        {
            if (equippedItems[equipLocation] is WearableItem wearableItem) { wearablesLink.RemoveWearable(wearableItem); }
            equippedItems.Remove(equipLocation);
            if (announceUpdate) { equipmentUpdated?.Invoke(true); }
        }

        public void ReconcileEquipment(bool announceUpdate)
        {
            foreach (EquipLocation equipLocation in Enum.GetValues(typeof(EquipLocation)))
            {
                if (equipLocation == EquipLocation.None) { continue; }
                if (!equippedItems.TryGetValue(equipLocation, out EquipableItemBase equipableItem)) { continue; }
                if (!knapsack.HasItem(equipableItem) || !equipableItem.CanUseItem(this))
                {
                    RemoveEquipment(equipLocation, false);
                }
            }
            if (announceUpdate) { equipmentUpdated?.Invoke(false); }
        }
        #endregion

        #region ModifierInterface
        public IEnumerable<float> GetAdditiveModifiers(Stat stat)
        {
            return GetAllPopulatedSlots().Select(GetItemInSlot).Where(item => (IModifierProvider)item != null).SelectMany(item => ((IModifierProvider)item).GetAdditiveModifiers(stat));
        }
        #endregion

        #region SaveInterface
        public LoadPriority GetLoadPriority() => LoadPriority.ObjectProperty;
        public SaveState CaptureState() => PackSaveData(GetLoadPriority(), equippedItems);

        public void RestoreState(SaveState saveState)
        {
            if (wearablesLink == null) { wearablesLink = GetComponent<WearablesLink>(); }
            
            equippedItems.Clear();
            foreach (KeyValuePair<EquipLocation, EquipableItemBase> pair in UnpackSaveData(saveState))
            {
                equippedItems[pair.Key] = pair.Value;
                if (pair.Value is WearableItem wearableItem) { wearablesLink.SpawnWearable(wearableItem); }
            }
        }

        public SaveState ManualGetStateFromData(Dictionary<EquipLocation, EquipableItemBase> data)
        {
            Dictionary<EquipLocation, EquipableItemBase> filteredSaveData = data.Where(pair => pair.Value != null).ToDictionary(pair => pair.Key, pair => pair.Value);
            return PackSaveData(GetLoadPriority(), filteredSaveData);
        }

        public bool TryManualGetDataFromState(SaveState saveState, out Dictionary<EquipLocation, EquipableItemBase> dataSet)
        {
            dataSet = new Dictionary<EquipLocation, EquipableItemBase>();
            
            // Default Pass Back
            foreach (EquipLocation equipLocation in Enum.GetValues(typeof(EquipLocation)))
            {
                if (equipLocation == EquipLocation.None) { continue; }
                dataSet[equipLocation] = null;
            }
            if (saveState == null) { return true; }
            
            // Save Found Pass Back
            foreach (KeyValuePair<EquipLocation, EquipableItemBase> pair in UnpackSaveData(saveState))
            {
                dataSet[pair.Key] = pair.Value;
            }
            return true;
        }
        
        private static SaveState PackSaveData(LoadPriority loadPriority, Dictionary<EquipLocation, EquipableItemBase> saveData)
        {
            var equippedItemsForSerialization = new Dictionary<EquipLocation, string>();
            foreach (KeyValuePair<EquipLocation, EquipableItemBase> pair in saveData)
            {
                equippedItemsForSerialization[pair.Key] = pair.Value.GetGUID();
            }
            return new SaveState(loadPriority, equippedItemsForSerialization);
        }

        private static Dictionary<EquipLocation, EquipableItemBase> UnpackSaveData(SaveState saveState)
        {
            Dictionary<EquipLocation, EquipableItemBase> saveData = new Dictionary<EquipLocation, EquipableItemBase>();
            if (saveState == null || !saveState.TryGetState(out Dictionary<EquipLocation, string> equippedItemsForSerialization)) { return saveData; }

            foreach (KeyValuePair<EquipLocation, string> pair in equippedItemsForSerialization)
            {
                var equipableItem = InventoryItem.GetFromID(pair.Value) as EquipableItemBase;
                if (equipableItem != null)
                {
                    saveData[pair.Key] = equipableItem;
                }
            }
            return saveData;
        }
        #endregion
    }
}
