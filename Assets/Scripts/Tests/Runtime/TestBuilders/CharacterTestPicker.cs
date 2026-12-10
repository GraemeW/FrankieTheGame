using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Frankie.Stats;

namespace Frankie.Tests
{
    internal static class CharacterTestPicker
    {
        // Notes:
        //  - Uses the project's cache to pick characters, inconclusive if the project has too few
        //  - PickDistinct is greedy in argument order ~ pass the strictest filter first

        public static bool HasPrefab(CharacterProperties characterProperties, CharacterPrefabType prefabType) => characterProperties.GetCharacterPrefabReference(prefabType)?.RuntimeKeyIsValid() == true;
        public static bool HasAnyPrefab(CharacterProperties characterProperties) => HasPrefab(characterProperties, CharacterPrefabType.Character) || HasPrefab(characterProperties, CharacterPrefabType.NPC);
        public static bool IsRecruitable(CharacterProperties characterProperties) => HasPrefab(characterProperties, CharacterPrefabType.Character) && HasPrefab(characterProperties, CharacterPrefabType.NPC);

        public static List<CharacterProperties> PickDistinct(int count) => PickDistinct(Enumerable.Repeat<Func<CharacterProperties, bool>>(_ => true, count).ToArray());

        public static List<CharacterProperties> PickDistinct(params Func<CharacterProperties, bool>[] filters)
        {
            List<CharacterProperties> characters = CharacterProperties.GetCharacterPropertiesLookup().Values.Where(characterProperties => characterProperties != null)
                .GroupBy(characterProperties => characterProperties.GetCharacterID()).Select(group => group.First()).ToList();

            var picked = new List<CharacterProperties>();
            foreach (Func<CharacterProperties, bool> filter in filters)
            {
                CharacterProperties match = characters.FirstOrDefault(characterProperties => !picked.Contains(characterProperties) && filter(characterProperties));
                if (match == null) { Assert.Inconclusive($"Needs {filters.Length} distinct characters matching the test's filters in the CharacterProperties cache"); }
                picked.Add(match);
            }
            return picked;
        }
    }
}
