using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using LowDefMustard.Rendering;
using Frankie.Combat.UI;

namespace Frankie.Combat
{
    [CreateAssetMenu(fileName = "New Spawn Battle Effect", menuName = "Combat/BattleActions/Spawn Effects/Spawn Battle Effect", order = 26)]
    public class SpawnBattleEffect : EffectStrategy
    {
        // Note:
        //  - The recipe sets the material + placement (a BattleEffectRecipe for the BattleEffect shader, a CustomMaterialRecipe for any other material)

        // Tunables
        [SerializeField] private SpawnEffectRecipe effectRecipe;
        [SerializeField][BattleEffectTintRecipeField(nameof(effectRecipe))] private BattleEffectTint effectTint = new();
        [SerializeField][Min(0f)] private float delayAfterSeconds = 0.5f;
        [SerializeField][Tooltip("Set to min to never destroy")][Min(0f)] private float destroyAfterSeconds = 2.0f;

        // Public Methods
        public override IEnumerator StartEffect(CombatParticipant sender, IList<BattleEntity> recipients, DamageType damageType)
        {
            if (effectRecipe == null || effectRecipe.GetMaterial() == null) { yield break; }
            
            BattleUI battleUI = BattleUI.FindBattleUI();
            BattleStage battleStage = battleUI != null ? battleUI.GetBattleStage() : null;
            if (battleStage == null) { yield break; }

            switch (effectRecipe.GetPlacement())
            {
                case BattleEffectPlacement.FullScreen:
                    battleStage.SpawnFullScreenEffect(effectRecipe, effectTint, destroyAfterSeconds);
                    break;
                case BattleEffectPlacement.Row:
                    foreach (BattleRow row in GetEnemyRows(recipients)) { battleStage.SpawnRowEffect(row, effectRecipe, effectTint, destroyAfterSeconds); }
                    if (HasPartyRecipient(recipients)) { battleStage.SpawnPartyRowEffect(effectRecipe, effectTint, destroyAfterSeconds); }
                    break;
                case BattleEffectPlacement.Slide:
                default:
                    if (recipients == null) { break; }
                    foreach (BattleEntity recipient in recipients) { battleStage.SpawnEffect(recipient, effectRecipe, effectTint, destroyAfterSeconds); }
                    break;
            }
            yield return new WaitForSeconds(Mathf.Max(delayAfterSeconds, 0f));
        }

        // Private Methods
        private static bool HasPartyRecipient(IList<BattleEntity> recipients) => recipients != null && recipients.Any(recipient => recipient is { isCharacter: true });
        
        private static HashSet<BattleRow> GetEnemyRows(IList<BattleEntity> recipients)
        {
            // Note:  Party members skipped (they're not actually on a battle row, despite defaulting to Middle) ~ they share one party row instead
            var rows = new HashSet<BattleRow>();
            if (recipients == null) { return rows; }
            foreach (BattleEntity recipient in recipients)
            {
                if (recipient is { isCharacter: false }) { rows.Add(recipient.row); }
            }
            return rows;
        }
    }
}
