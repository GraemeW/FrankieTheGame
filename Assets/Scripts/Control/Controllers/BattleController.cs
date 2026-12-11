using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using LowDefMustard.Core;
using LowDefMustard.Control;
using Frankie.Zones;
using Frankie.Core;
using Frankie.Stats;
using Frankie.Control;

namespace Frankie.Combat
{
    [RequireComponent(typeof(BattleRewards))]
    [RequireComponent(typeof(BattleMat))]
    public class BattleController : BaseController
    {
        // Tunables
        [Header("Controller Properties")]
        [SerializeField] [Tooltip("Increments per failed run attempt")] [Range(0f,1f)] private float runChanceIncrement = 0.15f;
        [SerializeField] private float battlePreQueueDelay = .3f;
        [SerializeField] private float battlePostQueueDelay = 0.7f;
        
        // State
        private ControllerInputType currentDirectionalInput = ControllerInputType.DefaultNone;
        
        private BattleState battleState;
        private bool canAttemptEarlyRun = true;
        private int runAttemptCounter = 0;
        private bool outroCleanupCalled = false;
        private int countEnemiesAddedMidCombat;

        private CombatParticipant selectedCharacter;
        private IBattleActionSuper selectedBattleActionSuper;
        private bool battleActionArmed = false;
        private BattleActionData battleActionData;

        private readonly Queue<BattleSequence> battleSequenceQueue = new();
        private Coroutine battleSequenceCoroutine;
        private bool haltBattleQueue = false;
        private bool battleSequenceInProgress = false;

        // Cached References
        private PlayerInput playerInput;
        private PartyCombatConduit partyCombatConduit;
        private BattleMat battleMat;
        private BattleRewards battleRewards;

        // Events
        private event Action<ControllerInputType> battleInput;

        #region StaticMethods
        private const string _battleControllerTag = "BattleController";

        public static BattleController FindBattleController()
        {
            var battleControllerGameObject = GameObject.FindGameObjectWithTag(_battleControllerTag);
            return battleControllerGameObject != null ? battleControllerGameObject.GetComponent<BattleController>() : null;
        }

        public static bool IsCombatParticipantAvailableToAct(CombatParticipant combatParticipant)
        {
            return !combatParticipant.IsDead() && !combatParticipant.IsInCooldown();
        }
        
        public static bool? IsBattleAdvantage(bool isFriendly, TransitionType transitionType)
        {
            return transitionType switch
            {
                TransitionType.BattleGood => isFriendly,
                TransitionType.BattleBad => !isFriendly,
                _ => null
            };
        }
        #endregion

        #region ProtectedLifeCycle
        protected override bool HasAlternateReceiversActive() => battleInput != null || battleState != BattleState.Inactive;

        protected override void OnNoReceiversIdentified() => this.StandardOnNoReceiversIdentified();

        #endregion
        
        #region UnityMethods
        private void Awake()
        {
            playerInput = new PlayerInput();
            GameObject playerObject = Player.FindPlayerObject();
            if (playerObject == null || !playerObject.TryGetComponent(out partyCombatConduit))
            {
                LDMLog.Error(LDMLogCategory.Combat, "No player object with a PartyCombatConduit found. Destroying the battle controller.", this);
                destroyQueued = true; 
                return;
            }
            
            battleMat = GetComponent<BattleMat>();
            battleRewards = GetComponent<BattleRewards>();
            
            if (!VerifyUnique()) { return; }

            playerInput.Menu.Navigate.performed += context => ParseDirectionalInput(context.ReadValue<Vector2>());
            playerInput.Menu.Navigate.canceled += _ => ParseDirectionalInput(Vector2.zero);
            
            playerInput.Menu.Execute.performed += _ => HandleUserInput(ControllerInputType.Execute);
            playerInput.Menu.Cancel.performed += _ => HandleUserInput(ControllerInputType.Cancel);
            playerInput.Menu.Option.performed += _ => HandleUserInput(ControllerInputType.Option);
            playerInput.Menu.Escape.performed += _ => HandleUserInput(ControllerInputType.Escape);
            playerInput.Menu.Select1.performed += _ => InteractWithCharacterSelect(0);
            playerInput.Menu.Select2.performed += _ => InteractWithCharacterSelect(1);
            playerInput.Menu.Select3.performed += _ => InteractWithCharacterSelect(2);
            playerInput.Menu.Select4.performed += _ => InteractWithCharacterSelect(3);
        }

