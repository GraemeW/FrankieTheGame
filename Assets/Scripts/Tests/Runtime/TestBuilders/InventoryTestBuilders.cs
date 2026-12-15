#if UNITY_EDITOR
using System.Linq;
using LowDefMustard.Utils.Tests;
using Frankie.Inventory;

namespace Frankie.Tests
{
    internal static class InventoryTestBuilders
    {
        // Note:  Objects are owned by the tracker, so destroy via its DestroyAll in TearDown

        #region Items
        public static T CreateItem<T>(this TestObjectTracker tracker, string itemName, string guid = null) where T : InventoryItem
        {
            // In-memory items have no GUID until serialized ~ set one where a test keys on it (e.g. two copies of one item sharing a GUID)
            var item = tracker.Create<T>(itemName);
            if (guid != null) { SerializedFieldInjector.SetValue(item, InventoryItem.guidField, guid); }
            return item;
        }
        #endregion

        #region Loot
        public static void SetLootTable(this LootDispenser lootDispenser, int rolls, params (InventoryItem item, int probabilityWeight)[] entries)
        {
            SerializedFieldInjector.SetValue(lootDispenser, LootDispenser.minLootRollsField, rolls);
            SerializedFieldInjector.SetValue(lootDispenser, LootDispenser.maxLootRollsField, rolls);
            SerializedFieldInjector.SetValueArray(lootDispenser, LootDispenser.lootEntriesField, entries.Select(entry => new LootEntry(entry.item, entry.probabilityWeight)).ToArray());
        }
        #endregion
    }
}
#endif
