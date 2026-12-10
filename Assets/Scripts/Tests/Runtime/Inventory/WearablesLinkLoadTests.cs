#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.TestTools;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Utils.Tests;
using Frankie.Inventory;

namespace Frankie.Tests
{
    [PrebuildSetup(typeof(ScratchAddressablePrefabFixtureSetup))]
    [PostBuildCleanup(typeof(ScratchAddressablePrefabFixtureSetup))]
    public class WearablesLinkLoadTests
    {
        // Tested:
        //  - SpawnWearable then RemoveWearable before the prefab loads - never attached
        //  - A wearable prefab without a Wearable component - warns + isn't attached
        // Not Tested:
        //  - Build copies of a worn item - InventoryBuildCopyTests
        // Notes:
        //  - Uses a project wearable (read-only) for the real load;  the scratch prefab (no components) stands in for a misconfigured one
        //  - The take-off case is skipped (Inconclusive) if the prefab loads synchronously ~ nothing to race
        //  - The missing-Wearable warning is read through a LogCapture

        // Const (note that paths are necessarily string ref and brittle, must be updated w/ project layout/re-configuration)
        private const string _wearableItemPath = "Assets/Game/OnLoadAssets/Inventory/WearableItems/GiantTurkeyLeg.asset";
        private const float _wearableLoadTimeoutSeconds = 5f;
        [NoAutoStaticsCleanup] private static readonly Regex _missingWearableWarning = new("has no Wearable component");

        // State
        private readonly TestObjectTracker tracker = new();
        private LogCapture warningCapture;

        #region Setup
        [TearDown]
        public void TearDown()
        {
            warningCapture?.Dispose();
            warningCapture = null;
            tracker.DestroyAll();
        }
        #endregion

        #region Helpers
        private WearablesLink BuildWearablesLink(string wearerName, out Transform attachedObjectsRoot)
        {
            GameObject characterObject = tracker.CreateGameObject(wearerName);
            characterObject.SetActive(false);
            attachedObjectsRoot = new GameObject("AttachedObjects").transform;
            attachedObjectsRoot.SetParent(characterObject.transform);
            var wearablesLink = characterObject.AddComponent<WearablesLink>();
            SerializedFieldInjector.Set(wearablesLink, WearablesLink.attachedObjectsRootField, attachedObjectsRoot);
            characterObject.SetActive(true);
            return wearablesLink;
        }

        private static WearableItem LoadProjectWearable()
        {
            var wearableItem = AssetDatabase.LoadAssetAtPath<WearableItem>(_wearableItemPath);
            Assert.IsNotNull(wearableItem, $"Missing item at '{_wearableItemPath}'");
            return wearableItem;
        }
        #endregion

        #region Tests
        [UnityTest]
        public IEnumerator RemoveWearable_WhilePrefabLoading_NeverAttaches()
        {
            WearableItem wearableItem = LoadProjectWearable();
            WearablesLink wearablesLink = BuildWearablesLink("WearablesLinkLoadTests_TakenOff", out Transform attachedObjectsRoot);

            wearablesLink.SpawnWearable(wearableItem);
            if (attachedObjectsRoot.childCount > 0) { Assert.Inconclusive("The wearable prefab loaded synchronously ~ no load to race"); }
            wearablesLink.RemoveWearable(wearableItem);

            // A second wearer's attach proves the prefab load has finished
            WearablesLink controlLink = BuildWearablesLink("WearablesLinkLoadTests_Control", out Transform controlRoot);
            controlLink.SpawnWearable(wearableItem);
            yield return TestWait.Until(() => controlRoot.childCount > 0, _wearableLoadTimeoutSeconds);
            yield return TestWait.Frames(3);

            Assert.AreEqual(0, attachedObjectsRoot.childCount, "A wearable taken off mid-load was attached once loaded");
        }

        [UnityTest]
        public IEnumerator SpawnWearable_PrefabWithoutWearable_WarnsAndSkips()
        {
            var wearableItem = tracker.Create<WearableItem>("ScratchTest_NoWearableItem");
            SerializedFieldInjector.SetValue(wearableItem, WearableItem.wearablePrefabField, new AssetReferenceGameObject(ScratchAddressablePrefabFixtureSetup.GetScratchPrefabGuid())); // Serializing also generates the item GUID (the cache key)
            Assert.IsFalse(string.IsNullOrWhiteSpace(wearableItem.GetGUID()), "Precondition:  the item needs a GUID (the wearable cache key)");
            WearablesLink wearablesLink = BuildWearablesLink("WearablesLinkLoadTests_Misconfigured", out Transform attachedObjectsRoot);
            warningCapture = new LogCapture(LogType.Warning);

            wearablesLink.SpawnWearable(wearableItem);

            // A second load of the same prefab, started after the link's, proves the link's load has finished
            AsyncOperationHandle<GameObject> controlLoad = Addressables.LoadAssetAsync<GameObject>(ScratchAddressablePrefabFixtureSetup.GetScratchPrefabGuid());
            yield return controlLoad;
            yield return TestWait.Frames(3);
            controlLoad.Release();

            Assert.AreEqual(0, attachedObjectsRoot.childCount);
            Assert.IsTrue(warningCapture.GetMessages().Any(_missingWearableWarning.IsMatch), $"Expected the missing-Wearable warning, got:\n{string.Join("\n", warningCapture.GetMessages())}");
        }
        #endregion
    }
}
#endif