        private void OnEnable()
        {
            playerInput.Menu.Enable();
            BattleEventBus<BattleFadeTransitionEvent>.SubscribeToEvent(HandleBattleFadeTransitionEvent);
            BattleEventBus<BattleEntitySelectedEvent>.SubscribeToEvent(HandleBattleEntitySelectedEvent);
            BattleEventBus<BattleQueueAddAttemptEvent>.SubscribeToEvent(HandleBattleQueueAddAttemptEvent);
            BattleEventBus<BattleQueueUpdatedEvent>.SubscribeToEvent(HandleBattleQueueUpdatedEvent);
            BattleEventBus<BattleEntityRemovedFromBoardEvent>.SubscribeToEvent(RemoveFromEnemyMapping);
            BattleEventBus<StateAlteredInfo>.SubscribeToEvent(HandleBattleEntityDeath);
        }

        private void OnDisable()
        {
            playerInput.Menu.Disable();
            if (battleSequenceCoroutine != null) { StopCoroutine(battleSequenceCoroutine); }
            BattleEventBus<BattleFadeTransitionEvent>.UnsubscribeFromEvent(HandleBattleFadeTransitionEvent);
            BattleEventBus<BattleEntitySelectedEvent>.UnsubscribeFromEvent(HandleBattleEntitySelectedEvent);
            BattleEventBus<BattleQueueAddAttemptEvent>.UnsubscribeFromEvent(HandleBattleQueueAddAttemptEvent);
            BattleEventBus<BattleQueueUpdatedEvent>.UnsubscribeFromEvent(HandleBattleQueueUpdatedEvent);
            BattleEventBus<BattleEntityRemovedFromBoardEvent>.UnsubscribeFromEvent(RemoveFromEnemyMapping);
            BattleEventBus<StateAlteredInfo>.UnsubscribeFromEvent(HandleBattleEntityDeath);
        }

        private void Update()
        {
            switch (battleState)
            {
                case BattleState.Combat:
                {
                    if (!haltBattleQueue && !battleSequenceInProgress)
                    {
                        if (battleSequenceCoroutine != null) { StopCoroutine(battleSequenceCoroutine); }
                        battleSequenceCoroutine = StartCoroutine(ProcessNextBattleSequence());
                    }
                    break;
                }
                case BattleState.Outro:
                {
                    if (!outroCleanupCalled)
                    {
                        if (battleSequenceCoroutine != null)
                        {
                            StopCoroutine(battleSequenceCoroutine);
                            battleSequenceCoroutine = null;
                        }
                        CleanUpBattleBits();
                        outroCleanupCalled = true;
                    }
                    break;
                }
                case BattleState.Complete when outroCleanupCalled:
                    outroCleanupCalled = false;
                    break;
            }
        }

        protected override void LateUpdate()
        {
            if (battleState == BattleState.Combat) { AutoSelectCharacter(); }
            base.LateUpdate();
        }
        #endregion

        #region PublicSetters

        public void SubscribeToBattleInput(bool enable, Action<ControllerInputType> action)
        {
            battleInput -= action;
            if (enable) { battleInput += action; }
        }
        
        public void SetBattleState(BattleState state, BattleOutcome battleOutcome)
        {
            battleState = state;
            if (state == BattleState.Complete) { LDMLog.Important(LDMLogCategory.Combat, $"Battle ended (outcome: {battleOutcome})."); }
            else { LDMLog.Info(LDMLogCategory.Combat, $"Battle state set to '{state}'."); }
            if (canAttemptEarlyRun && state == BattleState.Combat) { canAttemptEarlyRun = false; }

            BattleEventBus<BattleStateChangedEvent>.Raise(new BattleStateChangedEvent(state, battleOutcome, battleMat.GetActiveCharacters(), battleMat.GetActiveEnemies()));
        }
        
        public void AbortBattle()
        {
            playerInput.Menu.Disable();
            if (battleSequenceCoroutine != null) { StopCoroutine(battleSequenceCoroutine); }
            battleSequenceCoroutine = null;
            SetBattleState(BattleState.Complete, BattleOutcome.Aborted);
            BattleEventBus<BattleStagingEvent>.Raise(new BattleStagingEvent(BattleStagingType.BattleTornDown));
        }

