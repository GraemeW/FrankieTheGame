using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using LowDefMustard.Control;
using LowDefMustard.GameStateModifiers;
using LowDefMustard.Saving;
using LowDefMustard.Utils;
using LowDefMustard.Localization;
using Frankie.Core;
using Frankie.Stats;
using Frankie.Utils.Localization;

namespace Frankie.Control
{
    [ExecuteInEditMode]
    public class CheckWithToggleChildren : CheckBase, IGameStateModifierHandler
    {
        // Tunables
        [Header("Hookups")]
        [SerializeField] private Transform parentTransformForToggling;
        [SerializeField][Tooltip("True for enable, false for disable")] private bool toggleToConditionMet = true;
        [SerializeField] private PredicateCondition condition;
        [Header("Messages")]
        [SerializeField][SimpleLocalizedString(LocalizationTableType.ChecksWorldObjects, true)] private LocalizedString localizedMessageOnToggle;
        [SerializeField][SimpleLocalizedString(LocalizationTableType.ChecksWorldObjects, true)] private LocalizedString localizedMessageOnConditionNotMet;

        // Events
        [Header("Events")]
        [SerializeField] protected InteractionEvent checkInteraction;
        [SerializeField] protected InteractionEvent checkInteractionOnConditionNotMet;

        // Editor Field References
        internal const string parentTransformForTogglingField = nameof(parentTransformForToggling);
        internal const string toggleToConditionMetField = nameof(toggleToConditionMet);
        internal const string conditionField = nameof(condition);

        // GameState Modifier Properties
        [SerializeField][HideInInspector] private string backingHandlerGUID;
        public string handlerGUID { get => backingHandlerGUID; set => backingHandlerGUID = value; }
        [SerializeField][HideInInspector] private int backingListHashCheck;
        public int modifierListHashCheck { get => backingListHashCheck; set => backingListHashCheck = value; }
        [SerializeField][HideInInspector] private bool backingHasGameStateModifiers;
        public bool hasGameStateModifiers { get => backingHasGameStateModifiers; set => backingHasGameStateModifiers = value; }
        [SerializeField][HideInInspector] private List<string> backingGameStateModifierGUIDs;
        public List<string> gameStateModifierGUIDs { get => backingGameStateModifierGUIDs; set => backingGameStateModifierGUIDs = value ?? new List<string>(); }

        // State
        private bool childrenStateSetBySave = false;

        #region UnityMethods
        private void Start()
        {
            if (!Application.isPlaying) { return; } // [ExecuteInEditMode] -> never toggle the scene's children in the editor
            if (childrenStateSetBySave) { return; }
            // Ensure correct order of operations (insurance:  nominally save happens before since existing at end of Awake)

            if (parentTransformForToggling == null) return;
            foreach (Transform child in parentTransformForToggling)
            {
                child.gameObject.SetActive(!toggleToConditionMet);
            }
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            IGameStateModifierHandler.TriggerOnDestroy(this);
        }

        private void OnDrawGizmos()
        {
            IGameStateModifierHandler.TriggerOnGizmos(this);
        }
        #endregion

        #region OtherInterfaces
        public override bool HandleRaycast(PlayerStateMachine playerStateMachine, PlayerController playerController, ControllerInputType inputType, ControllerInputType matchType)
        {
            if (!IsInRange(playerController)) { return false; }

            if (inputType == matchType)
            {
                ToggleChildren(playerStateMachine);
            }
            return true;
        }
        
        public override List<TableEntryReference> GetLocalizationEntries()
        {
            return new List<TableEntryReference>
            {
                localizedMessageOnToggle.TableEntryReference,
                localizedMessageOnConditionNotMet.TableEntryReference
            };
        }
        
        public IList<GameStateModifier> GetGameStateModifiers() => IGameStateModifierPredicate.CollectGameStateModifiers(condition?.GetPredicates());
        #endregion
        
        #region PublicMethods
        public void BypassCheckCondition(PlayerStateMachine playerStateMachine) // Called via Unity Events
        {
            BypassCheckConditionWithNoInteractionEvents();
            checkInteraction?.Invoke(playerStateMachine);
        }

        public void BypassCheckConditionWithNoInteractionEvents() // Called via Unity Events
        {
            foreach (Transform child in parentTransformForToggling)
            {
                child.gameObject.SetActive(toggleToConditionMet);
            }
            SetActiveCheck(false); // Disabling further interactions after toggling once -- also saved via CaptureState in parent class
        }
        #endregion
        
        #region PrivateMethods
        private bool CheckCondition(PlayerStateMachine playerStateMachine) => condition != null && condition.Check(GetEvaluators(playerStateMachine)); 
        private IEnumerable<IPredicateEvaluator> GetEvaluators(PlayerStateMachine playerStateMachine) => playerStateMachine.GetComponentsInChildren<IPredicateEvaluator>();
        
        private void ToggleChildren(PlayerStateMachine playerStateMachine)
        {
            if (transform.childCount == 0) { return; }
            
            if (parentTransformForToggling == null) { parentTransformForToggling = transform; }

            string partyLeaderName = playerStateMachine.TryGetComponent(out Party party) ? party.GetPartyLeaderName() : null;
            partyLeaderName ??= defaultPartyLeaderName;
            if (CheckCondition(playerStateMachine))
            {
                BypassCheckCondition(playerStateMachine);
                playerStateMachine.EnterDialogue(string.Format(localizedMessageOnToggle.GetSafeLocalizedString(), partyLeaderName));
            }
            else
            {
                checkInteractionOnConditionNotMet?.Invoke(playerStateMachine);
                playerStateMachine.EnterDialogue(string.Format(localizedMessageOnConditionNotMet.GetSafeLocalizedString(), partyLeaderName));
            }
        }
        #endregion
        
        #region SaveInterface
        public override void RestoreState(SaveState saveState)
        {
            if (saveState == null) { return; }

            if (saveState.TryGetState(out bool isActive) && !isActive)
            {
                // Reset children, as condition was met on prior save
                if (parentTransformForToggling == null) { parentTransformForToggling = transform; }
                foreach (Transform child in parentTransformForToggling)
                {
                    child.gameObject.SetActive(toggleToConditionMet);
                }
                childrenStateSetBySave = true;
            }
            base.RestoreState(saveState);
        }
        #endregion
    }
}
