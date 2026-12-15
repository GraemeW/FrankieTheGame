using System.Collections.Generic;
using System.Linq;

namespace LowDefMustard.Utils
{
    public static class ProbabilityPairExtensions
    {
        // Notes:
        //  - Entries w/ weight <= 0 never land
        //  - TryGetRandom returns false for null/empty entries (via IsEmpty), but note:
        //      ~ empty values keep their weight:  landing on them picks nothing (false)
        //      ~ to never land on empties, should filter them out before rolling

        // Data Structures / Delegates
        internal delegate float RollWeighting<in T>(IObjectProbabilityPair<T> pair);

        #region PublicMethods
        public static bool TryGetRandom<T>(this IEnumerable<IObjectProbabilityPair<T>> objectProbabilityPairs, out T result) => Roll(objectProbabilityPairs, pair => pair.weight, out result) == RollOutcome.Picked;
        
        public static bool TryGetRandom<T>(this IEnumerable<IObjectProbabilityPair<T>> objectProbabilityPairs, int count, out List<T> results)
        {
            // Without repeats:  once a value is picked, every entry holding it leaves the draw, so repeated entries only raise its odds
            //  - Landing on an empty value picks nothing && takes the empties out of the draw (so up to count values still get picked)
            results = new List<T>();
            List<IObjectProbabilityPair<T>> rollablePairs = GetRollablePairs(objectProbabilityPairs);
            while (results.Count < count && TryRoll(rollablePairs, pair => pair.weight, out IObjectProbabilityPair<T> landedPair))
            {
                if (IsEmpty(landedPair.value))
                {
                    rollablePairs.RemoveAll(pair => IsEmpty(pair.value));
                    continue;
                }

                T picked = landedPair.value;
                results.Add(picked);
                rollablePairs.RemoveAll(pair => EqualityComparer<T>.Default.Equals(pair.value, picked));
            }
            return results.Count > 0;
        }
        
        internal static bool IsEmpty<T>(T value) => value == null || value.Equals(null); // Empty = null or a destroyed Unity object ~ Equals catches the latter (== null misses on generic type T)
        #endregion

        #region PrivateInternalMethods
        internal static List<IObjectProbabilityPair<T>> GetRollablePairs<T>(IEnumerable<IObjectProbabilityPair<T>> objectProbabilityPairs) => objectProbabilityPairs != null ? objectProbabilityPairs.Where(pair => pair is { weight: > 0 }).ToList() : new List<IObjectProbabilityPair<T>>();
        
        internal static RollOutcome Roll<T>(IEnumerable<IObjectProbabilityPair<T>> objectProbabilityPairs, RollWeighting<T> weighting, out T result)
        {
            result = default;
            if (!TryRoll(GetRollablePairs(objectProbabilityPairs), weighting, out IObjectProbabilityPair<T> landedPair)) { return RollOutcome.NothingRollable; }
            if (IsEmpty(landedPair.value)) { return RollOutcome.PickedNothing; }

            result = landedPair.value;
            return RollOutcome.Picked;
        }

        private static bool TryRoll<T>(List<IObjectProbabilityPair<T>> rollablePairs, RollWeighting<T> weighting, out IObjectProbabilityPair<T> landedPair)
        {
            landedPair = null;
            if (rollablePairs.Count == 0) { return false; }

            float totalWeight = rollablePairs.Sum(pair => weighting(pair));
            if (totalWeight <= 0f) { return false; }
            float randomRoll = UnityEngine.Random.value * totalWeight;
            float accumulatingWeight = 0f;
            foreach (IObjectProbabilityPair<T> pair in rollablePairs)
            {
                accumulatingWeight += weighting(pair);
                if (randomRoll >= accumulatingWeight) { continue; }

                landedPair = pair;
                return true;
            }
            landedPair = rollablePairs[^1]; // N.B. Random.value is inclusive of 1 ~ i.e. a roll of exactly the total lands on the last bucket
            return true;
        }
        #endregion
    }
}
