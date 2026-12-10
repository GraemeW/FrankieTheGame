using System.Collections.Generic;
using NUnit.Framework;

namespace LowDefMustard.Utils.Tests.Editor
{
    public class PredicateConditionTests
    {
        private readonly TestObjectTracker tracker = new();
        private TestPredicate predicateA;
        private TestPredicate predicateB;

        [SetUp]
        public void SetUp()
        {
            predicateA = tracker.Create<TestPredicate>();
            predicateB = tracker.Create<TestPredicate>();
        }

        [TearDown]
        public void TearDown()
        {
            tracker.DestroyAll();
        }

        [Test]
        public void Check_NoDisjunctions_ReturnsTrue()
        {
            // AND over an empty list is vacuously true
            var condition = new PredicateCondition();

            Assert.IsTrue(condition.Check(new List<IPredicateEvaluator>()));
        }

        [Test]
        public void Check_WrapperWithNullPredicate_AlwaysPasses()
        {
            var disjunction = new PredicateCondition.Disjunction();
            disjunction.AddPredicateWrapper(new PredicateCondition.PredicateWrapper(predicate: null));
            var condition = new PredicateCondition();
            condition.AddDisjunction(disjunction);

            var evaluators = new List<IPredicateEvaluator> { new FixedResultEvaluator(false) };

            Assert.IsTrue(condition.Check(evaluators));
        }

        [Test]
        public void Check_SingleEvaluatorAgrees_NotNegated_ReturnsTrue()
        {
            var condition = BuildSingleWrapperCondition(predicateA, negate: false);
            var evaluators = new List<IPredicateEvaluator> { new FixedResultEvaluator(true) };

            Assert.IsTrue(condition.Check(evaluators));
        }

        [Test]
        public void Check_SingleEvaluatorDisagrees_NotNegated_ReturnsFalse()
        {
            var condition = BuildSingleWrapperCondition(predicateA, negate: false);
            var evaluators = new List<IPredicateEvaluator> { new FixedResultEvaluator(false) };

            Assert.IsFalse(condition.Check(evaluators));
        }

        [Test]
        public void Check_Negated_InvertsExpectedResult()
        {
            var condition = BuildSingleWrapperCondition(predicateA, negate: true);
            var evaluators = new List<IPredicateEvaluator> { new FixedResultEvaluator(false) };

            // negate=true flips the expectation - an evaluator saying "false" now passes
            Assert.IsTrue(condition.Check(evaluators));
        }

        [Test]
        public void Check_NullResultEvaluator_AbstainsRatherThanVetoes()
        {
            // A null result never equals negate (true or false), so it can never fail the check on its own - this models "no opinion" rather than "no"
            var condition = BuildSingleWrapperCondition(predicateA, negate: false);
            var evaluators = new List<IPredicateEvaluator> { new FixedResultEvaluator(null) };

            Assert.IsTrue(condition.Check(evaluators));
        }

        [Test]
        public void Check_MultipleEvaluators_AnyDissentVetoes()
        {
            var condition = BuildSingleWrapperCondition(predicateA, negate: false);
            var evaluators = new List<IPredicateEvaluator>
            {
                new FixedResultEvaluator(true),
                new FixedResultEvaluator(false), // one dissenting evaluator is enough to fail it
                new FixedResultEvaluator(true)
            };

            Assert.IsFalse(condition.Check(evaluators));
        }

