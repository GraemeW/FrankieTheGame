#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using LowDefMustard.Utils.Tests;
using Frankie.Combat;
using Frankie.Combat.UI;
using Frankie.Inventory;

namespace Frankie.Tests
{
    public class EquipmentStateAlteredTests
    {
        // Tested:
        //  - Equipment -> CombatParticipant forward - an explicit equip / unequip (incl. knapsack remove / drop of an equipped item) announces EquipmentChanged
        //      - ++ a reconcile (Start, knapsack moves, party changes) announces EquipmentReconciled
        //  - CombatParticipant - HP / AP are clamped before announcing
        //  - CombatParticipantModel - refreshes its stats on either type
        // Not Tested:
        //  - CombatParticipantSoundEffects - PlayClip case per type, as with its other clips
        // Notes:
        //  - Play Mode required for Equipment.Start's reconcile

        // Const
        private const float _reviveHP = 10f;

        // State
        private readonly TestObjectTracker tracker = new();
        private readonly List<StateAlteredType> announcedTypes = new();
        private CombatParticipant combatParticipant;
        private Equipment equipment;
        private Knapsack knapsack;
        private EquipableItem item;

        #region Setup
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            GameObject characterObject = tracker.CreateGameObject("EquipmentStateAlteredTests_Character");
            characterObject.SetActive(false);
            combatParticipant = characterObject.AddComponent<CombatParticipant>(); // Pulls in BaseStats ~ no character properties, so 0 max HP / AP
            equipment = characterObject.AddComponent<Equipment>(); // Pulls in Knapsack + WearablesLink
            knapsack = characterObject.GetComponent<Knapsack>();
            combatParticipant.stateAltered += RecordStateAltered;
            characterObject.SetActive(true);
            yield return null; // Equipment.Start

            item = tracker.Create<EquipableItem>("EquipmentStateAlteredTests_Item");
            SerializedFieldInjector.SetValue(item, EquipableItem.equipLocationField, EquipLocation.Hands);
            Assert.IsTrue(knapsack.AddToFirstEmptySlot(item, false));
        }

        [TearDown]
        public void TearDown()
        {
            if (combatParticipant != null) { combatParticipant.stateAltered -= RecordStateAltered; }
            announcedTypes.Clear();
            tracker.DestroyAll();
        }
        #endregion

        #region Helpers
        private void RecordStateAltered(StateAlteredInfo stateAlteredInfo) => announcedTypes.Add(stateAlteredInfo.stateAlteredType);
        private List<StateAlteredType> GetEquipmentTypes() => announcedTypes.FindAll(type => type is StateAlteredType.EquipmentChanged or StateAlteredType.EquipmentReconciled);
        #endregion

        #region Tests
        [Test]
        public void Start_Reconciles_AnnouncesEquipmentReconciledOnly()
        {
            CollectionAssert.AreEqual(new[] { StateAlteredType.EquipmentReconciled }, GetEquipmentTypes());
        }

        [Test]
        public void AddEquipment_Announced_AnnouncesEquipmentChanged()
        {
            announcedTypes.Clear();

            Assert.IsTrue(equipment.AddEquipment(item, true));

            CollectionAssert.AreEqual(new[] { StateAlteredType.EquipmentChanged }, GetEquipmentTypes());
        }

        [Test]
        public void RemoveEquipment_Announced_AnnouncesEquipmentChanged()
        {
            equipment.AddEquipment(item, false);
            announcedTypes.Clear();

            equipment.RemoveEquipment(EquipLocation.Hands, true);

            CollectionAssert.AreEqual(new[] { StateAlteredType.EquipmentChanged }, GetEquipmentTypes());
        }

        [Test]
        public void KnapsackRemove_EquippedItem_AnnouncesEquipmentChanged()
        {
            equipment.AddEquipment(item, true); // Announced ~ the knapsack flags its slot as equipped on the update
            announcedTypes.Clear();

            Assert.IsTrue(knapsack.RemoveItem(item, true)); // As selling / giving away an equipped item

            CollectionAssert.AreEqual(new[] { StateAlteredType.EquipmentChanged }, GetEquipmentTypes());
        }

        [Test]
        public void KnapsackDrop_EquippedItem_AnnouncesEquipmentChanged()
        {
            equipment.AddEquipment(item, true);
            announcedTypes.Clear();

            knapsack.DropItem(knapsack.FindSlotWithItem(item));

            CollectionAssert.AreEqual(new[] { StateAlteredType.EquipmentChanged }, GetEquipmentTypes());
            Assert.IsFalse(equipment.HasItemInSlot(EquipLocation.Hands));
        }

        [Test]
        public void ReconcileEquipment_Announced_AnnouncesEquipmentReconciled()
        {
            equipment.AddEquipment(item, false);
            announcedTypes.Clear();

            equipment.ReconcileEquipment(true);

            CollectionAssert.AreEqual(new[] { StateAlteredType.EquipmentReconciled }, GetEquipmentTypes());
        }

        [Test]
        public void EquipmentChanged_ListenersRead_ClampedHP()
        {
            combatParticipant.Revive(_reviveHP, false); // Above the bare participant's 0 max HP
            Assume.That(combatParticipant.GetHP(), Is.GreaterThan(combatParticipant.GetMaxHP()));
            float hpAtAnnounce = -1f;
            combatParticipant.stateAltered += info => { if (info.stateAlteredType == StateAlteredType.EquipmentChanged) { hpAtAnnounce = combatParticipant.GetHP(); } };

            equipment.AddEquipment(item, true);

            Assert.AreEqual(combatParticipant.GetMaxHP(), hpAtAnnounce);
        }

        [Test]
        public void CombatParticipantModel_EitherType_RefreshesStats()
        {
            var model = new CombatParticipantModel(combatParticipant);
            int statsRevision = model.statsRevision;

            equipment.AddEquipment(item, true);
            equipment.ReconcileEquipment(true);

            Assert.AreEqual(statsRevision + 2, model.statsRevision);
            model.Dispose();
        }
        #endregion
    }
}
#endif
