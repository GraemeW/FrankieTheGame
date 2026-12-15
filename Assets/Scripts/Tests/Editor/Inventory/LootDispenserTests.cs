using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using LowDefMustard.Utils;
using LowDefMustard.Utils.Tests;
using Frankie.Inventory;

namespace Frankie.Tests.Editor
{
    public class LootDispenserTests
    {
        // Tested:
        //  - GetItemReward w/o a balancer - plain random picks from the table
        //  - GetItemReward w/ a balancer - every item roll commits (credits track expected - actual picks), empty entries roll the "nothing" share
        //  - GetItemReward w/ a balancer - keyed by item GUID (copies of one item share credit), picked item comes from this table
        // Not Tested:
        //  - BattleRewards routing per enemy type (needs a won battle ~ LootBalancer keying covered in LootBalancerTests)

        // Const Tunables
        private const float _tolerance = 0.0001f;

        // State
        private readonly TestObjectTracker tracker = new();
        private Scene previewScene;
        private LootDispenser dispenser;
        private Random.State savedRandomState;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            savedRandomState = Random.state;
            previewScene = SceneTestUtility.CreatePreviewScene();
            dispenser = SceneTestUtility.CreateComponentInScene<LootDispenser>(previewScene, "LootDispenserTests_Dispenser");
            tracker.Track(dispenser.gameObject);
        }

        [TearDown]
        public void TearDown()
        {
            tracker.DestroyAll();
            SceneTestUtility.ClosePreviewScene(previewScene);
            Random.state = savedRandomState;
        }
        #endregion

        #region Tests
        [Test]
        public void GetItemReward_NoBalancer_PicksFromTable()
        {
            InventoryItem itemA = tracker.CreateItem<KeyItem>("LootDispenserTests_itemA", "itemA");
            InventoryItem itemB = tracker.CreateItem<KeyItem>("LootDispenserTests_itemB", "itemB");
            dispenser.SetLootTable(5, (itemA, 1), (itemB, 1));

            List<InventoryItem> rewards = dispenser.GetItemReward().ToList();

            Assert.AreEqual(5, rewards.Count, "No empty entries ~ every roll drops");
            Assert.IsTrue(rewards.All(item => item == itemA || item == itemB), "Every drop comes from the table");
        }

        [Test]
        public void GetItemReward_Balancer_CommitsEveryRoll()
        {
            InventoryItem itemA = tracker.CreateItem<KeyItem>("LootDispenserTests_itemA", "itemA");
            InventoryItem itemB = tracker.CreateItem<KeyItem>("LootDispenserTests_itemB", "itemB");
            dispenser.SetLootTable(3, (itemA, 1), (itemB, 1));
            var balancer = new ProbabilityBalancer<string>();

            List<InventoryItem> rewards = dispenser.GetItemReward(balancer).ToList();

            Assert.AreEqual(3, rewards.Count);
            int picksA = rewards.Count(item => item == itemA);
            Assert.AreEqual(1.5f - picksA, balancer.GetCredit("itemA"), _tolerance, "Credit = expected (3 x 1/2) - actual picks");
            Assert.AreEqual(1.5f - (3 - picksA), balancer.GetCredit("itemB"), _tolerance);
        }

        [Test]
        public void GetItemReward_Balancer_EmptyEntryRollsNothingShare()
        {
            InventoryItem itemA = tracker.CreateItem<KeyItem>("LootDispenserTests_itemA", "itemA");
            dispenser.SetLootTable(1, (itemA, 1), (null, 1));
            var balancer = new ProbabilityBalancer<string>();

            List<InventoryItem> rewards = dispenser.GetItemReward(balancer).ToList();

            bool droppedNothing = rewards.Count == 0;
            Assert.AreEqual(droppedNothing ? 0.5f : -0.5f, balancer.GetCredit("itemA"), _tolerance);
            Assert.AreEqual(droppedNothing ? -0.5f : 0.5f, balancer.GetCredit(null), _tolerance, "Nothing share");
        }

        [Test]
        public void GetItemReward_Balancer_KeyedByItemGUID()
        {
            // Two copies of one item (e.g. Addressables copies) share one credit, the drop is this table's own copy
            InventoryItem item = tracker.CreateItem<KeyItem>("LootDispenserTests_shared", "shared");
            InventoryItem itemCopy = tracker.CreateItem<KeyItem>("LootDispenserTests_shared", "shared");
            var balancer = new ProbabilityBalancer<string>();

            dispenser.SetLootTable(1, (item, 1), (itemCopy, 1));
            List<InventoryItem> rewards = dispenser.GetItemReward(balancer).ToList();

            Assert.AreEqual(1, rewards.Count);
            Assert.AreSame(item, rewards[0], "First matching entry's instance");
            Assert.AreEqual(0f, balancer.GetCredit("shared"), _tolerance, "Sole value in the draw ~ expected = actual");
        }
        #endregion
    }
}
