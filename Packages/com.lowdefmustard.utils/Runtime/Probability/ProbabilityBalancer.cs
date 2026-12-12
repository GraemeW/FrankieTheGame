using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LowDefMustard.Utils
{
    public sealed class ProbabilityBalancer<T>
    {
        // Brief:  Each value holds a credit (expected picks - actual picks) -> then rolls scale probability weight by exp(strength * credit)
        // Notes:
        //  - Strength 0 -> rolls "true" random w/ no scaling
        //  - Empty values (null / destroyed) pick nothing ~ they share one "nothing" credit
        //  - Roll never moves credits, it holds its draw as pending ~ TryCommit records it once the pick really happens
        //      - Split out such that a caller can veto a roll and reroll (each roll replaces the pending one) ~ TryRollAndCommit for callers that never veto
        //      - N.B. when recording ~ A) Repeated entries pool their weight, B) All empty values pool their weight to a "nothing" share

        // Const Tunables
        private const float _defaultStrength = 1f;
        private const float _defaultCreditCap = 2f;

        // State
        //  -- as-defined strength/creditCap
        private readonly float strength;
        private readonly float creditCap;
        //  -- credits
        private readonly Dictionary<T, float> credits = new();
        private float emptyCredit;
        //  -- pending
        private bool hasPendingRoll;
        private readonly List<IObjectProbabilityPair<T>> pendingCandidates = new();
        private T pendingValue;

        // Constructor
        public ProbabilityBalancer(float strength = _defaultStrength, float creditCap = _defaultCreditCap)
        {
            this.strength = Mathf.Max(0f, strength);
            this.creditCap = Mathf.Max(0f, creditCap);
        }

        #region PublicMethods
        public float GetCredit(T value) => ProbabilityPairExtensions.IsEmpty(value) ? emptyCredit : credits.GetValueOrDefault(value);

        public RollOutcome Roll(IEnumerable<IObjectProbabilityPair<T>> candidates, out T result)
        {
            ClearPendingRoll();
            if (candidates != null) { pendingCandidates.AddRange(candidates); }
            RollOutcome outcome = ProbabilityPairExtensions.Roll(pendingCandidates, GetBalancedWeight, out result);
            if (outcome == RollOutcome.NothingRollable) { ClearPendingRoll(); return outcome; } // No draw ~ nothing to commit

            pendingValue = result; // PickedNothing leaves result empty ~ committed as TryCommit(null)
            hasPendingRoll = true;
            return outcome;
        }

        public bool TryCommit(T value)
        {
            bool isPendingValue = hasPendingRoll && (ProbabilityPairExtensions.IsEmpty(value) ? ProbabilityPairExtensions.IsEmpty(pendingValue) : EqualityComparer<T>.Default.Equals(value, pendingValue));
            if (isPendingValue) { Record(pendingValue, pendingCandidates); }
            ClearPendingRoll();
            return isPendingValue;
        }

        public bool TryRollAndCommit(IEnumerable<IObjectProbabilityPair<T>> candidates, out T result)
        {
            RollOutcome outcome = Roll(candidates, out result);
            TryCommit(result);
            return outcome == RollOutcome.Picked;
        }

        public void Reset()
        {
            credits.Clear();
            emptyCredit = 0f;
            ClearPendingRoll();
        }
        #endregion

        #region PrivateInternalMethods
        private float GetBalancedWeight(IObjectProbabilityPair<T> pair) => pair.weight * Mathf.Exp(strength * GetCredit(pair.value));
        
        private float SettleCredit(float credit, float share, bool isPicked) => Mathf.Clamp(credit + share - (isPicked ? 1f : 0f), -creditCap, creditCap);

        private static Dictionary<T, int> ConsolidateValueWeights(IEnumerable<IObjectProbabilityPair<T>> candidates, out int emptyWeight)
        {
            var valueWeights = new Dictionary<T, int>();
            emptyWeight = 0;
            foreach (IObjectProbabilityPair<T> pair in ProbabilityPairExtensions.GetRollablePairs(candidates))
            {
                if (ProbabilityPairExtensions.IsEmpty(pair.value)) { emptyWeight += pair.weight; continue; }
                valueWeights[pair.value] = valueWeights.GetValueOrDefault(pair.value) + pair.weight;
            }
            return valueWeights;
        }
        
        internal void Record(T picked, IEnumerable<IObjectProbabilityPair<T>> candidates)
        {
            Dictionary<T, int> valueWeights = ConsolidateValueWeights(candidates, out int emptyWeight);
            bool isEmptyPick = ProbabilityPairExtensions.IsEmpty(picked);
            if (isEmptyPick ? emptyWeight == 0 : !valueWeights.ContainsKey(picked)) { return; } // Not a pick from this draw ~ nothing to balance it against

            float totalWeight = valueWeights.Values.Sum() + emptyWeight;
            EqualityComparer<T> comparer = EqualityComparer<T>.Default;
            foreach ((T value, int weight) in valueWeights)
            {
                credits[value] = SettleCredit(GetCredit(value), weight / totalWeight, !isEmptyPick && comparer.Equals(value, picked));
            }
            if (emptyWeight > 0) { emptyCredit = SettleCredit(emptyCredit, emptyWeight / totalWeight, isEmptyPick); }
        }
        
        private void ClearPendingRoll()
        {
            pendingCandidates.Clear();
            pendingValue = default;
            hasPendingRoll = false;
        }
        #endregion
    }
}
