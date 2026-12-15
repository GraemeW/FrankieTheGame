using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using LowDefMustard.Rendering;
using LowDefMustard.UIBox;

namespace Frankie.Combat.UI
{
    [RequireComponent(typeof(UIToolkitMenuView))]
    public sealed class BattleStage : MonoBehaviour
    {
        // Note:  Builds itself from battle events;  overlay boxes (options, skills, messages) live elsewhere - see BattleUI

        // Tunables
        [SerializeField] private BattleSlideText battleSlideText;
        [SerializeField] private Material enemyTargetShadowMaterial;
        [SerializeField] private MovingBackgroundProperties defaultMovingBackgroundProperties;

        // State
        private readonly BattleStageModel stageModel = new();
        private readonly Dictionary<BattleEntity, CharacterSlideHandle> characterSlideLookup = new();
        private readonly Dictionary<BattleEntity, EnemySlideHandle> enemySlideLookup = new();
        private readonly List<BattleEffectHandle> effects = new();
        private BattleState battleState = BattleState.Inactive;
        private bool isFirstCharacterSelected = false;

        // Cached References
        private UIToolkitMenuView stageView;
        private BattleController battleController;

        #region UnityMethods
        private void Awake()
        {
            stageView = GetComponent<UIToolkitMenuView>();
            stageView.SetDataSource(stageModel);

            // Note:  Sprites are sized against the panel's own reference
            if (TryGetComponent(out PanelRenderer panelRenderer) && panelRenderer.panelSettings != null)
            {
                stageModel.spritePixelsPerUnit = panelRenderer.panelSettings.referenceSpritePixelsPerUnit;
            }
        }

        private void OnEnable()
        {
            BattleEventBus<BattleStagingEvent>.SubscribeToEvent(HandleBattleStagingEvent);
            BattleEventBus<BattleStateChangedEvent>.SubscribeToEvent(HandleBattleStateChangedEvent);
            BattleEventBus<BattleEntityAddedEvent>.SubscribeToEvent(HandleBattleEntityAddedEvent);
            BattleEventBus<BattleEntitySelectedEvent>.SubscribeToEvent(HandleBattleEntitySelectedEvent);
        }

        private void OnDisable()
        {
            BattleEventBus<BattleStagingEvent>.UnsubscribeFromEvent(HandleBattleStagingEvent);
            BattleEventBus<BattleStateChangedEvent>.UnsubscribeFromEvent(HandleBattleStateChangedEvent);
            BattleEventBus<BattleEntityAddedEvent>.UnsubscribeFromEvent(HandleBattleEntityAddedEvent);
            BattleEventBus<BattleEntitySelectedEvent>.UnsubscribeFromEvent(HandleBattleEntitySelectedEvent);
        }

        private void OnDestroy()
        {
            ClearEffects();
            foreach (CharacterSlideHandle characterSlide in characterSlideLookup.Values) { characterSlide.Release(); }
            characterSlideLookup.Clear();
            foreach (EnemySlideHandle enemySlide in enemySlideLookup.Values) { enemySlide.Release(); }
            enemySlideLookup.Clear();
        }
        #endregion

        #region PublicMethods
        public void Setup(BattleController setBattleController)
        {
            battleController = setBattleController;
        }

        // Effect over a battle slide (matching its size)
        public void SpawnEffect(BattleEntity battleEntity, Material effectMaterial, BattleEffectRecipe effectRecipe, BattleEffectTint effectTint, float lifetime)
        {
            if (effectMaterial == null || battleEntity == null || !TryGetSlideElement(battleEntity, out VisualElement slideElement)) { return; }
            AddEffect(BattleEffectHandle.OverSlide(stageView, slideElement, battleEntity.isCharacter, effectMaterial, effectRecipe, effectTint, lifetime));
        }

        // Effect across a row of enemies (the full stage width, at the row's height)
        public void SpawnRowEffect(BattleRow row, Material effectMaterial, BattleEffectRecipe effectRecipe, BattleEffectTint effectTint, float lifetime)
        {
            if (effectMaterial == null || !stageView.TryGetEntryContainer(EnemySlideRow.GetRowType(row), out VisualElement rowElement)) { return; }
            AddEffect(BattleEffectHandle.OverRow(stageView, rowElement, false, effectMaterial, effectRecipe, effectTint, lifetime));
        }

        // Effect across the party's row of slides (the full stage width, at the slides' height)
        public void SpawnPartyRowEffect(Material effectMaterial, BattleEffectRecipe effectRecipe, BattleEffectTint effectTint, float lifetime)
        {
            if (effectMaterial == null || !stageView.TryGetEntryContainer(typeof(CharacterSlideContainer), out VisualElement rowElement)) { return; }
            AddEffect(BattleEffectHandle.OverRow(stageView, rowElement, true, effectMaterial, effectRecipe, effectTint, lifetime));
        }

        // Effect over the whole stage (bands + party slides included)
        public void SpawnFullScreenEffect(Material effectMaterial, BattleEffectRecipe effectRecipe, BattleEffectTint effectTint, float lifetime)
        {
            if (effectMaterial == null) { return; }
            AddEffect(BattleEffectHandle.FullScreen(stageView, effectMaterial, effectRecipe, effectTint, lifetime));
        }
        #endregion

