using System.Collections;

namespace LowDefMustard.Saving
{
    public abstract class RestorePreloadContextBase
    {
        // State
        private readonly string targetSceneName;

        // Constructor
        protected RestorePreloadContextBase(string targetSceneName)
        {
            this.targetSceneName = targetSceneName;
        }

        // Public Methods
        public abstract IEnumerator Preload();
        public string GetTargetSceneName() => targetSceneName; // Null when unknown (e.g. a load without a zone)
    }
}
