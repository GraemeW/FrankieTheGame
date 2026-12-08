using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using LowDefMustard.Saving;
using LowDefMustard.Utils.Tests;
using Frankie.Saving;
using Frankie.Stats;

namespace Frankie.Tests.Editor
{
    public class RestorePreloadCoverageTests
    {
        // Tested:
        //  - Every Frankie / LowDefMustard saveable RestoreState + ApplyFinishingTouches (they run inside sceneLoaded) - reaches no sync asset read the restore preload doesn't cover
        //    - a character prefab read is covered only for saveable types on SaveRestore's provider list
        //    - a keyed-cache TryGet / WaitForCompletion / Task wait is never covered (lookup caches are, built in PreloadBeforeLoad;  WearablesLink.AttachWearable only reads once loaded)
        //  - The walk itself - sees through to the character prefab read (Party), + flags an uncovered spawn (UncoveredSpawnSaveable) + every other sink (UncoveredWaitSaveable)
        // Not Tested:
        //  - Calls through interfaces, delegates, events, UnityEvents or Unity messages (e.g. Awake / OnEnable from SetActive / Instantiate) ~ the cache's scene-load warning is the backstop
        //  - Async loads (e.g. wearables, music) ~ never block, so a late asset at most

        // State
        private RestoreCallGraph callGraph;

        #region Setup
        [OneTimeSetUp]
        public void OneTimeSetUp() => callGraph = new RestoreCallGraph();

        [OneTimeTearDown]
        public void OneTimeTearDown() => callGraph.Dispose();
        #endregion

        #region Helpers
        private static IEnumerable<Type> SaveableTypes() => TypeCache.GetTypesDerivedFrom<ISaveableBase>()
            .Where(type => !type.IsInterface && !TestAssemblyCheck.IsTestAssemblyType(type))
            .OrderBy(type => type.FullName);

        private IEnumerable<string> FindUncoveredPaths(Type saveableType, ICollection<Type> providerTypes)
        {
            return callGraph.GetRoots(saveableType)
                .SelectMany(root => callGraph.FindSinkPaths(root))
                .Where(path => !(providerTypes.Contains(saveableType) && path.EndsWith(RestoreCallGraph.characterPrefabSink, StringComparison.Ordinal)));
        }
        #endregion

        #region Tests
        [Test]
        public void Walk_PartyRestore_ReachesTheCharacterPrefabRead()
        {
            List<string> paths = callGraph.GetRoots(typeof(Party)).SelectMany(root => callGraph.FindSinkPaths(root)).ToList();
            Assert.IsTrue(paths.Any(path => path.EndsWith(RestoreCallGraph.characterPrefabSink, StringComparison.Ordinal)), "The walk should see Party's spawns through to CharacterPrefabCache.TryGetPrefab");
        }

        [Test]
        public void Walk_UncoveredSpawn_IsFlagged()
        {
            List<string> paths = FindUncoveredPaths(typeof(UncoveredSpawnSaveable), Array.Empty<Type>()).ToList();
            Assert.AreEqual(1, paths.Count, string.Join("\n", paths));
            StringAssert.EndsWith(RestoreCallGraph.characterPrefabSink, paths[0]);
        }

        [Test]
        public void Walk_UncoveredWaits_FlagsEveryOtherSink()
        {
            List<string> paths = FindUncoveredPaths(typeof(UncoveredWaitSaveable), Array.Empty<Type>()).ToList();
            foreach (string sink in RestoreCallGraph.sinks.Where(sink => sink != RestoreCallGraph.characterPrefabSink))
            {
                Assert.IsTrue(paths.Any(path => path.EndsWith(sink, StringComparison.Ordinal)), $"The walk should flag {sink}:\n" + string.Join("\n", paths));
            }
        }

        [Test]
        public void Saveables_ReachNoUncoveredSyncAssetRead()
        {
            Type[] providerTypes = new SaveRestore((JObject)null).GetPreloadProviders().Select(provider => provider.saveableType).ToArray();
            List<Type> saveableTypes = SaveableTypes().ToList();
            Assert.Greater(saveableTypes.Count, 10, "Precondition:  the sweep finds the game's saveables");

            List<string> uncoveredPaths = saveableTypes.SelectMany(type => FindUncoveredPaths(type, providerTypes)).ToList();
            Assert.IsEmpty(uncoveredPaths, "A restore reaches a sync asset read with no preload (add a provider to SaveRestore, or load it async):\n" + string.Join("\n", uncoveredPaths));
        }
        #endregion
    }
}