        public void Retire()
        {
            gameObject.SetActive(false); // Deactivate first:  tag lookup + VerifyUnique skip inactive objects -> ensures a combat started this frame gets a fresh controller
            Destroy(gameObject);
        }

        public bool SetSelectedCharacter(CombatParticipant character)
        {
            if (character == null) { ClearSelectedCharacter(); return true; }
            if (!IsCombatParticipantAvailableToAct(character)) { return false; }

            selectedCharacter = character;
            List<BattleEntity> selectedBattleEntity = new() { new BattleEntity(selectedCharacter) };
            BattleEventBus<BattleEntitySelectedEvent>.Raise(new BattleEntitySelectedEvent(BattleEntitySelectionType.Actor, selectedBattleEntity));

            return true;
        }

        private void SetSelectedTarget(IBattleActionSuper battleActionUser, TargetingNavigationType targetingNavigationType)
        {
            if (battleActionUser == null)
            {
                if (selectedCharacter != null) { battleActionData = new BattleActionData(selectedCharacter); }
                // Note:  On resetting after skill execution, this will generate a battle action data that gets thrown out
            }
            else
            {
                battleActionUser.SetTargets(targetingNavigationType, battleActionData, battleMat.GetActiveCharacters(), battleMat.GetActiveEnemies());
            }

            var targets = battleActionData != null ? battleActionData.GetTargets() : new List<BattleEntity>();
            BattleEventBus<BattleEntitySelectedEvent>.Raise(new BattleEntitySelectedEvent(BattleEntitySelectionType.Target, targets));
        }

        public void SetActiveBattleAction(IBattleActionSuper battleActionSuper)
        {
            if (battleActionSuper == null)
            {
                SetBattleActionArmed(false);
                if (selectedCharacter != null && selectedCharacter.TryGetComponent(out SkillHandler skillHandler)) { skillHandler.ResetSelection(); }
                selectedBattleActionSuper = null;
            }
            else
            {
                selectedBattleActionSuper = battleActionSuper;
            }
            
            BattleEventBus<BattleActionSelectedEvent>.Raise(new BattleActionSelectedEvent(selectedBattleActionSuper));
        }

        public void SetBattleActionArmed(bool enable)
        {
            if (!enable)
            {
                SetSelectedTarget(null, TargetingNavigationType.Hold);
                battleActionArmed = false;
            }
            else if (selectedBattleActionSuper != null)
            {
                SetSelectedTarget(selectedBattleActionSuper, TargetingNavigationType.Hold);
                battleActionArmed = true;
            }
            else { return; }

            BattleEventBus<BattleActionArmedEvent>.Raise(new BattleActionArmedEvent(selectedBattleActionSuper, battleActionArmed));
        }

        public void DefeatAllEnemies()
        {
            foreach (BattleEntity enemy in battleMat.GetActiveEnemies())
            {
                if (enemy == null || enemy.combatParticipant == null) { continue; }
                enemy.combatParticipant.SelfImplode(false);
            }
        }
        #endregion

        #region PublicGetters
        // Overall State
        public BattleRewards GetBattleRewards() => battleRewards;
        public int GetCountEnemiesAddedMidCombat() => countEnemiesAddedMidCombat;
        public bool IsEnemyPositionAvailable(BattleEntityType battleEntityType) => battleMat.IsEnemyPositionAvailable(battleEntityType);

        // State Selections
        public IBattleActionSuper GetActiveBattleAction() => selectedBattleActionSuper;
        public bool IsBattleActionArmed() => battleActionArmed;
        #endregion

