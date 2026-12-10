using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Saving;
using LowDefMustard.Zones;
using Frankie.Stats;
using Frankie.Utils.Addressables;

namespace Frankie.Saving
{
    public sealed class SaveRestore : SaveRestoreBase<FrankieRestorePreloadContext>, ISceneRestore
    {
        // Static/Const Tunables
        [NoAutoStaticsCleanup] private static readonly RestorePreloadProvider<FrankieRestorePreloadContext>[] _providers = // Constant ~ a saveable whose restore spawns assets adds one line here
        {
            RestorePreloadProvider<FrankieRestorePreloadContext>.For<Party>(Party.AddRestorePreloads),
            RestorePreloadProvider<FrankieRestorePreloadContext>.For<PartyAssist>(PartyAssist.AddRestorePreloads),
            RestorePreloadProvider<FrankieRestorePreloadContext>.For<InactiveParty>(InactiveParty.AddRestorePreloads),
        };

        // Constructors
        public SaveRestore(string saveFile) : base(saveFile) { }
        public SaveRestore(JObject fullState) : base(fullState) { }
        
        #region PublicMethods
        public override IReadOnlyList<RestorePreloadProvider<FrankieRestorePreloadContext>> GetPreloadProviders() => _providers;
        public IEnumerator PreloadBeforeLoad(Zone targetZone) => PreloadBeforeLoad(targetZone != null ? targetZone.GetSceneReference().SceneName : null);
        #endregion

        #region ProtectedMethods
        protected override FrankieRestorePreloadContext CreatePreloadContext(string targetSceneName) => new(targetSceneName);
        protected override IEnumerator PrepareForRestore()
        {
            // The restore deserializes through the lookup caches (items, quests, characters...) so they must be built now
            //  - they MUST be built now to prevent lock-up ~ cannot load + wait during scene load
            
            AddressablesLoader.StartAllCacheBuilds();
            return AddressablesLoader.AreAllCachesReady() ? null : new WaitUntil(AddressablesLoader.AreAllCachesReady);
        }
        #endregion
    }
}
