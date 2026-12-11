using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Saving;
using LowDefMustard.Utils;

namespace Frankie.Stats
{
    public class BaseStats : MonoBehaviour, ISaveable<BaseStatsSaveData>, IPredicateEvaluator
    {
        // See:  Progression for behaviour detail
        // Progression defines 1) Stats at level 1 --> pulled to the active stat sheet, which is what is saved
        // 2)  Modifiers used as basis for subsequent levels --> multiplied out by a random factor, and then added to active stat sheet

        // Tunables
        [Header("Parameters")]
        [SerializeField] private CharacterProperties characterProperties;
        [SerializeField] private bool levelUpOnInstantiation = false;
        [SerializeField][Tooltip("Default true for PCs, false for NPCs")] private bool saveBaseStats = true;
        [Header("Hookups")]
        [SerializeField] private Progression progression;

        // Editor Field References
        internal const string characterPropertiesField = nameof(characterProperties);
        internal const string progressionField = nameof(progression);

        // Static/Const Parameters
        private const int _defaultLevelForNoCharacterProperties = 1;
        [NoAutoStaticsCleanup] private static readonly Stat[] _nonModifyingStats = { Stat.InitialLevel, Stat.ExperienceReward, Stat.ExperienceToLevelUp };
        
        // State
        private bool isCharacterPropertiesConfigured = false;
        private LazyValue<int> currentLevel;
        private Dictionary<Stat, float> activeStatSheet;

        // Events
        public event Action<BaseStats, int, Dictionary<Stat, float>> onLevelUp;

        #region Static
        // Subset enum for those equipment (e.g.) should not touch
        public static Stat[] GetNonModifyingStats() => _nonModifyingStats;
        
        public static bool GetStatForCalculatedStat(CalculatedStat calculatedStat, out Stat stat) => CalculatedStats.GetStatModifier(calculatedStat, out stat);

        public static float GetCalculatedStat(CalculatedStat calculatedStat, int level, float statValue, int opponentLevel, float opponentStatValue)
        {
            return CalculatedStats.GetCalculatedStat(calculatedStat, level, statValue, opponentLevel, opponentStatValue);
        }
        #endregion

        #region UnityMethods
        private void Awake()
        {
            if (characterProperties != null) { isCharacterPropertiesConfigured = true; }
            currentLevel = new LazyValue<int>(GetInitialLevel);
        }

        private void Start()
        {
            currentLevel.ForceInit();
        }
        #endregion

        #region PublicGetters
        public CharacterProperties GetCharacterProperties() => characterProperties;
        public int GetLevel() => currentLevel.value;
        public bool CanLevelUp() => GetLevel() <= Progression.GetMaxLevel();

        public float GetStat(Stat stat)
        {
            if (!isCharacterPropertiesConfigured) { return 0f; }
            return GetBaseStat(stat) + GetAdditiveModifiers(stat);   
        }
        private float GetBaseStat(Stat stat)
        {
            BuildActiveStatSheetIfNull();
            return activeStatSheet.TryGetValue(stat, out var baseStat) ? baseStat : progression.GetStat(stat, characterProperties);
        }
        
        public float GetCalculatedStat(CalculatedStat calculatedStat)
        {
            if (!isCharacterPropertiesConfigured) { return 1f; }
            if (!CalculatedStats.GetStatModifier(calculatedStat, out Stat statModifier)) return 1f;
            
            float stat = GetStat(statModifier);
            return CalculatedStats.GetCalculatedStat(calculatedStat, GetLevel(), stat);
        }

        public Dictionary<Stat, float> GetActiveStatSheet() => activeStatSheet; // NOTE:  Does NOT contain modifiers

        public bool IsInParty(out Party party)
        {
            party = null;
            if (transform.parent == null) { return false; }
            party = transform.parent.GetComponentInParent<Party>();
            return party != null;
        }

        public void TrySetToPartyLeader()
        {
            if (!IsInParty(out Party party)) { return; }
            party.SetPartyLeader(this);
        }
        
        public Dictionary<Stat, float> ManualGetBaseStatSheet()
        {
            if (progression == null || characterProperties == null || !progression.HasProgression(characterProperties)) { return new Dictionary<Stat, float>(); }
            
            Dictionary<Stat, float> baseStatSheet = progression.GetStatSheet(characterProperties);
            baseStatSheet ??= new Dictionary<Stat, float>();
            return baseStatSheet;
        }
        
        public Dictionary<Stat, float> ManualGetLevelUpSheet(int manualLevel, Dictionary<Stat, float> manualStatSheet)
        {
            if (progression == null || characterProperties == null || !progression.HasProgression(characterProperties)) { return new Dictionary<Stat, float>(); }
            manualStatSheet ??= new Dictionary<Stat, float>();

            Dictionary<Stat, float> levelUpSheet = progression.GetLevelUpSheet(characterProperties, manualLevel, manualStatSheet);
            levelUpSheet ??= new Dictionary<Stat, float>();
            return levelUpSheet;
        }