        #region EventBusHandlers
        private void HandleBattleFadeTransitionEvent(BattleFadeTransitionEvent battleFadeTransitionEvent)
        {
            switch (battleFadeTransitionEvent.fadePhase)
            {
                case BattleFadePhase.EntryPeak:
                {
                    if (!battleFadeTransitionEvent.optionalParametersSet) { return; }
                    SetupCombatParticipants(battleFadeTransitionEvent.GetEnemies(), battleFadeTransitionEvent.GetTransitionType());
                    if (battleFadeTransitionEvent.GetTransitionType() == TransitionType.BattleBad) { canAttemptEarlyRun = false; }
                    BattleEventBus<BattleStagingEvent>.Raise(new BattleStagingEvent(BattleStagingType.BattleSetUp, battleMat.GetActiveCharacters(), battleMat.GetActiveEnemies(), battleFadeTransitionEvent.GetTransitionType()));
                    break;
                }
                case BattleFadePhase.EntryComplete:
                {
                    if (CheckForAutoWin())
                    {
                        SetBattleState(BattleState.Combat, BattleOutcome.Undetermined);
                        foreach (BattleEntity enemy in battleMat.GetActiveEnemies())
                        {
                            enemy.combatParticipant.SelfImplode(false);
                        }
                        return;
                    }
                    SetBattleState(BattleState.Intro, BattleOutcome.Undetermined);
                    BattleEventBus<BattleStagingEvent>.Raise(new BattleStagingEvent(BattleStagingType.BattleControllerPrimed, battleMat.GetActiveCharacters(), battleMat.GetActiveEnemies(), battleFadeTransitionEvent.GetTransitionType()));
                    break;
                }
                case BattleFadePhase.ExitComplete:
                {
                    BattleEventBus<BattleStagingEvent>.Raise(new BattleStagingEvent(BattleStagingType.BattleTornDown));
                    Retire();
                    break;
                }
                case BattleFadePhase.ExitPeak:
                default:
                {
                    break;
                }
            }
        }
        
        private void HandleBattleEntitySelectedEvent(BattleEntitySelectedEvent battleEntitySelectedEvent)
        {
            if (battleEntitySelectedEvent.selectionType != BattleEntitySelectionType.Actor) { return; }

            BattleEntity battleEntity = battleEntitySelectedEvent.battleEntities.FirstOrDefault();
            if (battleEntity == null) { return; }
            
            selectedCharacter = battleEntity.combatParticipant; // N.B. Set here too for UI button click support
            battleActionData = new BattleActionData(battleEntity.combatParticipant);
        }

        private void HandleBattleQueueAddAttemptEvent(BattleQueueAddAttemptEvent battleQueueAddAttemptEvent)
        {
            if (selectedCharacter == null || selectedBattleActionSuper == null) { return; }
            if (battleQueueAddAttemptEvent.targets == null || battleQueueAddAttemptEvent.targets.Count == 0) { return; }
            if (!IsCombatParticipantAvailableToAct(selectedCharacter)) { return; }
            
            battleActionData = new BattleActionData(selectedCharacter); 
            battleActionData.SetTargets(battleQueueAddAttemptEvent.targets);
            selectedBattleActionSuper.SetTargets(TargetingNavigationType.Hold, battleActionData, battleMat.GetActiveCharacters(), battleMat.GetActiveEnemies()); // Select targets with null traverse to apply filters & pass back
            if (!battleActionData.HasTargets()) { return; }
            
            var battleSequence = new BattleSequence(selectedBattleActionSuper, battleActionData);
            BattleEventBus<BattleQueueUpdatedEvent>.Raise(new BattleQueueUpdatedEvent(battleSequence));
        }
        
        private void HandleBattleQueueUpdatedEvent(BattleQueueUpdatedEvent battleQueueUpdatedEvent)
        {
            BattleSequence battleSequence =  battleQueueUpdatedEvent.battleSequence;
            CombatParticipant sender = battleSequence.battleActionData.GetSender();
            sender.PauseCooldown(); // Character actions locked until cooldown set by BattleController
            battleSequenceQueue.Enqueue(battleSequence);

            if (battleMat.GetActivePlayerCharacters().Any(battleEntity => battleEntity.combatParticipant == sender))
            {
                SetActiveBattleAction(null);
                ClearSelectedCharacter();
            }
        }
        
        private void RemoveFromEnemyMapping(BattleEntityRemovedFromBoardEvent battleEntityRemovedFromBoardEvent)
        {
            battleMat.SetEnemyInMap(battleEntityRemovedFromBoardEvent.row, battleEntityRemovedFromBoardEvent.column, false);
        }
        
        private void HandleBattleEntityDeath(StateAlteredInfo stateAlteredInfo)
        {
            if (stateAlteredInfo.stateAlteredType != StateAlteredType.Dead) { return; }

            if (CheckToConcludeBattle()) { return; }
            if (CheckToResetCharacterSelection(stateAlteredInfo.combatParticipant)) { return; }
            if (CheckToUpdateTargets(stateAlteredInfo.combatParticipant)) { return; }
        }
        #endregion
        
