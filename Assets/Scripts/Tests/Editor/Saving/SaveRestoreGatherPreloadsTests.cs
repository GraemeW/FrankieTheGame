using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using LowDefMustard.Saving;
using LowDefMustard.Saving.Tests;
using Frankie.Saving;
using Frankie.Stats;

namespace Frankie.Tests.Editor
{
    public class SaveRestoreGatherPreloadsTests
    {
        // Tested:
        //  - SaveRestore.GatherPreloads over a save ~ the providers run against their types' saved states
        //      - Party:  party + unlocked characters, plus world NPCs saved in the target scene only (none without a target scene)
        //      - PartyAssist / InactiveParty:  their saved characters
        //      - characters are unique by ID across providers;  an unknown ID is skipped with a Warning
        // Not Tested:
        //  - PreloadBeforeLoad / RestoreOnSceneLive covered by RestoreSceneLoadTests w/ end-to-end validation (&& SaveRestoreBaseTests covers the flow)
        // Notes:
        //  - Uses project characters from the CharacterProperties cache (CharacterTestPicker) ~ inconclusive if the project has fewer than _characterCount

        // Const
        private const int _characterCount = 6;
        private const string _targetScene = "SaveRestoreGatherPreloadsTests_TargetScene";
        private const string _otherScene = "SaveRestoreGatherPreloadsTests_OtherScene";
        private const string _unknownID = "SaveRestoreGatherPreloadsTests_NoSuchID";

        // State
        private List<CharacterProperties> characters;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            characters = CharacterTestPicker.PickDistinct(_characterCount);
        }
        #endregion

        #region Helpers
        private string ID(int index) => characters[index].GetCharacterID();

        private JObject BuildSave() => new()
        {
            ["PlayerEntity"] = SaveStateTestBuilders.Entity<Party>(LoadPriority.ObjectInstantiation, new PartySerializableSaveData(
                    new List<string> { ID(0) }, new List<string> { ID(0), ID(1) },
                    new Dictionary<string, SceneParentReferencePair> { [ID(2)] = new(_targetScene, null), [ID(3)] = new(_otherScene, null) }))
                .With<PartyAssist>(LoadPriority.ObjectInstantiation, new List<string> { ID(4) })
                .With<InactiveParty>(LoadPriority.ObjectProperty, new List<string> { ID(5), ID(1) }),
        };

        private static List<string> Gather(JObject fullState, string targetSceneName) => new SaveRestore(fullState).GatherPreloads(targetSceneName).GetCharacters().Select(characterProperties => characterProperties.GetCharacterID()).ToList();
        #endregion

        #region Tests
        [Test]
        public void GatherPreloads_TargetScene_AddsEveryProvidersCharactersOnce()
        {
            List<string> gatheredIDs = Gather(BuildSave(), _targetScene);

            CollectionAssert.AreEquivalent(new[] { ID(0), ID(1), ID(2), ID(4), ID(5) }, gatheredIDs);
        }

        [Test]
        public void GatherPreloads_NoTargetScene_SkipsWorldNPCs()
        {
            List<string> gatheredIDs = Gather(BuildSave(), null);

            CollectionAssert.DoesNotContain(gatheredIDs, ID(2));
            CollectionAssert.DoesNotContain(gatheredIDs, ID(3));
            CollectionAssert.Contains(gatheredIDs, ID(0));
        }

        [Test]
        public void GatherPreloads_UnknownID_SkippedWithWarning()
        {
            var fullState = new JObject { ["AssistEntity"] = SaveStateTestBuilders.Entity<PartyAssist>(LoadPriority.ObjectInstantiation, new List<string> { _unknownID, ID(0) }) };
            LogAssert.Expect(LogType.Warning, new Regex($"Character ID '{_unknownID}' isn't in the CharacterProperties cache"));

            CollectionAssert.AreEqual(new[] { ID(0) }, Gather(fullState, _targetScene));
        }

        [Test]
        public void GatherPreloads_MalformedStates_AddsNothing()
        {
            JObject playerEntity = SaveStateTestBuilders.Entity<Party>(LoadPriority.ObjectInstantiation, "not party data")
                .With<PartyAssist>(LoadPriority.ObjectInstantiation, new JObject());
            playerEntity[SaveStateTestBuilders.StateKey<InactiveParty>()] = "not a save state";
            var fullState = new JObject { ["PlayerEntity"] = playerEntity };

            CollectionAssert.IsEmpty(Gather(fullState, _targetScene));
        }
        #endregion
    }
}
