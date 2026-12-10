using System.Collections.Generic;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using Frankie.Stats;

namespace Frankie.Tests
{
    public sealed partial class RestoreProbeCharacterUser : MonoBehaviour, ICharacterPrefabUser
    {
        [AutoStaticsCleanup] public static List<CharacterProperties> charactersToPreload = new();
        public IEnumerable<CharacterProperties> GetCharactersToPreload() => charactersToPreload;
    }
}
