using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;
using UnityEngine.AddressableAssets;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Utils;
using LowDefMustard.Zones;
using Frankie.Inventory;
using Frankie.Stats;

namespace Frankie.Tests.Editor
{
    public class AddressablesAssetReferenceValidationTests
    {
        // Tested:
        //  - Every set AssetReference in authored data (prefabs, scenes, ScriptableObjects ~ incl. prefab-instance overrides) points at an existing asset in an Addressables entry (explicit or through a folder entry)
        //  - Typed references resolve to the expected asset:  CharacterProperties prefabs (GameObject), WearableItem prefabs (w/ a Wearable component), Zone music (AudioClip)
        // Not Tested:
        //  - AssetReferences outside Assets/Game + Assets/z_Artwork (e.g. package samples)
        // Notes:
        //  - Validates project data ~ a failure lists the referencing file + the bad GUID
        //  - An AssetReference to a non-addressable asset loads nothing at runtime (invalid key) ~ i.e. a silently missing prefab / track

        // Const (note that paths are necessarily string ref and brittle, must be updated w/ project layout/re-configuration)
        [NoAutoStaticsCleanup] private static readonly string[] _authoredRoots = { "Assets/Game", "Assets/z_Artwork" };
        [NoAutoStaticsCleanup] private static readonly string[] _serializedExtensions = { ".prefab", ".unity", ".asset" };
        [NoAutoStaticsCleanup] private static readonly Regex _assetGuidField = new(@"m_AssetGUID: ([0-9a-f]{32})");
        [NoAutoStaticsCleanup] private static readonly Regex _assetGuidOverride = new(@"propertyPath: \S*m_AssetGUID\s*\n\s*value: ([0-9a-f]{32})");

        #region Helpers
        private static AddressableAssetSettings GetSettings()
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            Assert.IsNotNull(settings, "No Addressables settings found");
            return settings;
        }

        private static IEnumerable<string> GetSerializedFiles() => _authoredRoots
            .SelectMany(root => Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            .Where(path => _serializedExtensions.Contains(Path.GetExtension(path)))
            .Select(path => path.Replace('\\', '/'));

        private static IEnumerable<string> GetReferencedGuids(string fileText) => _assetGuidField.Matches(fileText).Concat(_assetGuidOverride.Matches(fileText)).Select(match => match.Groups[1].Value).Distinct();

        private static List<T> LoadAllAssets<T>() where T : Object => AssetDatabase.FindAssets($"t:{typeof(T).Name}", _authoredRoots)
            .Select(guid => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(asset => asset != null)
            .ToList();

        private static bool IsSet(AssetReference assetReference) => assetReference != null && !string.IsNullOrEmpty(assetReference.AssetGUID);

        private static void AssertNoMisses(List<string> misses, string description)
        {
            Assert.IsEmpty(misses, $"{description}:\n{string.Join("\n", misses)}");
        }
        #endregion

        #region Tests
        [Test]
        public void SerializedAssetReferences_PointAtAddressableAssets()
        {
            AddressableAssetSettings settings = GetSettings();
            var misses = new List<string>();
            var referenceCount = 0;
            foreach (string path in GetSerializedFiles())
            {
                foreach (string guid in GetReferencedGuids(File.ReadAllText(path)))
                {
                    referenceCount++;
                    string targetPath = AssetDatabase.GUIDToAssetPath(guid);
                    if (string.IsNullOrEmpty(targetPath)) { misses.Add($"{path} -> {guid} (no asset)"); }
                    else if (settings.FindAssetEntry(guid, true) == null) { misses.Add($"{path} -> {targetPath} (not addressable)"); }
                }
            }

            Assert.Greater(referenceCount, 0, "Found no serialized AssetReferences ~ the scan's field pattern may be stale");
            AssertNoMisses(misses, "AssetReferences that load nothing at runtime");
        }

        [Test]
        public void CharacterPrefabReferences_ResolveToGameObjects()
        {
            var misses = new List<string>();
            foreach (CharacterProperties characterProperties in LoadAllAssets<CharacterProperties>())
            {
                foreach (CharacterPrefabType prefabType in System.Enum.GetValues(typeof(CharacterPrefabType)))
                {
                    AssetReferenceGameObject prefabReference = characterProperties.GetCharacterPrefabReference(prefabType);
                    if (IsSet(prefabReference) && prefabReference.editorAsset == null) { misses.Add($"{characterProperties.name} ({prefabType}) -> {prefabReference.AssetGUID}"); }
                }
            }
            AssertNoMisses(misses, "Character prefab references that aren't a GameObject");
        }

        [Test]
        public void WearablePrefabReferences_ResolveToWearables()
        {
            var misses = new List<string>();
            foreach (WearableItem wearableItem in LoadAllAssets<WearableItem>())
            {
                AssetReferenceGameObject prefabReference = wearableItem.GetWearablePrefab();
                if (!IsSet(prefabReference)) { continue; }

                GameObject wearablePrefab = prefabReference.editorAsset;
                if (wearablePrefab == null || !wearablePrefab.TryGetComponent(out Wearable _)) { misses.Add($"{wearableItem.name} -> {(wearablePrefab != null ? wearablePrefab.name : prefabReference.AssetGUID)}"); }
            }
            AssertNoMisses(misses, "Wearable prefab references without a Wearable component (WearablesLink warns + skips them)");
        }

        [Test]
        public void ZoneAudioReferences_ResolveToAudioClips()
        {
            var misses = new List<string>();
            foreach (Zone zone in LoadAllAssets<Zone>())
            {
                AssetReferenceAudioClip zoneAudio = zone.GetZoneAudio();
                if (IsSet(zoneAudio) && zoneAudio.editorAsset == null) { misses.Add($"{zone.name} -> {zoneAudio.AssetGUID}"); }
            }
            AssertNoMisses(misses, "Zone music references that aren't an AudioClip");
        }
        #endregion
    }
}
