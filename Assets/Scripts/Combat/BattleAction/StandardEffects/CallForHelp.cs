using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using LowDefMustard.Utils;
using Frankie.Combat.Spawner;
using Frankie.Control;
using Frankie.Stats;

namespace Frankie.Combat
{
    [CreateAssetMenu(fileName = "New Call For Help Effect", menuName = "Combat/BattleActions/Effects/Call For Help Effect", order = 27)]
    public class CallForHelp : EffectStrategy
    {
        // Tunables
        [SerializeField] private int maxEnemiesAllowedToCallInCombat = 3;
        [NonReorderable][SerializeField] private SpawnConfigurationProbabilityPair[] spawnConfigurations;
        
        // Implemented Methods
        // Note:  Much of this is derivative of EnemySpawner, just done in combat -- if no battle controller is present, this function does nothing
        #region PublicMethods
        public override IEnumerator StartEffect(CombatParticipant sender, IList<BattleEntity> recipients, DamageType damageType)
        {
            BattleController battleController = BattleController.FindBattleController();
            if (battleController == null || !spawnConfigurations.TryGetRandom(out SpawnConfiguration spawnConfiguration) || !HasViableSpawnConfiguration(spawnConfiguration))
            {
                sender.AnnounceStateUpdate(StateAlteredType.FriendIgnored);
                yield break;
            }

            if (battleController.GetCountEnemiesAddedMidCombat() >= maxEnemiesAllowedToCallInCombat)
            {
                sender.AnnounceStateUpdate(StateAlteredType.FriendIgnored);
                yield break;
            }

            List<CharacterProperties> friends = SpawnConfiguration.GetEnemies(spawnConfiguration.enemyConfigurations, spawnConfiguration.maxQuantity).ToList();
            yield return CharacterPrefabCache.Preload(friends);
            
            if (battleController == null || sender == null) { yield break; } // Verify no change to battle state during cache preload 

            bool friendFound = false;
            foreach (CharacterProperties characterProperties in friends)
            {
                GameObject enemyPrefab = characterProperties.GetCharacterNPCPrefab();
                if (enemyPrefab == null || !enemyPrefab.TryGetComponent(out CombatParticipant enemyPrefabParticipant)) { continue; }
                if (!battleController.IsEnemyPositionAvailable(enemyPrefabParticipant.GetBattleEntityType())) { continue; }

                GameObject spawnedEnemy = Instantiate(enemyPrefab);
                DisableEnemyColliders(spawnedEnemy);
                SetEnemyDisposition(spawnedEnemy);
                spawnedEnemy.transform.position = sender.transform.position;

                battleController.AddEnemyMidCombat(spawnedEnemy.GetComponent<CombatParticipant>());
                friendFound = true;
            }

            sender.AnnounceStateUpdate(friendFound ? StateAlteredType.FriendFound : StateAlteredType.FriendIgnored);
        }
        #endregion

        #region PrivateMethods
        private static bool HasViableSpawnConfiguration(SpawnConfiguration spawnConfiguration) => spawnConfiguration.maxQuantity != 0 && spawnConfiguration.enemyConfigurations != null;

        private static void DisableEnemyColliders(GameObject spawnedEnemy)
        {
            // Required to allow enemies to stack in world space (otherwise can get enemies teleporting)
            foreach (Collider2D collider in spawnedEnemy.GetComponents<Collider2D>())
            {
                collider.enabled = false;
            }
        }

        private static void SetEnemyDisposition(GameObject spawnedEnemy)
        {
            // Required to avoid weird chase/movement shenanigans
            if (spawnedEnemy.TryGetComponent(out NPCChaser npcChaser)) { npcChaser.SetChaseDisposition(false); }
            if (spawnedEnemy.TryGetComponent(out NPCStateHandler npcStateHandler)) { npcStateHandler.ForceNPCOccupied(); }
        }
        #endregion
    }
}