        public bool ManualTryGetDefaultStat(Stat stat, out float statValue)
        {
            statValue = 0f;
            if (progression == null || characterProperties == null || !progression.HasProgression(characterProperties)) { return false; }
            Dictionary<Stat, float> statSheet = progression.GetStatSheet(characterProperties);
            return statSheet.TryGetValue(stat, out statValue);
        }
        #endregion

        #region PublicFunctional
        public void OverrideLevel(int level)
        {
            currentLevel.value = level;
        }

        public void SetActiveStatSheet(Dictionary<Stat, float> setActiveStatSheet)
        {
            activeStatSheet = setActiveStatSheet;
        }

        public void AdjustStat(Stat stat, float value)
        {
            BuildActiveStatSheetIfNull();
            activeStatSheet[stat] += value;
        }

        public void IncrementLevel()
        {
            if (currentLevel.value >= Progression.GetMaxLevel()) { return; }
            currentLevel.value++;
            
            if (characterProperties == null || !characterProperties.ShouldIncrementsStatsOnLevelUp()) { return; }
            Dictionary<Stat, float> levelUpSheet = IncrementStatsOnLevelUp();
            onLevelUp?.Invoke(this, GetLevel(), levelUpSheet);
        }
        #endregion

        #region PrivateMethods
        private void BuildActiveStatSheetIfNull()
        {
            if (activeStatSheet != null) { return; }
            activeStatSheet = progression.GetStatSheet(characterProperties);
            
            if (!levelUpOnInstantiation) return;
            currentLevel.value = 1;
            for (int i = 1; i < GetInitialLevel(); i++)
            {
                IncrementLevel();
            }
        }

        private int GetInitialLevel()
        {
            if (characterProperties == null || !progression.HasProgression(characterProperties)) { return _defaultLevelForNoCharacterProperties; }
            return Mathf.RoundToInt(progression.GetStat(Stat.InitialLevel, characterProperties));
        }

        private float GetAdditiveModifiers(Stat stat)
        {
            var modifierProviders = GetComponents<IModifierProvider>();
            return modifierProviders.SelectMany(modifierProvider => modifierProvider.GetAdditiveModifiers(stat)).Sum();
        }

        private Dictionary<Stat, float> IncrementStatsOnLevelUp()
        {
            Dictionary<Stat, float> levelUpSheet = progression.GetLevelUpSheet(characterProperties, GetLevel(), activeStatSheet);
            foreach ((Stat stat, float statIncrement) in levelUpSheet)
            {
                if (!activeStatSheet.ContainsKey(stat)) { continue; }
                activeStatSheet[stat] += statIncrement;
            }
            return levelUpSheet;
        }
        #endregion

        #region PredicateInterface
        public bool? Evaluate(Predicate predicate)
        {
            var predicateCombatParticipant = predicate as PredicateBaseStats;
            return predicateCombatParticipant != null ? predicateCombatParticipant.Evaluate(this) : null;
        }
        #endregion
        
        #region SaveInterface
        public bool IsCorePlayerState() => true;
        public LoadPriority GetLoadPriority() => LoadPriority.ObjectProperty;

        public SaveState CaptureState()
        {
            if (!saveBaseStats) { return null; }
            currentLevel ??= new LazyValue<int>(GetInitialLevel);
            var baseStatsSaveData = new BaseStatsSaveData(currentLevel.value, activeStatSheet);
            var saveState = new SaveState(GetLoadPriority(), baseStatsSaveData);
            return saveState;
        }

        public void RestoreState(SaveState saveState)
        {
            if (!saveBaseStats) { return; }
            if (saveState == null || !saveState.TryGetState(out BaseStatsSaveData baseStatsSaveData)) { return; }

            currentLevel ??= new LazyValue<int>(GetInitialLevel);
            currentLevel.value = baseStatsSaveData.level;
            activeStatSheet = baseStatsSaveData.statSheet;
        }
        
        public SaveState ManualGetStateFromData(BaseStatsSaveData data) => new(GetLoadPriority(), data);
        
        public bool TryManualGetDataFromState(SaveState saveState, out BaseStatsSaveData baseStatsSaveData)
        {
            baseStatsSaveData = null;
            if (!saveBaseStats) { return false; }
            if (progression == null || characterProperties == null || !progression.HasProgression(characterProperties)) { return false; }
            
            // Save Found Pass Back
            if (saveState != null && saveState.TryGetState(out baseStatsSaveData) &&  baseStatsSaveData.statSheet != null) { return true; }
            
            // Default Pass Back
            Dictionary<Stat, float> statSheet = progression.GetStatSheet(characterProperties);
            int initialLevel = statSheet.TryGetValue(Stat.InitialLevel, out var value) ? (int)value : 1;
            baseStatsSaveData = new BaseStatsSaveData(initialLevel, statSheet);
            return true;
        }
        #endregion
    }
}
