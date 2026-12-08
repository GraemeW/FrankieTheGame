#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.SceneManagement;
using LowDefMustard.Saving;
using LowDefMustard.Utils.Tests;
using LowDefMustard.Zones;

namespace Frankie.Tests
{
    public class RestoreSceneFixtureSetup : IPrebuildSetup, IPostBuildCleanup
    {
        // Test Notes:
        //  - Creates a scratch Zone for the scene (load by GUID finds it)
        //  - Holds a RestoreProbe on a SaveableEntity + a RestoreProbeCharacterUser
        //  - IPrebuildSetup/Cleanup ~ since EditorSceneManager + Addressables settings edits are editor-only
        
        // Const Tunables
        public const string scenePath = "Assets/ScratchTest_RestoreScene_SafeToDelete.unity";
        public const string sceneName = "ScratchTest_RestoreScene_SafeToDelete";
        private const string _zonePath = "Assets/ScratchTest_RestoreScene_SafeToDelete.asset"; // Name-matched to its scene ~ Zone warns on a mismatch
        private const string _groupName = "ScratchTest_RestoreScene_SafeToDelete";

        public static string GetSceneGuid() => AssetDatabase.AssetPathToGUID(scenePath);

        public void Setup()
        {
            Scene scene = SceneTestUtility.CreateSavedScene(scenePath, NewSceneMode.Additive, Populate);
            EditorSceneManager.CloseScene(scene, true);

            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            AddressableAssetGroup group = settings.FindGroup(_groupName);
            if (group == null) { group = settings.CreateGroup(_groupName, false, false, false, null, typeof(BundledAssetGroupSchema)); }
            settings.CreateOrMoveEntry(GetSceneGuid(), group, false, false);

            CreateZone();
            AddressableAssetEntry zoneEntry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(_zonePath), group, false, false);
            zoneEntry.SetLabel(nameof(Zone), true, true, false);
            AssetDatabase.SaveAssetIfDirty(settings);
        }
        
        public void Cleanup()
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            AddressableAssetGroup group = settings.FindGroup(_groupName);
            if (group != null) { settings.RemoveGroup(group); }
            AssetDatabase.SaveAssetIfDirty(settings);

            AssetDatabase.DeleteAsset(_zonePath);
            AssetDatabase.DeleteAsset(scenePath);
            AssetDatabase.Refresh();
        }

        private static void CreateZone()
        {
            var zone = ScriptableObject.CreateInstance<Zone>();
            AssetDatabase.CreateAsset(zone, _zonePath);
            SerializedFieldInjector.Set(zone, $"{Zone.sceneReferenceField}.{SceneReference.sceneAssetField}", AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath));
            SerializedFieldInjector.SetValue(zone, $"{Zone.sceneReferenceField}.{SceneReference.sceneNameField}", sceneName);
            EditorUtility.SetDirty(zone);
            AssetDatabase.SaveAssetIfDirty(zone); // Zone syncs its scene GUID from the scene asset on save
        }

        private static void Populate(Scene scene)
        {
            GameObject probeObject = SceneTestUtility.CreateGameObjectInScene(scene, nameof(RestoreProbe));
            var entity = probeObject.AddComponent<SaveableEntity>();
            SerializedFieldInjector.SetValue(entity, SaveableEntity.uniqueIdentifierField, RestoreProbe.entityID);
            probeObject.AddComponent<RestoreProbe>();

            SceneTestUtility.CreateComponentInScene<RestoreProbeCharacterUser>(scene, nameof(RestoreProbeCharacterUser));
        }
    }
}
#endif
