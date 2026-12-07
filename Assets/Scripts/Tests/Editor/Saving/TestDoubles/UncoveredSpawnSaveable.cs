using LowDefMustard.Saving;
using Frankie.Stats;

namespace Frankie.Tests.Editor
{
    internal sealed class UncoveredSpawnSaveable : ISaveableBase
    {
        public LoadPriority GetLoadPriority() => LoadPriority.ObjectInstantiation;
        public SaveState CaptureState() => null;
        public void RestoreState(SaveState saveState) => CharacterNPCSwapper.SpawnNPC(null, null);
    }
}