        [Test]
        public void Check_Disjunction_AnyPassingWrapperIsEnough()
        {
            var disjunction = new PredicateCondition.Disjunction();
            disjunction.AddPredicateWrapper(new PredicateCondition.PredicateWrapper(predicateA));
            disjunction.AddPredicateWrapper(new PredicateCondition.PredicateWrapper(predicateB));
            var condition = new PredicateCondition();
            condition.AddDisjunction(disjunction);

            var predicateAFailsBPasses = new PerPredicateEvaluator(new Dictionary<Predicate, bool?>
            {
                { predicateA, false },
                { predicateB, true }
            });

            // OR semantics: predicateA's wrapper fails, but predicateB's wrapper passes - one passing wrapper is enough for the disjunction to pass
            Assert.IsTrue(condition.Check(new List<IPredicateEvaluator> { predicateAFailsBPasses }));

            var bothFail = new PerPredicateEvaluator(new Dictionary<Predicate, bool?>
            {
                { predicateA, false },
                { predicateB, false }
            });

            Assert.IsFalse(condition.Check(new List<IPredicateEvaluator> { bothFail }));
        }

        [Test]
        public void Check_MultipleDisjunctions_AllMustPass()
        {
            var passingDisjunction = new PredicateCondition.Disjunction();
            passingDisjunction.AddPredicateWrapper(new PredicateCondition.PredicateWrapper(predicateA));
            var failingDisjunction = new PredicateCondition.Disjunction();
            failingDisjunction.AddPredicateWrapper(new PredicateCondition.PredicateWrapper(predicateB));

            var condition = new PredicateCondition();
            condition.AddDisjunction(passingDisjunction);
            condition.AddDisjunction(failingDisjunction);

            // A single evaluator that returns true only matters if it's asked - here it  answers true for every predicate
            // --> passingDisjunction passes and failingDisjunction also passes, making the AND as a whole pass
            var alwaysTrueEvaluator = new FixedResultEvaluator(true);
            Assert.IsTrue(condition.Check(new List<IPredicateEvaluator> { alwaysTrueEvaluator }));

            // AND semantics: a single failing disjunction fails the whole condition
            var alwaysFalseEvaluator = new FixedResultEvaluator(false);
            Assert.IsFalse(condition.Check(new List<IPredicateEvaluator> { alwaysFalseEvaluator }));
        }

        [Test]
        public void GetDisjunctions_And_GetPredicateWrappers_ReflectAddedEntries()
        {
            var disjunction = new PredicateCondition.Disjunction();
            var wrapper = new PredicateCondition.PredicateWrapper(predicateA, negate: true);
            disjunction.AddPredicateWrapper(wrapper);
            var condition = new PredicateCondition();
            condition.AddDisjunction(disjunction);

            Assert.AreEqual(1, condition.GetDisjunctions().Count);
            Assert.AreEqual(1, disjunction.GetPredicateWrappers().Count);
            Assert.AreSame(predicateA, wrapper.GetPredicate());
            Assert.IsTrue(wrapper.GetNegate());
        }

        [Test]
        public void GetPredicates_AcrossDisjunctions_ReturnsEachNonNullPredicate()
        {
            var first = new PredicateCondition.Disjunction();
            first.AddPredicateWrapper(new PredicateCondition.PredicateWrapper(predicateA));
            first.AddPredicateWrapper(new PredicateCondition.PredicateWrapper(null));
            var second = new PredicateCondition.Disjunction();
            second.AddPredicateWrapper(new PredicateCondition.PredicateWrapper(predicateB, negate: true));
            second.AddPredicateWrapper(null);
            var condition = new PredicateCondition();
            condition.AddDisjunction(first);
            condition.AddDisjunction(null);
            condition.AddDisjunction(second);

            CollectionAssert.AreEqual(new Predicate[] { predicateA, predicateB }, condition.GetPredicates());
        }

        [Test]
        public void GetPredicates_NoDisjunctions_ReturnsEmpty()
        {
            CollectionAssert.IsEmpty(new PredicateCondition().GetPredicates());
        }

        private static PredicateCondition BuildSingleWrapperCondition(Predicate predicate, bool negate)
        {
            var disjunction = new PredicateCondition.Disjunction();
            disjunction.AddPredicateWrapper(new PredicateCondition.PredicateWrapper(predicate, negate));
            var condition = new PredicateCondition();
            condition.AddDisjunction(disjunction);
            return condition;
        }
    }
}