        #region Interaction
        private void ParseDirectionalInput(Vector2 directionalInput)
        {
            if (!BaseController.ParseDirectionalInput(directionalInput, currentDirectionalInput, out ControllerInputType newControllerInputType)) { return; }
            currentDirectionalInput = newControllerInputType;
            HandleUserInput(newControllerInputType);
        }

        private void TriggerBattleInput(ControllerInputType controllerInputType)
        {
            if (battleInput == null) { return; }
            timeSinceLastPolled = 0f;
            battleInput.Invoke(controllerInputType);
        }

        private void HandleUserInput(ControllerInputType controllerInputType)
        {
            if (battleState == BattleState.Combat)
            {
                if (InteractWithInterrupts(controllerInputType)) { return; }
                if (InteractWithSkillSelect(controllerInputType)) { return; }
                if (InteractWithBattleActionExecute(controllerInputType)) { return; }
            }
            if (InteractWithGlobals(controllerInputType)) { return; }
        }

        private bool InteractWithInterrupts(ControllerInputType controllerInputType)
        {
            switch (controllerInputType)
            {
                case ControllerInputType.Cancel when selectedBattleActionSuper == null || selectedCharacter == null:
                {
                    ClearSelectedCharacter();
                    SetBattleState(BattleState.PreCombat, BattleOutcome.Undetermined);
                    return true;
                }
                case ControllerInputType.Cancel:
                {
                    if (selectedBattleActionSuper != null || selectedCharacter != null)
                    {
                        SetActiveBattleAction(null);
                        ClearSelectedCharacter();
                        SetBattleState(BattleState.Combat, BattleOutcome.Undetermined);
                    }
                    return true;
                }
                case ControllerInputType.Option:
                case ControllerInputType.Escape:
                {
                    ClearSelectedCharacter();
                    SetBattleState(BattleState.PreCombat, BattleOutcome.Undetermined);
                    return true;
                }
            }
            
            return false;
        }

        private void InteractWithCharacterSelect(int partyMemberSelect)
        {
            if (battleState != BattleState.Combat) { return; }
            if (partyMemberSelect >= partyCombatConduit.GetPartyCombatParticipants().Count) { return; } // >= since indexing off by 1 from count

            SetSelectedCharacter(partyCombatConduit.GetPartyCombatParticipants()[partyMemberSelect]);
        }

        private bool InteractWithSkillSelect(ControllerInputType controllerInputType)
        {
            if (controllerInputType == ControllerInputType.DefaultNone) { return false; }
            if (battleState != BattleState.Combat) { return false; }
            if (IsBattleActionArmed()) { return false; }
            if (selectedCharacter == null || selectedCharacter.IsDead()) { return false; }
            
            if (controllerInputType == ControllerInputType.Execute && selectedBattleActionSuper != null)
            {
                SetBattleActionArmed(true);
                return true;
            }

            TriggerBattleInput(controllerInputType);
            return false;
        }

        private bool InteractWithBattleActionExecute(ControllerInputType controllerInputType)
        {
            if (controllerInputType == ControllerInputType.DefaultNone) { return false; }
            if (battleState != BattleState.Combat) { return false; }
            if (!IsBattleActionArmed() || selectedCharacter == null || selectedBattleActionSuper == null) { return false; }
            
            if (controllerInputType == ControllerInputType.Execute)
            {
                if (!battleActionData.HasTargets()) { return false; }
                    
                var battleSequence = new BattleSequence(selectedBattleActionSuper, battleActionData);
                BattleEventBus<BattleQueueUpdatedEvent>.Raise(new BattleQueueUpdatedEvent(battleSequence));
            }
            else
            {
                TargetingNavigationType targetingNavigationType = TargetingStrategy.ConvertPlayerInputToTargeting(controllerInputType);
                SetSelectedTarget(selectedBattleActionSuper, targetingNavigationType);
            }
            TriggerBattleInput(controllerInputType);
            return true;
        }

        private bool InteractWithGlobals(ControllerInputType controllerInputType)
        {
            if (controllerInputType == ControllerInputType.DefaultNone) { return false; }
            TriggerGlobalInput(controllerInputType);
            return true;
        }
        #endregion
        
