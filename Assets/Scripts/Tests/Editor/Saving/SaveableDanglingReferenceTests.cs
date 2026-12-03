using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using LowDefMustard.Saving;
using LowDefMustard.Utils.Tests;
using Frankie.Inventory;
using Frankie.Quests;

namespace Frankie.Tests.Editor
{
    public class SaveableDanglingReferenceTests
    {
        // Tested:
        //  - QuestList - a saved quest ID that isn't in the Quest cache is skipped with a Warning (no null-quest status kept)
        //  - Knapsack - a saved item ID that isn't in the InventoryItem cache leaves its slot empty with a Warning (no null-item slot)
        // Not Tested:
        //  - QuestStatus - unknown / missing completed objective IDs are dropped;  needs a quest in the Addressables Quest cache
        //  - Party / PartyAssist / InactiveParty - unknown character names already skip with a Warning (CharacterProperties.TryGetCharacterPropertiesFromName)
        //  - Equipment - unknown item IDs already skipped
        // Notes:
        //  - The IDs below are never real asset GUIDs, so the real caches (built on first lookup) miss them

        // Const
        private const string _unknownID = "SaveableDanglingReferenceTests_NoSuchID";

        // State
        private readonly TestObjectTracker tracker = new();

        #region Setup
        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = true; // Bare components' OnDestroy (editor localization cleanup) logs ~ unrelated
            tracker.DestroyAll();
        }
        #endregion

        #region Tests
        [Test]
        public void QuestList_UnknownQuestID_SkipsItWithWarning()
        {
            var questList = tracker.CreateGameObject("QuestList").AddComponent<QuestList>();
            var saveState = new SaveState(LoadPriority.ObjectProperty, new List<SerializableQuestStatus> { new(_unknownID) });
            LogAssert.Expect(LogType.Warning, new Regex($"Saved quest ID '{_unknownID}' isn't in the Quest cache"));

            Assert.IsTrue(questList.TryManualGetDataFromState(saveState, out List<QuestStatus> data));
            Assert.IsEmpty(data);
        }

        [Test]
        public void Knapsack_UnknownItemID_LeavesSlotEmptyWithWarning()
        {
            var knapsack = tracker.CreateGameObject("Knapsack").AddComponent<Knapsack>();
            var saveState = new SaveState(LoadPriority.ObjectProperty, new[] { new SaveableActiveItem { inventoryItemID = _unknownID, equipped = true } });
            LogAssert.Expect(LogType.Warning, new Regex($"Saved item ID '{_unknownID}' isn't in the InventoryItem cache"));

            Assert.IsTrue(knapsack.TryManualGetDataFromState(saveState, out ActiveInventoryItem[] data));
            Assert.IsTrue(data.All(slot => slot == null));
        }
        #endregion
    }
}
