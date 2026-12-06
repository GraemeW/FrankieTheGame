using UnityEngine;

namespace LowDefMustard.Saving.Tests
{
    public class TestPreloadSaveable : MonoBehaviour, ISaveable<int>
    {
        public int value = 0;

        public LoadPriority GetLoadPriority() => LoadPriority.ObjectProperty;
        public SaveState CaptureState() => ManualGetStateFromData(value);
        public void RestoreState(SaveState saveState) { if (TryManualGetDataFromState(saveState, out int restoredValue)) { value = restoredValue; } }

        public SaveState ManualGetStateFromData(int data) => new(GetLoadPriority(), data);
        public bool TryManualGetDataFromState(SaveState saveState, out int data) => saveState.TryGetState(out data);

        public static void AddRestorePreloads(SaveState saveState, TestRestorePreloadContext context) // i.e. the tests' provider (for TestRestorePreloadContext) ~ adds its saved value, and nothing without a target scene
        {
            if (context.GetTargetSceneName() == null || saveState == null || !saveState.TryGetState(out int savedValue)) { return; }
            context.values.Add(savedValue);
        }
    }
}
