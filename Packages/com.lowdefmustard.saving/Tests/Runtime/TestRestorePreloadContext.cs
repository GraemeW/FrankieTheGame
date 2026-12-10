using System.Collections;
using System.Collections.Generic;

namespace LowDefMustard.Saving.Tests
{
    public sealed class TestRestorePreloadContext : RestorePreloadContextBase
    {
        // Const
        public const string preloadStep = "preload";

        // State
        public readonly List<int> values = new();
        private readonly List<string> steps;

        public TestRestorePreloadContext(string targetSceneName, List<string> steps = null) : base(targetSceneName)
        {
            this.steps = steps;
        }

        public override IEnumerator Preload()
        {
            steps?.Add(preloadStep);
            yield break;
        }
    }
}
