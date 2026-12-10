#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.TestTools;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;

namespace Frankie.Tests
{
    // Test Notes:
    //  - For tests that load a prefab through an AssetReference ~ gets its own entry in a scratch group (removed on cleanup)
    //  - IPrebuildSetup/Cleanup instead of [OneTimeSetUp/TearDown] ~ AssetDatabase + Addressables settings edits are editor-only

    public class ScratchAddressablePrefabFixtureSetup : IPrebuildSetup, IPostBuildCleanup
    {
        // Const Tunables
        public const string scratchPrefabPath = "Assets/ScratchTest_AddressablePrefab_SafeToDelete.prefab";
        private const string _scratchGroupName = "ScratchTest_AddressablePrefab_SafeToDelete";

        public static string GetScratchPrefabGuid() => AssetDatabase.AssetPathToGUID(scratchPrefabPath);

        public void Setup()
        {
            var prefabSource = new GameObject("ScratchTest_AddressablePrefab");
            PrefabUtility.SaveAsPrefabAsset(prefabSource, scratchPrefabPath);
            Object.DestroyImmediate(prefabSource);

            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            AddressableAssetGroup group = settings.FindGroup(_scratchGroupName);
            if (group == null) { group = settings.CreateGroup(_scratchGroupName, false, false, false, null, typeof(BundledAssetGroupSchema)); }
            settings.CreateOrMoveEntry(GetScratchPrefabGuid(), group, false, false);
        }

        public void Cleanup()
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            AddressableAssetGroup group = settings.FindGroup(_scratchGroupName);
            if (group != null) { settings.RemoveGroup(group); }
            AssetDatabase.SaveAssetIfDirty(settings); // RemoveGroup only dirties the settings ~ unsaved, its group list keeps the deleted group's GUID

            AssetDatabase.DeleteAsset(scratchPrefabPath);
            AssetDatabase.Refresh();
        }
    }
}
#endif
