using System.Collections.Generic;
using System.Linq;

namespace LowDefMustard.Utils.Tests
{
    public static class PredicateConditionBuilder
    {
        // Shorthand test convenience condition builder functions
        //  - When / WhenAll: AND of single-predicate disjunctions
        //  - WhenAny: one disjunction (OR) of predicates
        
        public static PredicateCondition When(Predicate predicate, bool negate = false) => WhenAll(new[] { (predicate, negate) });
        public static PredicateCondition WhenAll(params Predicate[] predicates) => WhenAll(predicates.Select(predicate => (predicate, false)));

        public static PredicateCondition WhenAll(IEnumerable<(Predicate predicate, bool negate)> predicates)
        {
            var condition = new PredicateCondition();
            foreach ((Predicate predicate, bool negate) in predicates)
            {
                var disjunction = new PredicateCondition.Disjunction();
                disjunction.AddPredicateWrapper(new PredicateCondition.PredicateWrapper(predicate, negate));
                condition.AddDisjunction(disjunction);
            }
            return condition;
        }

        public static PredicateCondition WhenAny(params Predicate[] predicates)
        {
            var disjunction = new PredicateCondition.Disjunction();
            foreach (Predicate predicate in predicates) { disjunction.AddPredicateWrapper(new PredicateCondition.PredicateWrapper(predicate)); }
            var condition = new PredicateCondition();
            condition.AddDisjunction(disjunction);
            return condition;
        }
    }
}
