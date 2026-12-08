using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using LowDefMustard.Saving;
using Frankie.Core;
using Frankie.Stats;

namespace Frankie.Tests
{
    public sealed class RestoreProbe : MonoBehaviour, ISaveable<int>
    {
        // Const
        public const string entityID = "RestoreSceneLoadTests_RestoreProbe";

        // State
        public int value;
        public bool hasStarted;
        public bool hasFinishingTouches;
        public bool hadStartedAtRestore;
        public int valueAtStart;
        public bool hadFinishingTouchesAtStart;
        public List<string> partyIDsAtStart = new();

        private void Start()
        {
            hasStarted = true;
            valueAtStart = value;
            hadFinishingTouchesAtStart = hasFinishingTouches;

            GameObject playerObject = Player.FindPlayerObject();
            Party party = playerObject != null ? playerObject.GetComponent<Party>() : null;
            if (party != null) { partyIDsAtStart = party.GetMembers().Where(member => member != null).Select(member => member.GetCharacterProperties().GetCharacterID()).ToList(); }
        }

        public LoadPriority GetLoadPriority() => LoadPriority.ObjectProperty;
        public void ApplyFinishingTouches() => hasFinishingTouches = true;

        public SaveState CaptureState() => ManualGetStateFromData(value);
        public void RestoreState(SaveState saveState)
        {
            hadStartedAtRestore = hasStarted;
            if (TryManualGetDataFromState(saveState, out int restoredValue)) { value = restoredValue; }
        }
        public SaveState ManualGetStateFromData(int data) => new(GetLoadPriority(), data);
        public bool TryManualGetDataFromState(SaveState saveState, out int data)
        {
            data = 0;
            return saveState != null && saveState.TryGetState(out data);
        }
    }
}
