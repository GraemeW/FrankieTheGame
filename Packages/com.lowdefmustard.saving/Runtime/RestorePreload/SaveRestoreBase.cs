using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LowDefMustard.Saving
{
    public abstract class SaveRestoreBase<TContext> where TContext : RestorePreloadContextBase
    {
        // Notes:
        //  - Reads the save once (or takes one already read) as fullState ~ allows single read across preload(s) + restore
        //  - The game's subclass supplies its provider list + context, and bridges to its scene loader
        //      - See com.lowdefmustard.zones -> ISceneRestore for practical application + restrictions
        //      - i.e. PreloadBeforeLoad (via PrepareForRestore, GatherPreloads) -> then RestoreOnSceneLive

        // State
        private readonly string saveFile;
        private JObject fullState;

        protected SaveRestoreBase(string saveFile)
        {
            this.saveFile = saveFile;
        }

        protected SaveRestoreBase(JObject fullState) // A save already read
        {
            this.fullState = fullState ?? new JObject();
        }

        #region AbstractMethods
        protected abstract IReadOnlyList<RestorePreloadProvider<TContext>> GetPreloadProviders();
        protected abstract TContext CreatePreloadContext(string targetSceneName);
        protected virtual IEnumerator PrepareForRestore() => null; // e.g. wait on what the restore deserializes through;  null -> nothing to wait on (no frame spent)
        #endregion

        #region PublicMethods
        public void RestoreOnSceneLive() => SavingSystem.LoadWithinScene(GetFullState());
        
        public IEnumerator PreloadBeforeLoad(string targetSceneName)
        {
            IEnumerator prepare = PrepareForRestore();
            if (prepare != null) { yield return prepare; }

            IEnumerator preload = GatherPreloads(targetSceneName)?.Preload();
            if (preload != null) { yield return preload; }
        }

        public TContext GatherPreloads(string targetSceneName)
        {
            TContext context = CreatePreloadContext(targetSceneName);
            JObject state = GetFullState();
            IReadOnlyList<RestorePreloadProvider<TContext>> providers = GetPreloadProviders();
            if (state == null || context == null || providers == null) { return context; }

            // Each provider over its type's saved states
            foreach (RestorePreloadProvider<TContext> provider in providers)
            {
                if (!provider.IsSet()) { continue; }
                foreach (SaveState saveState in SavingSystem.ManualGetSavedStates(state, provider.saveableType))
                {
                    provider.addPreloads(saveState, context);
                }
            }
            return context;
        }
        #endregion

        #region PrivateMethods
        private JObject GetFullState() => fullState ??= SavingSystem.ManualGetFullState(saveFile);
        #endregion
    }
}