        #region PublicBattleHandling
        public bool AttemptToRun()
        {
            bool allCharactersAvailable = true;
            float partySpeed = 0f;
            int partyLevel = 0;
            int livingCount = 0;
            
            // Check if any boss-types prevent running, skip cooldown increment since auto-fail
            if (battleMat.GetActiveEnemies().Any(x => !x.combatParticipant.GetRunAwayable())) { canAttemptEarlyRun = false; return false; }
            
            // Get living party average speed && check for availability ~ dead ones are frozen / skipped
            foreach (BattleEntity character in battleMat.GetActivePlayerCharacters())
            {
                if (character.combatParticipant.IsDead()) { continue; }
                allCharactersAvailable = allCharactersAvailable && !character.combatParticipant.IsInCooldown();
                partySpeed += character.combatParticipant.GetRunSpeed();
                partyLevel += character.combatParticipant.GetLevel();
                livingCount++;
            }
            if (livingCount == 0) { return false; }
            if (canAttemptEarlyRun) { allCharactersAvailable = true; } // Override for pre-battle run attempt
            
            // Character Availability
            if (!allCharactersAvailable) { LDMLog.Info(LDMLogCategory.Combat, "Run attempt blocked: not every party member is ready."); return false; }
            
            float averagePartySpeed = partySpeed / livingCount;
            int averagePartyLevel = partyLevel / livingCount;

            // Get enemy max speed
            float enemySpeed = battleMat.GetActiveEnemies().Aggregate(0f, (current, enemy) => Mathf.Max(current, enemy.combatParticipant.GetRunSpeed()));
            int enemyLevel = Mathf.FloorToInt((float)battleMat.GetActiveEnemies().Average(enemy => enemy.combatParticipant.GetLevel()));
            
            // Probability via CalculatedStat and check/react
            float runChance = CalculatedStats.GetCalculatedStat(CalculatedStat.RunChance, averagePartyLevel, averagePartySpeed, enemyLevel, enemySpeed);
            runChance = Mathf.Clamp(runChance + runAttemptCounter * runChanceIncrement, 0f, 1f);
            float runCheck = UnityEngine.Random.value;
            LDMLog.Info(LDMLogCategory.Combat, $"Run attempt (chance: {runChance:F2}, roll: {runCheck:F2}, escaped: {runCheck < runChance}).");
            if (runCheck < runChance)
            {
                foreach (BattleEntity enemy in battleMat.GetActiveEnemies())
                {
                    enemy.combatParticipant.SetupSelfDestroyOnBattleComplete();
                }
                SetBattleState(BattleState.Outro, BattleOutcome.Ran);
                return true;
            }
            else
            {
                foreach (BattleEntity character in battleMat.GetActiveCharacters())
                {
                    if (character.combatParticipant.IsDead()) { continue; }
                    character.combatParticipant.IncrementCooldownStoreForRun();
                }
                canAttemptEarlyRun = false; // Treat run as having entered combat
                runAttemptCounter++;
                return false;
            }
        }
        #endregion

        #region PrivateBattleHandling
        private void SetupCombatParticipants(IList<CombatParticipant> enemies, TransitionType transitionType)
        {
            foreach (CombatParticipant character in partyCombatConduit.GetPartyCombatParticipants())
            {
                battleMat.AddCharacterToCombat(character, transitionType);
            }
            
            battleMat.AddEnemiesToCombat(enemies, transitionType);
            
            foreach (CombatParticipant character in partyCombatConduit.GetPartyAssistParticipants())
            {
                battleMat.AddAssistCharacterToCombat(character, transitionType);
            }
        }

        public void AddEnemyMidCombat(CombatParticipant enemy, TransitionType transitionType = TransitionType.BattleNeutral)
        {
            battleMat.AddEnemyToCombat(enemy, transitionType);
            countEnemiesAddedMidCombat++;
            SetBattleState(BattleState.Combat, BattleOutcome.Undetermined);
        }
        
        private bool CheckToResetCharacterSelection(CombatParticipant combatParticipant)
        {
            if (selectedCharacter != combatParticipant) { return false; }
            SetActiveBattleAction(null); 
            ClearSelectedCharacter();
            return true;
        }

        private void ClearSelectedCharacter()
        {
            SetActiveBattleAction(null);
            selectedCharacter = null;
            battleActionData = null;
            List<BattleEntity> emptyBattleEntity = new() { new BattleEntity(null) };
            BattleEventBus<BattleEntitySelectedEvent>.Raise(new BattleEntitySelectedEvent(BattleEntitySelectionType.Actor, emptyBattleEntity));
        }

