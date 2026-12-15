using System.Collections.Generic;
using UnityEngine;
using LowDefMustard.Utils;
using Frankie.Stats;

namespace Frankie.Inventory
{
    public sealed class LootBalancer : MonoBehaviour
    {
        // Notes:
        //  - One balancer per loot source (shared across CharacterProperties ID), keyed by item GUID
        //  - Not saved ~ balancer credits reset w/ the party object (i.e. close/re-open game)

        // Tunables
        [SerializeField][Range(0f, 2f)][Tooltip("Per enemy CharacterProperties ~ 0: pure random, higher: short runs closer to designed odds ")] private float balanceStrength = 0.5f;

        // State
        private readonly Dictionary<string, ProbabilityBalancer<string>> balancers = new();

        #region PublicMethods
        public bool TryGetBalancer(CharacterProperties characterProperties, out ProbabilityBalancer<string> balancer)
        {
            balancer = null;
            if (characterProperties == null) { return false; }
            string characterID = characterProperties.GetCharacterID();
            if (string.IsNullOrEmpty(characterID)) { return false; }
            
            if (!balancers.TryGetValue(characterID, out balancer))
            {
                balancer = new ProbabilityBalancer<string>(balanceStrength);
                balancers[characterID] = balancer;
            }
            return true;
        }
        #endregion
    }
}
