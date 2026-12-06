using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Frankie.Core;
using Object = UnityEngine.Object;

namespace Frankie.Stats
{
    public static class CharacterPrefabScenePreload
    {
        // Notes:
        //  - This runs once the scene is live and restored ~ N.B. separately, SaveRestore will have preloaded the save's characters before the load
        //  - Party / party assist / inactive party come from the live player (typically already present via SaveRestore, re-gathered to prevent un-loading)
        //  - The scene's world NPCs + other users come from ICharacterPrefabUser (incl. inactive ones)

        #region PublicMethods
        public static IEnumerator PreloadForLoadedScene()
        {
            IReadOnlyCollection<CharacterProperties> characters = GatherForLoadedScene();
            CharacterPrefabCache.ReleaseAllExcept(characters); // The previous scene's instances are gone by now
            yield return CharacterPrefabCache.Preload(characters);
        }
        #endregion

        #region PrivateInternalMethods
        internal static IReadOnlyCollection<CharacterProperties> GatherForLoadedScene()
        {
            var characters = new Dictionary<string, CharacterProperties>();
            GameObject playerObject = Player.FindPlayerObject();
            if (playerObject != null) { AddPartyCharacters(playerObject, Add); }

            foreach (ICharacterPrefabUser characterPrefabUser in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include).OfType<ICharacterPrefabUser>())
            {
                Add(characterPrefabUser.GetCharactersToPreload());
            }
            return characters.Values;
            
            
            // Local Functions
            void Add(IEnumerable<CharacterProperties> toAdd)
            {
                foreach (CharacterProperties characterProperties in toAdd ?? Enumerable.Empty<CharacterProperties>())
                {
                    if (characterProperties != null) { characters.TryAdd(characterProperties.GetCharacterID(), characterProperties); }
                }
            }
        }
        
        private static void AddPartyCharacters(GameObject playerObject, Action<IEnumerable<CharacterProperties>> add)
        {
            if (playerObject.TryGetComponent(out Party party))
            {
                add(party.GetMembers().Where(member => member != null).Select(member => member.GetCharacterProperties()));
                add(party.GetAvailableCharactersToAdd());
            }
            if (playerObject.TryGetComponent(out PartyAssist partyAssist)) { add(partyAssist.GetMembers().Where(member => member != null).Select(member => member.GetCharacterProperties())); }
            if (playerObject.TryGetComponent(out InactiveParty inactiveParty)) { add(inactiveParty.GetInactiveCharacters()); }
        }
        #endregion
    }
}
