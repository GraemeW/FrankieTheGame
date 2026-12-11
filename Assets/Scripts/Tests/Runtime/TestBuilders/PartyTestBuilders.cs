#if UNITY_EDITOR
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using LowDefMustard.Utils.Tests;
using Frankie.Stats;

namespace Frankie.Tests
{
    internal static class PartyTestBuilders
    {
        // Note:  Objects are owned by the tracker, so destroy via its DestroyAll in TearDown
        // Editor-only:  character assets load through AssetDatabase, serialized fields set through SerializedFieldInjector

        // Const (note that paths are necessarily string ref and brittle, must be updated w/ project layout/re-configuration)
        public const string projectProgressionPath = "Assets/Game/CharacterObjects/Progression.asset";

        #region PublicMethods
        public static Progression LoadProjectProgression()
        {
            var progression = AssetDatabase.LoadAssetAtPath<Progression>(projectProgressionPath);
            Assert.IsNotNull(progression, $"Missing progression at '{projectProgressionPath}'");
            return progression;
        }

        public static CharacterProperties LoadCharacter(string characterName)
        {
            string path = AssetDatabase.FindAssets($"{characterName} t:{nameof(CharacterProperties)}") // N.B. FindAssets' name filter is a substring search 
                .Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(candidate => Path.GetFileNameWithoutExtension(candidate) == characterName); // So still need to match on exact string
            return path != null ? AssetDatabase.LoadAssetAtPath<CharacterProperties>(path) : null;
        }

        public static CharacterProperties[] LoadCharacters(params string[] characterNames) => characterNames.Select(LoadCharacter).ToArray();

        public static PartyBehaviour BuildParty(this TestObjectTracker tracker, params CharacterProperties[] memberProperties)
        {
            // Inactive ~ party components stay inert (no Awake / Start), members are children so they go with the party
            GameObject partyObject = tracker.CreateGameObject("Party");
            partyObject.SetActive(false);
            var party = partyObject.AddComponent<Party>(); // Pulls in its required components (InactiveParty, PlayerMover, PlayerStateMachine)

            SerializedFieldInjector.SetArray(party, PartyBehaviour.membersField, memberProperties.Select(member => BuildMember(partyObject.transform, member)).ToArray());
            return party;
        }

        public static PartyAssist AddPartyAssist(this PartyBehaviour party, params CharacterProperties[] assistProperties)
        {
            // Same (inactive) party object ~ PartyAssist requires a Party
            var partyAssist = party.gameObject.AddComponent<PartyAssist>();
            SerializedFieldInjector.SetArray(partyAssist, PartyBehaviour.membersField, assistProperties.Select(member => BuildMember(party.transform, member)).ToArray());
            return partyAssist;
        }
        #endregion

        #region PrivateMethods
        private static BaseStats BuildMember(Transform party, CharacterProperties characterProperties)
        {
            var memberObject = new GameObject(characterProperties.name);
            memberObject.transform.SetParent(party);
            var baseStats = memberObject.AddComponent<BaseStats>();
            SerializedFieldInjector.Set(baseStats, BaseStats.characterPropertiesField, characterProperties);
            return baseStats;
        }
        #endregion
    }
}
#endif
