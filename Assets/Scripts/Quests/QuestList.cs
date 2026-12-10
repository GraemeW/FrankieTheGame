using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using LowDefMustard.Core;
using LowDefMustard.Saving;
using LowDefMustard.Utils;
using Frankie.Inventory;

namespace Frankie.Quests
{
    [RequireComponent(typeof(PartyKnapsackConduit))]
    public class QuestList : MonoBehaviour, IPredicateEvaluator, ISaveable<List<QuestStatus>>
    {
        // Tunables
        private readonly List<QuestStatus> questStatuses = new();

        // Cached References
        private PartyKnapsackConduit partyKnapsackConduit;

        // Events
        public event Action questListUpdated;

        #region UnityMethods
        private void Awake()
        {
            partyKnapsackConduit = GetComponent<PartyKnapsackConduit>();
        }
        #endregion

        #region PublicMethods
        public QuestStatus GetQuestStatus(Quest quest)
        {
            return quest != null ? questStatuses.FirstOrDefault(questStatus => questStatus.GetQuest().GetGUID() == quest.GetGUID()) : null;
        }
        
        public bool HasQuest(Quest quest) => (GetQuestStatus(quest) != null);
        
        public IEnumerable<QuestStatus> GetActiveQuests() => questStatuses.Where(c => !c.IsComplete());
        
        public QuestStatus TryAddQuest(Quest quest)
        {
            QuestStatus existingQuestStatus = GetQuestStatus(quest);
            if (existingQuestStatus != null) { return existingQuestStatus; }

            var newQuestStatus = new QuestStatus(quest);
            questStatuses.Add(newQuestStatus);
            CompleteObjectivesForItemsInKnapsack();

            questListUpdated?.Invoke();
            
            return newQuestStatus;
        }

        public void CompleteObjective(QuestObjective questObjective)
        {
            Quest quest = Quest.GetFromID(questObjective.GetQuestID());
            if (quest == null) { return; }

            // Auto-add the quest if it's not already present
            QuestStatus questStatus = TryAddQuest(quest);
            if (questStatus == null) { return; }
            
            bool wasComplete = questStatus.IsComplete();
            questStatus.SetObjective(questObjective, true);
            if (!wasComplete && questStatus.IsComplete()) { LDMLog.Important(LDMLogCategory.Quests, $"Completed quest '{quest.name}'.", quest); }
            questListUpdated?.Invoke();
        }
        #endregion

        #region PrivateMethods
        private void CompleteObjectivesForItemsInKnapsack()
        {
            foreach (Knapsack knapsack in partyKnapsackConduit.GetKnapsacks())
            {
                knapsack.CompleteObjective();
            }
        }
        #endregion

        #region Interfaces
        // Predicates
        public bool? Evaluate(Predicate predicate)
        {
            var predicateQuestList = predicate as PredicateQuestList;
            return predicateQuestList != null ? predicateQuestList.Evaluate(this) : null;
        }

        // Save System
        public LoadPriority GetLoadPriority() => LoadPriority.ObjectProperty;

        public SaveState CaptureState() => ManualGetStateFromData(questStatuses);

        public void RestoreState(SaveState saveState)
        {
            questStatuses.Clear();
            if (!TryManualGetDataFromState(saveState, out List<QuestStatus> data)) { return; }
            
            foreach (QuestStatus questStatus in data)
            {
                questStatuses.Add(questStatus);
            }
            questListUpdated?.Invoke();
        }
        
        public SaveState ManualGetStateFromData(List<QuestStatus> data)
        {
            List<SerializableQuestStatus> serializableQuestStatuses = data != null ? data.Select(questStatus => questStatus.CaptureState()).ToList() : new List<SerializableQuestStatus>();
            return new SaveState(GetLoadPriority(), serializableQuestStatuses);
        }

        public bool TryManualGetDataFromState(SaveState saveState, out List<QuestStatus> data)
        {
            data = new List<QuestStatus>();
            // Default Pass Back
            if (saveState == null || !saveState.TryGetState(out List<SerializableQuestStatus> serializableQuestStatuses)) { return true; }
            
            // Save Found Pass Back
            foreach (SerializableQuestStatus serializableQuestStatus in serializableQuestStatuses)
            {
                var questStatus = new QuestStatus(serializableQuestStatus);
                if (questStatus.GetQuest() == null) { LDMLog.Warning(LDMLogCategory.Quests, $"Saved quest ID '{serializableQuestStatus.questID}' isn't in the Quest cache. Skipping it."); continue; }
                data.Add(questStatus);
            }
            return true;
        }
        #endregion
    }
}
