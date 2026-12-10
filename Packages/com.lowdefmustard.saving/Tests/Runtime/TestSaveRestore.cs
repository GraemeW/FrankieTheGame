using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LowDefMustard.Saving.Tests
{
    public sealed class TestSaveRestore : SaveRestoreBase<TestRestorePreloadContext>
    {
        // Const
        public const string prepareStep = "prepare";
        public const string gatherStep = "gather";

        // State
        public readonly List<string> steps = new(); // Shared with the context it creates ~ prepare, gather, then the context's preload
        public IReadOnlyList<RestorePreloadProvider<TestRestorePreloadContext>> providers = new[] { RestorePreloadProvider<TestRestorePreloadContext>.For<TestPreloadSaveable>(TestPreloadSaveable.AddRestorePreloads) };
        public bool hasPrepare;
        public bool hasNullContext;
        public TestRestorePreloadContext lastContext;

        public TestSaveRestore(string saveFile) : base(saveFile) { }
        public TestSaveRestore(JObject fullState) : base(fullState) { }

        public override IReadOnlyList<RestorePreloadProvider<TestRestorePreloadContext>> GetPreloadProviders() => providers;

        protected override TestRestorePreloadContext CreatePreloadContext(string targetSceneName)
        {
            steps.Add(gatherStep);
            lastContext = hasNullContext ? null : new TestRestorePreloadContext(targetSceneName, steps);
            return lastContext;
        }

        protected override IEnumerator PrepareForRestore() => hasPrepare ? PrepareRoutine() : null;

        private IEnumerator PrepareRoutine()
        {
            steps.Add(prepareStep); // Recorded as it runs ~ so the order shows gathering waited for it
            yield break;
        }
    }
}
