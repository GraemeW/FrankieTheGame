#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using LowDefMustard.Utils.Tests;
using Frankie.Combat;
using Frankie.Zones;
using Object = UnityEngine.Object;

namespace Frankie.Tests
{
    internal static class CombatTestBuilders
    {
        // Note:  Objects are owned by the tracker, so destroy via its DestroyAll in TearDown
        
        // Const (note that paths are necessarily string ref and brittle, must be updated w/ project layout/re-configuration)
        private const string _battleControllerPrefabPath = "Assets/Game/Controllers/Battle Controller.prefab";

        #region Skills
        public static Skill CreateSkill(this TestObjectTracker tracker, string skillName, float apCost = 0f)
        {
            BattleAction battleAction = tracker.CreateBattleAction($"{skillName}_Action");
            SerializedFieldInjector.SetValue(battleAction, BattleAction.apCostField, apCost);
            var skill = tracker.Create<Skill>(skillName);
            SerializedFieldInjector.Set(skill, Skill.battleActionField, battleAction);
            return skill;
        }

        // Existing project skills - req'd for methods that resolve skills by name through the Skill addressables cache
        public static Skill[] LoadAddressableSkills(int count, Func<Skill, bool> match = null)
        {
            AddressablesTestCatalogue.IgnoreUnlessAssetDatabaseCatalog(); // Compares each project skill with the cache's copy
            Skill[] skills = AssetDatabase.FindAssets($"t:{nameof(Skill)}")
                .Select(guid => AssetDatabase.LoadAssetAtPath<Skill>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(skill => skill != null && Skill.GetSkillFromName(skill.name) == skill && (match == null || match(skill)))
                .Take(count).ToArray();
            Assert.AreEqual(count, skills.Length, $"Needs {count} addressable project skills");
            return skills;
        }
        #endregion

        #region BattleActions
        public static BattleAction CreateBattleAction(this TestObjectTracker tracker, string actionName, params EffectStrategy[] effects)
        {
            var battleAction = tracker.Create<BattleAction>(actionName);
            if (effects.Length > 0) { SerializedFieldInjector.SetArray(battleAction, BattleAction.effectStrategiesField, effects); }
            return battleAction;
        }

        public static TestYieldingEffect CreateYieldingEffect(this TestObjectTracker tracker, string effectName, int framesToYield)
        {
            var effect = tracker.Create<TestYieldingEffect>(effectName);
            effect.framesToYield = framesToYield;
            return effect;
        }

        public static BattleActionData CreateSelfTargetedActionData(CombatParticipant sender)
        {
            var battleActionData = new BattleActionData(sender);
            battleActionData.SetTargets(new BattleEntity(sender));
            return battleActionData;
        }
        #endregion

        #region SkillPools
        public static SkillPool CreateSkillPool(this TestObjectTracker tracker, string poolName, params (Skill skill, int probabilityWeight)[] pairs)
        {
            var skillPool = tracker.Create<SkillPool>(poolName);
            skillPool.SetSkills(pairs);
            return skillPool;
        }

        public static void SetSkills(this SkillPool skillPool, params (Skill skill, int probabilityWeight)[] pairs)
        {
            using var serializedObject = new SerializedObject(skillPool);
            SerializedProperty skillProbabilityPairsProperty = serializedObject.FindProperty(SkillPool.skillProbabilityPairsField);
            Assert.IsNotNull(skillProbabilityPairsProperty, $"{nameof(SkillPool)} has no serialized field {SkillPool.skillProbabilityPairsField}");
            skillProbabilityPairsProperty.arraySize = pairs.Length;
            for (int i = 0; i < pairs.Length; i++)
            {
                SerializedProperty element = skillProbabilityPairsProperty.GetArrayElementAtIndex(i);
                Skill skill = pairs[i].skill;
                if (skill != null) { Assert.AreSame(skill, Skill.GetSkillFromName(skill.name), $"Pool entries hold skill names ~ '{skill.name}' must resolve (use LoadAddressableSkills)"); }
                element.FindPropertyRelative(SkillProbabilityPair.skillReferenceField).stringValue = skill != null ? skill.name : string.Empty;
                element.FindPropertyRelative(SkillProbabilityPair.probabilityWeightField).intValue = pairs[i].probabilityWeight;
            }
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }
        
        // Raw name, resolvable or not (e.g. a deleted skill's) ~ appended as a new entry
        public static void AddSkillName(this SkillPool skillPool, string skillName, int probabilityWeight)
        {
            using var serializedObject = new SerializedObject(skillPool);
            SerializedProperty skillProbabilityPairsProperty = serializedObject.FindProperty(SkillPool.skillProbabilityPairsField);
            skillProbabilityPairsProperty.arraySize++;
            SerializedProperty element = skillProbabilityPairsProperty.GetArrayElementAtIndex(skillProbabilityPairsProperty.arraySize - 1);
            element.FindPropertyRelative(SkillProbabilityPair.skillReferenceField).stringValue = skillName;
            element.FindPropertyRelative(SkillProbabilityPair.probabilityWeightField).intValue = probabilityWeight;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetSkills(this SkillPool skillPool, params Skill[] skills) => skillPool.SetSkills(skills.Select(skill => (skill, 1)).ToArray()); // Weight 1 each
        #endregion

        #region SkillTrees
        // Branch slots hold skill names (use LoadAddressableSkills since test-created skills never resolve)
        public static SkillTree CreateSkillTree(this TestObjectTracker tracker, string treeName, out SkillBranch rootBranch)
        {
            var skillTree = tracker.Create<SkillTree>(treeName);
            rootBranch = tracker.Track(skillTree.CreateRootSkillBranchIfMissing());
            return skillTree;
        }

        public static SkillBranch CreateChildBranch(this TestObjectTracker tracker, SkillTree skillTree, SkillBranch parentBranch, SkillBranchMapping skillBranchMapping)
        {
            return tracker.Track(skillTree.CreateChildSkillBranch(parentBranch, skillBranchMapping));
        }
        
        public static void SetSkills(this SkillBranch skillBranch, Skill up = null, Skill left = null, Skill right = null, Skill down = null)
        {
            skillBranch.SetSkill(up?.name, SkillBranchMapping.Up);
            skillBranch.SetSkill(left?.name, SkillBranchMapping.Left);
            skillBranch.SetSkill(right?.name, SkillBranchMapping.Right);
            skillBranch.SetSkill(down?.name, SkillBranchMapping.Down);
        }

        // Raw name, resolvable or not (e.g. a deleted skill's) ~ SetSkill refuses unknown names
        public static void SetSkillName(this SkillBranch skillBranch, SkillBranchMapping skillBranchMapping, string skillName)
        {
            string fieldName = skillBranchMapping switch
            {
                SkillBranchMapping.Up => SkillBranch.upSkillReferenceField,
                SkillBranchMapping.Left => SkillBranch.leftSkillReferenceField,
                SkillBranchMapping.Right => SkillBranch.rightSkillReferenceField,
                _ => SkillBranch.downSkillReferenceField
            };
            using var serializedObject = new SerializedObject(skillBranch);
            serializedObject.FindProperty(fieldName).stringValue = skillName;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }

        // Tree building records undo steps against throwaway objects ~ call in TearDown before DestroyAll
        public static void ClearUndo(this SkillTree skillTree)
        {
            if (skillTree == null) { return; }
            foreach (SkillBranch skillBranch in skillTree.GetAllBranches()) { Undo.ClearUndo(skillBranch); }
            Undo.ClearUndo(skillTree);
        }
        #endregion

        #region Participants
        public static SkillHandler BuildSkillHandler(this TestObjectTracker tracker, string participantName, SkillSet skillSet)
        {
            // Inactive until the skill set is injected to ensure Awake / OnEnable see the configured handler
            GameObject participantObject = tracker.CreateGameObject(participantName);
            participantObject.SetActive(false);
            participantObject.AddComponent<CombatParticipant>(); // Pulls in BaseStats ~ no character properties, so 0 AP and 0 in every stat (traits pass at tree level 0 only, unless the unlock multiplier is 0)
            var skillHandler = participantObject.AddComponent<SkillHandler>();
            SerializedFieldInjector.Set(skillHandler, SkillHandler.skillSetField, skillSet);
            participantObject.SetActive(true);
            return skillHandler;
        }
        
        public static Skill[] GetSelectionSkills(this SkillHandler skillHandler)
        {
            skillHandler.GetSkillsForCurrentSelection(out Skill up, out Skill left, out Skill right, out Skill down);
            return new[] { up, left, right, down };
        }
        #endregion

        #region BattleState
        public static void EnterCombat(this CombatParticipant combatParticipant, float hp = 10f)
        {
            combatParticipant.Revive(hp, false); // Revive first since a bare participant has 0 HP
            combatParticipant.SubscribeToBattleStateChanges(true);
            BattleEventBus<BattleStateChangedEvent>.Raise(new BattleStateChangedEvent(BattleState.Combat, BattleOutcome.Undetermined, Array.Empty<BattleEntity>(), Array.Empty<BattleEntity>()));
            Assert.IsTrue(combatParticipant.IsInCombat(), $"{combatParticipant.name} did not enter combat");
        }
        
        public static void LeaveCombat(this CombatParticipant combatParticipant)
        {
            if (combatParticipant != null) { combatParticipant.SubscribeToBattleStateChanges(false); }
            ResetBattleEventBus();
        }
        
        public static void ResetBattleEventBus()
        {
            if (BattleEventBus.inBattle) { BattleEventBus.SetInBattle(false); }
            else { BattleEventBus.SetBattleState(BattleState.Inactive); }
        }
        #endregion

        #region BattleController
        public static BattleController SpawnBattleController()
        {
            // Not tracked ~ PlayerStateRig.TearDown destroys every BattleController
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(_battleControllerPrefabPath);
            Assert.IsNotNull(prefab, $"Missing prefab at '{_battleControllerPrefabPath}'");
            return Object.Instantiate(prefab).GetComponent<BattleController>();
        }

        public static void StageBattle(this BattleController battleController, IEnumerable<CombatParticipant> party, IEnumerable<CombatParticipant> enemies, TransitionType transitionType = TransitionType.BattleNeutral)
        {
            // Note:
            //  - Runs the EntryPeak setup + swaps in the given combatants
            //  - Skips the zone / fade flow
            //  - Ends in Combat (ends the pre-battle early-run override)
            
            BattleEventBus<BattleFadeTransitionEvent>.Raise(new BattleFadeTransitionEvent(BattleFadePhase.EntryPeak, new List<CombatParticipant>(), transitionType));
            var battleMat = battleController.GetComponent<BattleMat>();
            battleMat.ClearBattleEntities();
            foreach (CombatParticipant member in party) { battleMat.AddCharacterToCombat(member, transitionType); }
            foreach (CombatParticipant enemy in enemies) { battleMat.AddEnemyToCombat(enemy, transitionType); }
            battleController.SetBattleState(BattleState.Combat, BattleOutcome.Undetermined);
        }
        #endregion

        #region BattleEvents
        // As raised when a participant commits an action
        public static void RaiseQueuedAction(CombatParticipant sender, Skill skill = null)
        {
            BattleEventBus<BattleQueueUpdatedEvent>.Raise(new BattleQueueUpdatedEvent(new BattleSequence(skill, new BattleActionData(sender))));
        }
        #endregion
    }
}
#endif
