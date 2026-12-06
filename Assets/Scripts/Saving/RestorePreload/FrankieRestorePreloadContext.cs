using System.Collections;
using System.Collections.Generic;
using LowDefMustard.Saving;
using Frankie.Stats;

namespace Frankie.Saving
{
    public sealed class FrankieRestorePreloadContext : RestorePreloadContextBase
    {
        // State
        private readonly Dictionary<string, CharacterProperties> characters = new(); // Unique by character ID

        // Constructor
        public FrankieRestorePreloadContext(string targetSceneName) : base(targetSceneName) { }

        #region PublicMethods
        public void AddCharacters(IEnumerable<CharacterProperties> toAdd)
        {
            if (toAdd == null) { return; }
            foreach (CharacterProperties characterProperties in toAdd)
            {
                if (characterProperties != null) { characters.TryAdd(characterProperties.GetCharacterID(), characterProperties); }
            }
        }

        public override IEnumerator Preload()
        {
            yield return CharacterPrefabCache.Preload(characters.Values);
        }
        #endregion

        #region InternalMethods
        internal IReadOnlyCollection<CharacterProperties> GetCharacters() => characters.Values;
        #endregion
    }
}