        #region EventHandlers
        private void HandleBattleStagingEvent(BattleStagingEvent battleStagingEvent)
        {
            if (battleStagingEvent.battleStagingType != BattleStagingType.BattleSetUp || !battleStagingEvent.optionalParametersSet) { return; }
            SetupBackground(battleStagingEvent.GetEnemyEntities());
        }

        private void HandleBattleStateChangedEvent(BattleStateChangedEvent battleStateChangedEvent)
        {
            battleState = battleStateChangedEvent.battleState;
            if (battleState is not (BattleState.PreCombat or BattleState.Combat)) { ClearEffects(); } // Effects don't outlive the fight (e.g. never-expiring ones)
        }

        private void HandleBattleEntityAddedEvent(BattleEntityAddedEvent battleEntityAddedEvent)
        {
            BattleEntity battleEntity = battleEntityAddedEvent.battleEntity;
            if (battleEntity == null || battleEntity.combatParticipant == null) { return; }
            if (battleEntity.isAssistCharacter) { return; } // No slide for assist characters

            if (battleEntity.isCharacter) { SetupCharacter(battleEntity); }
            else { SetupEnemy(battleEntity); }
        }

        private void HandleBattleEntitySelectedEvent(BattleEntitySelectedEvent battleEntitySelectedEvent)
        {
            foreach (CharacterSlideHandle characterSlide in characterSlideLookup.Values)
            {
                characterSlide.HighlightSlide(battleEntitySelectedEvent.selectionType, battleEntitySelectedEvent.battleEntities);
            }
            foreach (EnemySlideHandle enemySlide in enemySlideLookup.Values)
            {
                enemySlide.HighlightSlide(battleEntitySelectedEvent.selectionType, battleEntitySelectedEvent.battleEntities);
            }
        }
        #endregion

        #region PrivateMethods
        private void SetupBackground(IList<BattleEntity> enemies)
        {
            MovingBackgroundProperties movingBackgroundProperties = null;
            IList<CombatParticipant> viableEnemies = CombatParticipant.GetPriorityCombatParticipants(enemies);
            if (viableEnemies.Count > 0) { movingBackgroundProperties = viableEnemies[Random.Range(0, viableEnemies.Count)].GetMovingBackgroundProperties(); }
            if (movingBackgroundProperties == null || movingBackgroundProperties.tileSpriteImage == null || movingBackgroundProperties.shaderMaterial == null) { movingBackgroundProperties = defaultMovingBackgroundProperties; }

            stageModel.backgroundTile = movingBackgroundProperties.tileSpriteImage;
            stageModel.backgroundMaterial = movingBackgroundProperties.shaderMaterial;
        }

        private void SetupEnemy(BattleEntity enemy)
        {
            var enemySlide = new EnemySlideHandle(stageView, enemy, battleSlideText, enemyTargetShadowMaterial, () => HandleEnemySlideClicked(enemy));
            stageView.AddEntry(enemySlide);
            enemySlideLookup[enemy] = enemySlide;
        }

        private void SetupCharacter(BattleEntity character)
        {
            var characterSlide = new CharacterSlideHandle(stageView, character, battleSlideText);
            characterSlide.AddButtonClickEvent(() => HandleCharacterSlideClicked(character));
            stageView.AddEntry(characterSlide);
            characterSlideLookup[character] = characterSlide;

            if (isFirstCharacterSelected || battleController == null) { return; }
            battleController.SetSelectedCharacter(character.combatParticipant);
            isFirstCharacterSelected = true;
        }
        
        private bool TryGetSlideElement(BattleEntity battleEntity, out VisualElement slideElement)
        {
            slideElement = null;
            return battleEntity.isCharacter
                ? characterSlideLookup.TryGetValue(battleEntity, out CharacterSlideHandle characterSlide) && characterSlide.TryGetSlideElement(out slideElement)
                : enemySlideLookup.TryGetValue(battleEntity, out EnemySlideHandle enemySlide) && enemySlide.TryGetSlideElement(out slideElement);
        }

        private static void HandleEnemySlideClicked(BattleEntity enemy)
        {
            BattleEventBus<BattleQueueAddAttemptEvent>.Raise(new BattleQueueAddAttemptEvent(new List<BattleEntity> { enemy }));
        }

        private void HandleCharacterSlideClicked(BattleEntity character)
        {
            if (battleController == null || character.combatParticipant == null) { return; }

            // With no action selected, a click selects the character;  otherwise it targets the character with the action
            if (battleController.GetActiveBattleAction() == null)
            {
                if (battleState == BattleState.Combat) { battleController.SetSelectedCharacter(character.combatParticipant); }
                return;
            }
            BattleEventBus<BattleQueueAddAttemptEvent>.Raise(new BattleQueueAddAttemptEvent(new List<BattleEntity> { character }));
        }

        private void AddEffect(BattleEffectHandle effect)
        {
            effects.RemoveAll(existingEffect => !existingEffect.isAlive);
            effects.Add(effect);
            stageView.AddEntry(effect);
        }

        private void ClearEffects()
        {
            foreach (BattleEffectHandle effect in effects) { effect.Remove(); }
            effects.Clear();
        }
        #endregion
    }
}
