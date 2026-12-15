using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Random = UnityEngine.Random;
using LowDefMustard.GameStateModifiers;
using LowDefMustard.Utils;

namespace Frankie.Inventory
{
    [ExecuteInEditMode]
    public class LootDispenser : MonoBehaviour, IGameStateModifierHandler
    {
        // Tunables
        [Header("Item Loot")]
        [SerializeField][Range(0, 10)][Tooltip("Loot table rolls ~ roll landing on empty drops nothing")] private int minLootRolls = 0;
        [SerializeField][Range(0, 10)][Tooltip("Loot table rolls ~ roll landing on empty drops nothing")] private int maxLootRolls = 1;
        [SerializeField] private List<LootEntry> lootEntries = new();
        [Header("Cash Loot")]
        [SerializeField][Min(0)] private int minCash = 0;
        [SerializeField][Min(0)] private int maxCash = 10;

        // Editor Field References
        internal const string minLootRollsField = nameof(minLootRolls);
        internal const string maxLootRollsField = nameof(maxLootRolls);
        internal const string lootEntriesField = nameof(lootEntries);

        // GameState Modifier Properties
        [SerializeField][HideInInspector] private string backingHandlerGUID;
        public string handlerGUID { get => backingHandlerGUID; set => backingHandlerGUID = value; }
        [SerializeField][HideInInspector] private int backingListHashCheck;
        public int modifierListHashCheck { get => backingListHashCheck; set => backingListHashCheck = value; }
        [SerializeField][HideInInspector] private bool backingHasGameStateModifiers;
        public bool hasGameStateModifiers { get => backingHasGameStateModifiers; set => backingHasGameStateModifiers = value; }
        [SerializeField] [HideInInspector] private List<string> backingGameStateModifierGUIDs;
        public List<string> gameStateModifierGUIDs { get => backingGameStateModifierGUIDs; set => backingGameStateModifierGUIDs = value ?? new List<string>(); } 
        
        // Static
        private const int _absoluteMaxLoot = 10;

        #region UnityMethods

        private void OnDestroy()
        {
            IGameStateModifierHandler.TriggerOnDestroy(this);
        }
        
        private void OnDrawGizmos()
        {
            IGameStateModifierHandler.TriggerOnGizmos(this);
        }
        #endregion
        
        #region PublicMethods
        public bool HasLootReward() => lootEntries.Count > 0 || maxCash > 0;

        public IEnumerable<InventoryItem> GetItemReward(ProbabilityBalancer<string> lootBalancer = null)
        {
            if (lootEntries.Count == 0) { yield break; }

            // Edge case protection
            int minimum = Mathf.Max(0, minLootRolls);
            int maximum = Mathf.Max(minimum, maxLootRolls);
            maximum = Mathf.Min(maximum, _absoluteMaxLoot); // Things get really tedious if we go too high

            int numberOfItems = Random.Range(minimum, maximum + 1); // +1 offset since random exclusive w/ ints

            for (int i = 0; i < numberOfItems; i++)
            {
                if (!TryRollItem(lootBalancer, out InventoryItem inventoryItem)) { continue; }
                yield return inventoryItem;
            }
        }

        public int GetCashReward()
        {
            // Edge case protection
            int minimum = Mathf.Max(0, minCash);
            int maximum = Mathf.Max(minimum, maxCash);
            return maximum == 0 ? 0 : Random.Range(minimum, maximum + 1); // +1 offset since random exclusive w/ ints
        }
        #endregion
        
        #region PrivateMethods
        private bool TryRollItem(ProbabilityBalancer<string> lootBalancer, out InventoryItem inventoryItem)
        {
            if (lootBalancer == null) { return lootEntries.TryGetRandom(out inventoryItem); }
            
            inventoryItem = null;
            
            IEnumerable<IObjectProbabilityPair<string>> pairs = lootEntries.Where(lootEntry => lootEntry != null).Select(lootEntry => 
                new ObjectProbabilityPair<string>(
                    lootEntry.inventoryItem != null && !string.IsNullOrEmpty(lootEntry.inventoryItem.GetGUID()) ? lootEntry.inventoryItem.GetGUID() : null, 
                    lootEntry.probabilityWeight)
            );
            if (!lootBalancer.TryRollAndCommit(pairs, out string itemGUID)) { return false; }

            inventoryItem = lootEntries.First(lootEntry => lootEntry?.inventoryItem != null && lootEntry.inventoryItem.GetGUID() == itemGUID).inventoryItem;
            return true;
        }
        #endregion

        #region InterfaceMethods
        public IList<GameStateModifier> GetGameStateModifiers()
        {
            List<GameStateModifier> gameStateModifiers = new();
            foreach (LootEntry lootEntry in lootEntries)
            {
                if (lootEntry.inventoryItem == null) { continue; }
                
                var keyItem = lootEntry.inventoryItem as KeyItem;
                if (keyItem == null) { continue; }
                
                gameStateModifiers.Add(keyItem);
            }
            return gameStateModifiers;
        }
        #endregion
    }
}
