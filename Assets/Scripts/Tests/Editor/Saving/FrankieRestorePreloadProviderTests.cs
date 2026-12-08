using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using LowDefMustard.Saving;
using Frankie.Saving;
using Frankie.Stats;

namespace Frankie.Tests.Editor
{
    public class FrankieRestorePreloadProviderTests
    {
        // Tested:
        //  - SaveRestore's provider list - today's providers (Party, PartyAssist, InactiveParty), at most one per saveable type, each with a delegate
        //      -> Critically :: this test MUST be updated in concert with any updates to the provider list
        // Not Tested:
        //  - What each provider adds ~ covered in SaveRestoreGatherPreloadsTests
        //  - The provider loop ~ covered in com.lowdefmustard.saving (SaveRestoreBaseTests)

        #region Helpers
        private static IReadOnlyList<RestorePreloadProvider<FrankieRestorePreloadContext>> Providers() => new SaveRestore((JObject)null).GetPreloadProviders();
        #endregion

        #region Tests
        [Test]
        public void Providers_IncludeThePartyProviders()
        {
            Type[] providerTypes = Providers().Select(provider => provider.saveableType).ToArray();
            CollectionAssert.IsSubsetOf(new[] { typeof(Party), typeof(PartyAssist), typeof(InactiveParty) }, providerTypes);
        }

        [Test]
        public void Providers_OnePerTypeEachWithADelegate()
        {
            CollectionAssert.AllItemsAreUnique(Providers().Select(provider => provider.saveableType));
            Assert.IsTrue(Providers().All(provider => provider.IsSet()));
        }
        #endregion
    }
}
