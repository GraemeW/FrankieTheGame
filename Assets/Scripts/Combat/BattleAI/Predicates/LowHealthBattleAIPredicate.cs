using System.Collections.Generic;
using UnityEngine;

namespace Frankie.Combat
{
    [CreateAssetMenu(fileName = "New Low Health Predicate", menuName = "Combat/BattleAI/Predicates/LowHealth", order = 27)]
    public class LowHealthBattleAIPredicate : BattleAIPredicate
    {
        [SerializeField][Tooltip("Enable for allies, disable for foes")] private bool checkAllies = true;
        [SerializeField] private float minHP = 30f;
        [SerializeField] private bool skipIfDead = true;
        [SerializeField][Tooltip("Enable:  all party members must hit minHP criteria")] private bool requireAllPartyMembers = false;

        public override bool? Evaluate(BattleAI battleAI)
        {
            bool criteriaMet = false;
            bool partyCriteria = true;
            List<BattleEntity> checkParticipants = checkAllies ? battleAI.GetLocalAllies() : battleAI.GetLocalFoes();

            foreach (BattleEntity battleEntity in checkParticipants)
            {
                if (battleEntity == null) { continue; } 
                if (skipIfDead && battleEntity.combatParticipant.IsDead()) { continue; }
                
                if (battleEntity.combatParticipant.GetHP() <= minHP)
                {
                    if (requireAllPartyMembers) { continue; }
                    criteriaMet = true; 
                    break;
                }
                partyCriteria = false;
            }
            if (requireAllPartyMembers && partyCriteria) { criteriaMet = true; }

            return criteriaMet;
        }
    }
}
