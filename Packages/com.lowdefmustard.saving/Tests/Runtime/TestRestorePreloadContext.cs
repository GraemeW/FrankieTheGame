using System.Collections;
using System.Collections.Generic;

namespace LowDefMustard.Saving.Tests
{
    public sealed class TestRestorePreloadContext : RestorePreloadContextBase
    {
        // Note:  Records adds from TestPreloadSaveable provider (+ whether Preload ran) instead of loading anything

        // State
        public readonly List<int> values = new();
        public bool preloaded;

        public TestRestorePreloadContext(string targetSceneName) : base(targetSceneName) { }

        public override IEnumerator Preload()
        {
            preloaded = true;
            yield break;
        }
    }
}
