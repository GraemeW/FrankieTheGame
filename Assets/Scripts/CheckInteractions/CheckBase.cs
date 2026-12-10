using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization.Tables;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Control;
using LowDefMustard.Saving;
using Frankie.Core;
using Frankie.Stats;
using Frankie.Utils.Localization;

namespace Frankie.Control
{
    [ExecuteInEditMode]
    public abstract class CheckBase : MonoBehaviour, IRaycastable, ISaveable<bool>, ILocalizable
    {
        // Tunables
        [SerializeField] protected bool overrideDefaultInteractionDistance = false;
        [SerializeField] protected float interactionDistance = 0.3f;
        
        // Localization Parameters
        public LocalizationTableType localizationTableType { get; } = LocalizationTableType.ChecksWorldObjects;
        public virtual List<TableEntryReference> GetLocalizationEntries() => new();

        // State
        private bool activeCheck = true;

        // Static + Const
        private const string _defaultLayerMask = "Interactable";
        private const string _inactiveLayerMask = "Ignore Raycast";
        [NoAutoStaticsCleanup] public static string defaultPartyLeaderName { get; private set; } = "Frankie";
        public static string GetCheckObjectName(Transform transform)
        {
            if (transform.parent == null) { return transform.TryGetComponent(out BaseStats baseStats) ? CharacterProperties.GetCharacterDisplayName(baseStats) : transform.name; }
            return transform.parent.TryGetComponent(out BaseStats parentBaseStats) ? CharacterProperties.GetCharacterDisplayName(parentBaseStats) : transform.parent.name;
        }


        protected virtual void OnDestroy()
        {
            ILocalizable.TriggerOnDestroy(this);
        }
        
        protected bool IsInRange(PlayerController playerController)
        {
            return activeCheck && IRaycastable.CheckDistance(gameObject, transform.position, playerController, overrideDefaultInteractionDistance, interactionDistance);
        }
        
        public void SetActiveCheck(bool enable) // Called via Unity Events
        {
            activeCheck = enable;
            gameObject.layer = LayerMask.NameToLayer(enable ? _defaultLayerMask : _inactiveLayerMask);
        }
        
        #region RaycastableInterface
        public virtual CursorType GetCursorType() => CursorType.Check;

        public abstract bool HandleRaycast(PlayerStateMachine playerStateMachine, PlayerController playerController, ControllerInputType inputType, ControllerInputType matchType);
        #endregion

        #region SaveInterface
        public LoadPriority GetLoadPriority() => LoadPriority.ObjectProperty;

        public virtual SaveState CaptureState() => ManualGetStateFromData(activeCheck);

        public virtual void RestoreState(SaveState saveState)
        {
            TryManualGetDataFromState(saveState, out bool value);
            SetActiveCheck(value);
        }
        #endregion

        public SaveState ManualGetStateFromData(bool data) => new(GetLoadPriority(), data);

        public bool TryManualGetDataFromState(SaveState saveState, out bool value)
        {
            if (saveState != null && saveState.TryGetState(out value)) { return true; }
            value = activeCheck;
            return true;
        }
    }
}
