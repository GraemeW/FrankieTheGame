using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using LowDefMustard.Saving;
using Frankie.Saving;

namespace Frankie.Stats
{
    [RequireComponent(typeof(Party))]
    public class PartyAssist : PartyBehaviour, ISaveable<HashSet<CharacterProperties>>
    {
        // Cached References
        private Party party;

        #region UnityMethods
        protected override void Awake()
        {
            base.Awake();
            party = GetComponent<Party>();
        }
        #endregion

        #region AbstractImplementations
        protected override PartyAlteredData PackPartyAlteredData() => new(PartyBehaviourType.PartyAssist, members);
        protected override int GetInitialPartyOffset() => party.GetLastMemberOffsetIndex() + partyOffset;
        protected override bool ShouldSkipFirstEntryOffset() => false;

        protected override bool AddToParty(BaseStats characterBaseStats)
        {
            if (members.Count >= partyLimit) { return false; }
            if (characterBaseStats == null) { return false; } // Failsafe
            if (HasMember(characterBaseStats)) { return false; } // Verify no dupe characters to party
            
            members.Add(characterBaseStats);
            RefreshLookups();
            characterBaseStats.GetComponent<Collider2D>().isTrigger = true; // All party assist have disabled colliders
            if (party.TryGetPartyLeader(out BaseStats partyLeader)) { characterBaseStats.transform.position = partyLeader.transform.position; } // Overlap position on Add
            
            TriggerMembersAltered();
            return true;
        }

        public override bool AddToParty(CharacterNPCSwapper characterNPCSwapper)
        {
            // For direct interaction with world NPCs -> characters
            if (members.Count >= partyLimit) { return false; }
            if (characterNPCSwapper == null) { return false; } // Failsafe

            CharacterNPCSwapper partyCharacter = characterNPCSwapper.SwapToCharacter(container);
            if (partyCharacter == null) { return false; }
            if (!AddToParty(partyCharacter.GetBaseStats())) { Destroy(partyCharacter.gameObject); return false; } // Keep the world NPC on failure

            party.UpdateWorldLookup(false, partyCharacter);
            Destroy(characterNPCSwapper.gameObject);
            return true;
        }

        public override bool AddToParty(CharacterProperties characterProperties)
        {
            // For instantiation through other means (i.e. no character exists on screen)
            if (members.Count >= partyLimit) { return false; }
            if (characterProperties == null) { return false; } // Failsafe
            if (HasMember(characterProperties)) { return false; }

            GameObject characterObject = CharacterNPCSwapper.SpawnCharacter(characterProperties, container);
            if (characterObject != null && characterObject.TryGetComponent(out BaseStats baseStats) && AddToParty(baseStats))
            {
                return true;
            }
            
            Destroy(characterObject); 
            return false;
        }

        public override bool RemoveFromParty(BaseStats character)
        {
            if (character == null) { return false; } // Failsafe

            members.Remove(character);
            RefreshLookups();
            Destroy(character.gameObject);
            
            TriggerMembersAltered();
            return true;
        }

        public override bool RemoveFromParty(CharacterProperties characterProperties)
        {
            if (characterProperties == null) { return false; } // Failsafe

            BaseStats member = GetMember(characterProperties);
            return member != null && RemoveFromParty(member);
        }

        public override bool RemoveFromParty(BaseStats character, Transform worldTransform)
        {
            if (character == null) { return false; } // Failsafe

            // Instantiates an NPC at defined location
            var partyCharacter = character.GetComponent<CharacterNPCSwapper>();
            if (partyCharacter == null) { return false; }

            CharacterNPCSwapper worldNPC = partyCharacter.SwapToNPC(worldTransform);
            if (worldNPC == null) { return false; }
            party.UpdateWorldLookup(true, worldNPC);

            return RemoveFromParty(character);
        }
        #endregion
        
        #region SaveInterface
        public LoadPriority GetLoadPriority() => LoadPriority.ObjectInstantiation;

        public SaveState CaptureState()
        {
            members ??= new List<BaseStats>();
            HashSet<CharacterProperties> partyCharacters = members.Select(character => character.GetCharacterProperties()).ToHashSet();
            return ManualGetStateFromData(partyCharacters);
        }

        public void RestoreState(SaveState saveState)
        {
            if (!TryManualGetDataFromState(saveState, out HashSet<CharacterProperties> partyCharacters)) { return; }
            RestorePartyMembers(partyCharacters);
        }
        
        public SaveState ManualGetStateFromData(HashSet<CharacterProperties> data)
        {
            data ??= new HashSet<CharacterProperties>();
            List<string> partyNames = CharacterProperties.GetCharacterIDs(data);
            return new SaveState(GetLoadPriority(), partyNames);
        }

        public bool TryManualGetDataFromState(SaveState saveState, out HashSet<CharacterProperties> data)
        {
            data = GetCharactersFromState(saveState);
            return true;
        }

        internal static void AddRestorePreloads(SaveState saveState, FrankieRestorePreloadContext context) => context.AddCharacters(GetCharactersFromState(saveState));

        private static HashSet<CharacterProperties> GetCharactersFromState(SaveState saveState)
        {
            if (saveState == null || !saveState.TryGetState(out List<string> partyNames)) { return new HashSet<CharacterProperties>(); } // Default pass back
            return CharacterProperties.GetCharacterPropertiesFromNames(partyNames).ToHashSet();
        }
        
        private void RestorePartyMembers(HashSet<CharacterProperties> partyCharacters)
        {
            if (partyCharacters == null) { return; }
            
            // Clear characters in existing party in scene
            foreach (BaseStats character in members) { Destroy(character.gameObject); }
            members.Clear();

            // Pull characters from save
            foreach (CharacterProperties partyCharacter in partyCharacters)
            {
                if (members.Count > partyLimit) { break; } // Failsafe

                GameObject characterObject = CharacterNPCSwapper.SpawnCharacter(partyCharacter, container);
                if (characterObject == null) { continue; }

                var character = characterObject.GetComponent<BaseStats>();
                if (character == null) { Destroy(characterObject); continue; }

                characterObject.GetComponent<Collider2D>().isTrigger = true; // All party assist have disabled colliders
                members.Add(character);
            }
            RefreshLookups();
            TriggerMembersAltered();
        }
        #endregion
    }
}
