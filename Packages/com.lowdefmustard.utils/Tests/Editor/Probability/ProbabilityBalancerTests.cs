using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace LowDefMustard.Utils.Tests.Editor
{
    public class ProbabilityBalancerTests
    {
        // Tested:
        //  - Record - picked value loses (1 - share), other candidates gain their share, credits sum to zero, only candidates move, cap clamps, repeated entries pool weight
        //  - Record - ignores a pick outside the draw (incl. an empty pick w/o an empty entry), zero-weight candidates
        //  - Record - empty entries hold one "nothing" share + credit (null and destroyed alike), a pick-nothing moves credits like any pick
        //  - Roll - never moves credits, strength 0 rolls exactly as TryGetRandom, credit pulls rolls toward values behind their share, nothing rollable, empty values pick nothing
        //  - TryCommit - records the pending roll's draw, other values / no pending roll record nothing, a reroll replaces the pending roll, pick-nothing commits as null
        //  - TryRollAndCommit - records its own roll, incl. a pick-nothing roll
        //  - Reset - clears credits (incl. the nothing credit) and the pending roll
        //  - Seeded statistics - long-run share holds, far fewer 3-in-a-row streaks than pure random

        // Const Tunables
        private const float _tolerance = 0.0001f;
        private const int _seed = 12345;

        // State
        private readonly TestObjectTracker tracker = new();
        private Random.State savedRandomState;

        #region Setup
        [SetUp]
        public void SetUp() => savedRandomState = Random.state;

        [TearDown]
        public void TearDown()
        {
            tracker.DestroyAll();
            Random.state = savedRandomState;
        }
        #endregion

        #region Helpers
        private static List<IObjectProbabilityPair<string>> Pairs(params (string value, int weight)[] entries) => entries.Select(entry => (IObjectProbabilityPair<string>)new ObjectProbabilityPair<string>(entry.value, entry.weight)).ToList();

        private static void AssertCredits(ProbabilityBalancer<string> balancer, params (string value, float credit)[] expected)
        {
            foreach ((string value, float credit) in expected) { Assert.AreEqual(credit, balancer.GetCredit(value), _tolerance, value); }
        }

        private static int CountTripleStreaks(System.Func<string> pick, string watched, int battles, int turns)
        {
            int battlesWithTriple = 0;
            for (int battle = 0; battle < battles; battle++)
            {
                int streak = 0;
                bool hasTriple = false;
                for (int turn = 0; turn < turns; turn++)
                {
                    streak = pick() == watched ? streak + 1 : 0;
                    hasTriple |= streak >= 3;
                }
                if (hasTriple) { battlesWithTriple++; }
            }
            return battlesWithTriple;
        }
        #endregion

        #region Tests
        [Test]
        public void Record_EqualWeights_PickedLosesOthersGainShare()
        {
            var balancer = new ProbabilityBalancer<string>();

            balancer.Record("a", Pairs(("a", 1), ("b", 1), ("c", 1), ("d", 1)));

            AssertCredits(balancer, ("a", -0.75f), ("b", 0.25f), ("c", 0.25f), ("d", 0.25f));
        }

        [Test]
        public void Record_UnequalWeights_CreditsSumToZero()
        {
            var balancer = new ProbabilityBalancer<string>();
            List<IObjectProbabilityPair<string>> pairs = Pairs(("common", 6), ("mid", 3), ("rare", 1));

            balancer.Record("rare", pairs);
            balancer.Record("common", pairs);

            AssertCredits(balancer, ("common", 0.2f), ("mid", 0.6f), ("rare", -0.8f));
            Assert.AreEqual(0f, new[] { "common", "mid", "rare" }.Sum(balancer.GetCredit), _tolerance);
        }

        [Test]
        public void Record_ValueOutsideCandidates_KeepsItsCredit()
        {
            var balancer = new ProbabilityBalancer<string>();
            balancer.Record("a", Pairs(("a", 1), ("b", 1)));

            balancer.Record("b", Pairs(("b", 1), ("c", 1)));

            AssertCredits(balancer, ("a", -0.5f), ("b", 0f), ("c", 0.5f));
        }

        [Test]
        public void Record_RepeatedPicks_ClampedToCap()
        {
            var balancer = new ProbabilityBalancer<string>(creditCap: 0.6f);

            for (int i = 0; i < 3; i++) { balancer.Record("a", Pairs(("a", 1), ("b", 1))); }

            AssertCredits(balancer, ("a", -0.6f), ("b", 0.6f));
        }

        [Test]
        public void Record_RepeatedEntries_PoolTheirWeight()
        {
            var balancer = new ProbabilityBalancer<string>();

            balancer.Record("b", Pairs(("a", 1), ("a", 1), ("b", 2)));

            AssertCredits(balancer, ("a", 0.5f), ("b", -0.5f));
        }

        [Test]
        public void Record_EmptyCandidates_HoldNothingShare()
        {
            var balancer = new ProbabilityBalancer<string>();

            balancer.Record("a", Pairs(("a", 1), ("zero", 0), (null, 2), ("b", 1)));

            AssertCredits(balancer, ("a", -0.75f), ("zero", 0f), (null, 0.5f), ("b", 0.25f));
        }

        [Test]
        public void Record_NothingPick_MovesCreditsLikeAnyPick()
        {
            var balancer = new ProbabilityBalancer<string>();

            balancer.Record(null, Pairs((null, 1), ("a", 1), ("b", 2)));

            AssertCredits(balancer, (null, -0.75f), ("a", 0.25f), ("b", 0.5f));
        }

        [Test]
        public void Record_NullAndDestroyedValues_ShareOneNothingCredit()
        {
            // Pool their weight (1 + 1 of 4) as one outcome, matching TryGetRandom(count)
            var destroyed = tracker.Create<ScriptableObject>();
            var kept = tracker.Create<ScriptableObject>();
            Object.DestroyImmediate(destroyed);
            var pairs = new List<IObjectProbabilityPair<ScriptableObject>> { new ObjectProbabilityPair<ScriptableObject>(null, 1), new ObjectProbabilityPair<ScriptableObject>(destroyed, 1), new ObjectProbabilityPair<ScriptableObject>(kept, 2) };
            var balancer = new ProbabilityBalancer<ScriptableObject>();

            balancer.Record(destroyed, pairs);

            Assert.AreEqual(-0.5f, balancer.GetCredit(null), _tolerance);
            Assert.AreEqual(-0.5f, balancer.GetCredit(destroyed), _tolerance);
            Assert.AreEqual(0.5f, balancer.GetCredit(kept), _tolerance);
        }

        [Test]
        public void Record_PickOutsideDrawOrEmpty_ChangesNothing()
        {
            var balancer = new ProbabilityBalancer<string>();
            List<IObjectProbabilityPair<string>> pairs = Pairs(("a", 1), ("b", 1));

            balancer.Record("elsewhere", pairs);
            balancer.Record(null, pairs); // No empty entry in this draw ~ so not a pick from it
            balancer.Record("a", null);

            AssertCredits(balancer, ("a", 0f), ("b", 0f), ("elsewhere", 0f));
        }

        [Test]
        public void Reset_ClearsCredits()
        {
            var balancer = new ProbabilityBalancer<string>();
            balancer.Record("a", Pairs(("a", 1), (null, 1)));
            balancer.Roll(Pairs(("a", 1)), out string _);

            balancer.Reset();

            AssertCredits(balancer, ("a", 0f), (null, 0f));
            Assert.IsFalse(balancer.TryCommit("a"));
        }

        [Test]
        public void Roll_NeverMovesCredits()
        {
            var balancer = new ProbabilityBalancer<string>();
            List<IObjectProbabilityPair<string>> pairs = Pairs(("a", 1), ("b", 1));
            balancer.Record("a", pairs);

            // Check per roll ~ a wrongly recorded pick could otherwise be undone by a later one (e.g. b then a)
            for (int i = 0; i < 20; i++)
            {
                Assert.AreEqual(RollOutcome.Picked, balancer.Roll(pairs, out string _));
                AssertCredits(balancer, ("a", -0.5f), ("b", 0.5f));
            }
        }

        [Test]
        public void Roll_StrengthZero_RollsExactlyAsTryGetRandom()
        {
            var balancer = new ProbabilityBalancer<string>(0f);
            List<IObjectProbabilityPair<string>> pairs = Pairs(("a", 3), ("b", 2), ("c", 1));
            balancer.Record("a", pairs); // Credit is held but has no pull at strength 0

            Random.InitState(_seed);
            List<string> plainRolls = Enumerable.Range(0, 100).Select(_ => pairs.TryGetRandom(out string result) ? result : null).ToList();
            Random.InitState(_seed);
            List<string> balancedRolls = Enumerable.Range(0, 100).Select(_ => balancer.Roll(pairs, out string result) == RollOutcome.Picked ? result : null).ToList();

            CollectionAssert.AreEqual(plainRolls, balancedRolls);
        }

        [Test]
        public void Roll_ValueBehindItsShare_FavouredByCredit()
        {
            // Credits a -0.5 / b +0.5 at strength 5 ~ b's weight is e^5 ≈ 148x a's (≈ 99.3%)
            Random.InitState(_seed);
            var balancer = new ProbabilityBalancer<string>(5f);
            List<IObjectProbabilityPair<string>> pairs = Pairs(("a", 1), ("b", 1));
            balancer.Record("a", pairs);

            int bCount = Enumerable.Range(0, 500).Count(_ => balancer.Roll(pairs, out string result) == RollOutcome.Picked && result == "b");

            Assert.That(bCount / 500f, Is.GreaterThan(0.95f));
        }

        [Test]
        public void Roll_NothingRollable_ReturnsNothingRollableAndDefault()
        {
            var balancer = new ProbabilityBalancer<string>();

            Assert.AreEqual(RollOutcome.NothingRollable, balancer.Roll(Pairs(), out string emptyResult));
            Assert.IsNull(emptyResult);
            Assert.AreEqual(RollOutcome.NothingRollable, balancer.Roll(Pairs(("a", 0), ("b", -2)), out string unusableResult));
            Assert.IsNull(unusableResult);
            Assert.AreEqual(RollOutcome.NothingRollable, balancer.Roll(null, out string nullResult));
            Assert.IsNull(nullResult);
        }

        [Test]
        public void Roll_EmptyValue_KeepsItsWeightAndPicksNothing()
        {
            Random.InitState(_seed);
            var balancer = new ProbabilityBalancer<string>();
            List<IObjectProbabilityPair<string>> pairs = Pairs((null, 50), ("kept", 50));

            int nothingCount = 0;
            const int trials = 1000;
            for (int i = 0; i < trials; i++)
            {
                RollOutcome outcome = balancer.Roll(pairs, out string result);
                if (outcome == RollOutcome.Picked) { Assert.AreEqual("kept", result); continue; }
                Assert.AreEqual(RollOutcome.PickedNothing, outcome);
                Assert.IsNull(result);
                nothingCount++;
            }

            Assert.That((float)nothingCount / trials, Is.InRange(0.4f, 0.6f));
        }

        [Test]
        public void TryCommit_PendingRoll_RecordsItsDraw()
        {
            var balancer = new ProbabilityBalancer<string>();
            Assert.AreEqual(RollOutcome.Picked, balancer.Roll(Pairs(("a", 1), ("b", 1)), out string result));

            Assert.IsTrue(balancer.TryCommit(result));

            string other = result == "a" ? "b" : "a";
            AssertCredits(balancer, (result, -0.5f), (other, 0.5f));
        }

        [Test]
        public void TryCommit_OtherValue_RecordsNothingAndDropsPendingRoll()
        {
            var balancer = new ProbabilityBalancer<string>();
            balancer.Roll(Pairs(("a", 1), ("b", 1)), out string result);
            string other = result == "a" ? "b" : "a";

            Assert.IsFalse(balancer.TryCommit(other));
            Assert.IsFalse(balancer.TryCommit(result)); // Already dropped

            AssertCredits(balancer, ("a", 0f), ("b", 0f));
        }

        [Test]
        public void TryCommit_AfterReroll_RecordsOnlyTheLatestRoll()
        {
            // Veto + reroll ~ the first roll's draw (incl. a) never settles
            var balancer = new ProbabilityBalancer<string>();
            balancer.Roll(Pairs(("a", 1), ("b", 1)), out string _);
            balancer.Roll(Pairs(("b", 1), ("c", 1)), out string result);

            Assert.IsTrue(balancer.TryCommit(result));

            string other = result == "b" ? "c" : "b";
            AssertCredits(balancer, ("a", 0f), (result, -0.5f), (other, 0.5f));
        }

        [Test]
        public void TryCommit_NothingPending_ReturnsFalse()
        {
            var balancer = new ProbabilityBalancer<string>();
            Assert.IsFalse(balancer.TryCommit("a"));
            Assert.IsFalse(balancer.TryCommit(null));

            Assert.AreEqual(RollOutcome.NothingRollable, balancer.Roll(Pairs(("a", 0)), out string _)); // No draw ~ holds no roll
            Assert.IsFalse(balancer.TryCommit(null));
        }

        [Test]
        public void TryCommit_PickNothingRoll_CommittedAsNull()
        {
            var balancer = new ProbabilityBalancer<string>();
            RandomRollPinner.Pin(0.5f, below: true);
            Assert.AreEqual(RollOutcome.PickedNothing, balancer.Roll(Pairs((null, 1), ("a", 1)), out string _));

            Assert.IsTrue(balancer.TryCommit(null));

            AssertCredits(balancer, (null, -0.5f), ("a", 0.5f));
        }

        [Test]
        public void TryRollAndCommit_RecordsItsOwnRoll()
        {
            var balancer = new ProbabilityBalancer<string>();

            Assert.IsTrue(balancer.TryRollAndCommit(Pairs(("a", 1), ("b", 1)), out string result));

            string other = result == "a" ? "b" : "a";
            AssertCredits(balancer, (result, -0.5f), (other, 0.5f));
        }

        [Test]
        public void TryRollAndCommit_NothingRoll_Recorded()
        {
            var balancer = new ProbabilityBalancer<string>();
            RandomRollPinner.Pin(0.5f, below: true);

            Assert.IsFalse(balancer.TryRollAndCommit(Pairs((null, 1), ("a", 1)), out string result));

            Assert.IsNull(result);
            AssertCredits(balancer, (null, -0.5f), ("a", 0.5f));
        }

        [Test]
        public void TryRollAndCommit_OverManyPicks_KeepsDesignedShare()
        {
            Random.InitState(_seed);
            var balancer = new ProbabilityBalancer<string>();
            List<IObjectProbabilityPair<string>> pairs = Pairs(("common", 6), ("mid", 3), ("rare", 1));

            const int picks = 3000;
            int rareCount = Enumerable.Range(0, picks).Count(_ => balancer.TryRollAndCommit(pairs, out string result) && result == "rare");

            Assert.That((float)rareCount / picks, Is.InRange(0.095f, 0.105f));
        }

        [Test]
        public void TryRollAndCommit_ShortBattles_FarFewerStreaksThanPureRandom()
        {
            // 4 equal skills, 10 turns per battle:  pure random puts 3 of one skill in a row in ~10% of battles, strength 3 in ~0.2%
            const int battles = 500;
            const int turns = 10;
            List<IObjectProbabilityPair<string>> pairs = Pairs(("a", 1), ("b", 1), ("c", 1), ("heavy", 1));

            Random.InitState(_seed);
            int pureStreaks = CountTripleStreaks(() => pairs.TryGetRandom(out string result) ? result : null, "heavy", battles, turns);

            Random.InitState(_seed);
            var balancer = new ProbabilityBalancer<string>(3f);
            int turnIndex = 0;
            int balancedStreaks = CountTripleStreaks(() =>
            {
                if (turnIndex++ % turns == 0) { balancer.Reset(); } // Fresh history per battle
                return balancer.TryRollAndCommit(pairs, out string result) ? result : null;
            }, "heavy", battles, turns);

            Assert.That(pureStreaks, Is.GreaterThan(20), "sanity:  pure random should streak in this setup");
            Assert.That(balancedStreaks, Is.LessThan(pureStreaks / 5));
        }
        #endregion
    }
}