        private void AutoSelectCharacter()
        {
            if (battleMat.GetCountActivePlayerCharacters() == 0 || selectedCharacter != null) { return; }
            CombatParticipant firstFreeCharacter = (from battleEntity in battleMat.GetActivePlayerCharacters() where IsCombatParticipantAvailableToAct(battleEntity.combatParticipant) select battleEntity.combatParticipant).FirstOrDefault();
            if (firstFreeCharacter != null) { SetSelectedCharacter(firstFreeCharacter); }
        }
        
        private bool CheckToUpdateTargets(CombatParticipant combatParticipant)
        {
            if (battleActionData == null) return false;
            if (!battleActionData.HasTargets() || !battleActionData.HasTarget(combatParticipant)) return false;
            SetSelectedTarget(selectedBattleActionSuper, TargetingNavigationType.Right);
            return true;
        }

        private IEnumerator ProcessNextBattleSequence()
        {
            if (battleSequenceQueue.Count == 0) { yield break; }
            BattleSequence battleSequence = battleSequenceQueue.Dequeue();
            BattleActionData dequeuedBattleActionData = battleSequence.battleActionData;

            BattleEventBus<BattleSequenceProcessedEvent>.Raise(new BattleSequenceProcessedEvent(battleSequence));
            
            // Two flags to flip to re-enable battle:
            // A. global battle queue delay, handled by coroutine
            // B. battle sequence, handled by callback (e.g. for handling effects)
            haltBattleQueue = true;
            battleSequenceInProgress = true;

            CombatParticipant sender = dequeuedBattleActionData.GetSender();
            if (sender != null && !sender.IsDead()) { sender.AnnounceStateUpdate(StateAlteredType.ActionDequeued); }
            yield return new WaitForSeconds(battlePreQueueDelay);
            
            battleSequence.battleActionSuper.Use(dequeuedBattleActionData, () => { battleSequenceInProgress = false; });
            yield return new WaitForSeconds(battlePostQueueDelay);

            haltBattleQueue = false;
        }
        
        private bool CheckForAutoWin()
        {
            float imposingStat = 1f;
            foreach (BattleEntity enemy in battleMat.GetActiveEnemies())
            {
                float subImposingStat = -1f;
                foreach (BattleEntity character in battleMat.GetActivePlayerCharacters())
                {
                    if (character.combatParticipant != null && character.combatParticipant.IsDead()) { continue; }
                    float newImposingStat = character.combatParticipant.GetCalculatedStat(CalculatedStat.Imposing, enemy.combatParticipant);
                    subImposingStat = newImposingStat > subImposingStat ? newImposingStat : subImposingStat;
                    // Within single enemy, if any character is imposing, set is imposing (>0f) -- take the largest value

                    if (subImposingStat > 0f) { break; } // break early if imposed
                }
                imposingStat = subImposingStat < imposingStat ? subImposingStat : imposingStat;
                // Within set of enemies, if any enemy is not imposed upon, battle will continue -- take the minimum value

                if (imposingStat < 0f) { break; } // break early if not imposed upon
            }

            return imposingStat > 0f;
        }
        
        private bool HasBattleAlreadyEnded() => (battleState is BattleState.Inactive or BattleState.Rewards or BattleState.Outro or BattleState.Complete);
        
        private bool CheckToConcludeBattle()
        {
            if (HasBattleAlreadyEnded()) { return true; }
            
            bool allCharactersDead = battleMat.GetActivePlayerCharacters().All(battleEntity => battleEntity.combatParticipant.IsDead());
            if (allCharactersDead)
            {
                SetBattleState(BattleState.Outro, BattleOutcome.Lost);
                return true;
            }

            bool allEnemiesDead = battleMat.GetActiveEnemies().All(battleEntity => battleEntity.combatParticipant.IsDead());
            if (!allEnemiesDead) { return false; }
            
            bool rewardsExist = battleRewards.HandleBattleRewardsTriggered(partyCombatConduit, battleMat.GetActivePlayerCharacters(), battleMat.GetActiveEnemies());
            BattleState checkBattleState = rewardsExist ? BattleState.Rewards : BattleState.Outro;
            SetBattleState(checkBattleState, BattleOutcome.Won);
            return true;
        }

        private void CleanUpBattleBits()
        {
            battleMat.ClearBattleEntities();
            ClearSelectedCharacter();
        }
        #endregion
    }
}
