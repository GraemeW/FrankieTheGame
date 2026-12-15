using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;

namespace Frankie.Tests.Editor
{
    public class AddressablesStartupResidencyTests
    {
        // Tested:
        //  - What boot loads (every Pack Together group + the bootstrap + first scenes) hard-references no on-demand (Pack Separately) entry outside the resident-on-purpose list
        //  - The resident-on-purpose list has no stale entries (each one is still pulled in at boot)
        // Not Tested:
        //  - Bundle sizes ~ a content build's Build Layout (see Addressables guidelines doc)
        //  - Code-driven loads at boot (e.g. a label load of a Pack Separately group) ~ only serialized hard references are walked
        // Notes:
        //  - Validates project data ~ a failure names the on-demand entry + the chain that pulls it in at boot
        //  - Scene references inside data (SceneReference's editor-only scene asset) aren't followed ~ scenes load by GUID, not as dependencies
        //  - Materials count only their shader's live textures ~ matches the build, which drops stale saved properties
        //  - Build-less stand-in for a startup budget:  an on-demand bundle pulled in at boot stays resident until quit

        // Const (note that paths are necessarily string ref and brittle, must be updated w/ project layout/re-configuration)
        private const string _bootstrapScenePath = "Assets/Scenes/Bootstrap.unity";
        private const string _firstScenePath = "Assets/Scenes/SplashScreen.unity";
        private const string _sceneExtension = ".unity";
        private const string _materialExtension = ".mat";
        [NoAutoStaticsCleanup] private static readonly Dictionary<string, string> _residentOnPurpose = new()
        {
            { "Assets/Game/CharacterObjects/PCs/Frankie", "Player.prefab (always in the party)" },
            { "Assets/z_Artwork/PixelArt/PCs/Francis", "Frankie's art (Player.prefab + Tokens.uss)" },
            { "Assets/z_Artwork/Music/Combat/Specialty-LevelUpVibin.mp3", "BackgroundMusic.levelUpAudio" },
            { "Assets/z_Artwork/Backgrounds/_Imported-Temp/041.png", "Tokens.uss naming backdrop + BattleUI default tile" },
            { "Assets/z_Artwork/Backgrounds/_Imported-Temp/167.png", "RadialShear material default (warmed, RenderingGroup)" }
        };

        #region Helpers
        private static AddressableAssetSettings GetSettings()
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            Assert.IsNotNull(settings, "No Addressables settings found");
            return settings;
        }

        private static bool IsBuiltGroup(AddressableAssetGroup group, out BundledAssetGroupSchema schema)
        {
            schema = group != null ? group.GetSchema<BundledAssetGroupSchema>() : null;
            return schema != null && schema.IncludeInBuild;
        }

        private static bool IsBootResidentGroup(AddressableAssetGroup group) => IsBuiltGroup(group, out BundledAssetGroupSchema schema) && schema.BundleMode == BundledAssetGroupSchema.BundlePackingMode.PackTogether;

        private static bool IsOnDemandGroup(AddressableAssetGroup group) => IsBuiltGroup(group, out BundledAssetGroupSchema schema) && schema.BundleMode != BundledAssetGroupSchema.BundlePackingMode.PackTogether;

        private static IEnumerable<string> GetBootRoots(AddressableAssetSettings settings)
        {
            var entries = new List<AddressableAssetEntry>();
            foreach (AddressableAssetGroup group in settings.groups.Where(IsBootResidentGroup))
            {
                foreach (AddressableAssetEntry entry in group.entries) { entry.GatherAllAssets(entries, true, true, false); }
            }
            return entries.Select(entry => entry.AssetPath).Append(_bootstrapScenePath).Append(_firstScenePath).Distinct();
        }
        
        private static string GetOwningEntryPath(AddressableAssetGroup group, string assetPath)
        {
            // Pack Separately ~ one bundle per explicit entry, so the entry that holds an asset is the bundle it loads (most specific wins)   
            return group.entries
                .Select(entry => entry.AssetPath)
                .Where(entryPath => assetPath == entryPath || assetPath.StartsWith(entryPath + "/"))
                .OrderByDescending(entryPath => entryPath.Length)
                .DefaultIfEmpty(assetPath)
                .First();
        }
        
        private static IEnumerable<string> GetDirectDependencies(string path)
        {
            if (Path.GetExtension(path) != _materialExtension) { return AssetDatabase.GetDependencies(path, false); }

            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null || material.shader == null) { return AssetDatabase.GetDependencies(path, false); }

            // A material's saved textures can outlive its shader's properties ~ the build drops those, only its shader + live textures count
            Shader shader = material.shader;
            var dependencies = new List<string> { AssetDatabase.GetAssetPath(shader) };
            for (var index = 0; index < shader.GetPropertyCount(); index++)
            {
                if (shader.GetPropertyType(index) != ShaderPropertyType.Texture) { continue; }
                Texture texture = material.GetTexture(shader.GetPropertyNameId(index));
                if (texture != null) { dependencies.Add(AssetDatabase.GetAssetPath(texture)); }
            }
            return dependencies.Where(dependency => !string.IsNullOrEmpty(dependency) && dependency != path);
        }

        private static Dictionary<string, string> WalkBootDependencies(IEnumerable<string> roots)
        {
            // Asset path -> the asset that pulled it in (null for a root)
            var pulledBy = new Dictionary<string, string>();
            var pending = new Queue<string>();
            foreach (string root in roots)
            {
                if (pulledBy.TryAdd(root, null)) { pending.Enqueue(root); }
            }
            while (pending.Count > 0)
            {
                string path = pending.Dequeue();
                foreach (string dependency in GetDirectDependencies(path))
                {
                    if (Path.GetExtension(dependency) == _sceneExtension) { continue; }
                    if (pulledBy.TryAdd(dependency, path)) { pending.Enqueue(dependency); }
                }
            }
            return pulledBy;
        }

        private static string DescribeChain(Dictionary<string, string> pulledBy, string assetPath)
        {
            var chain = new List<string>();
            for (string path = assetPath; path != null; path = pulledBy[path]) { chain.Add(Path.GetFileName(path)); }
            chain.Reverse();
            return string.Join(" -> ", chain);
        }

        private static Dictionary<string, string> GetOnDemandEntriesAtBoot(out Dictionary<string, string> pulledBy)
        {
            AddressableAssetSettings settings = GetSettings();
            pulledBy = WalkBootDependencies(GetBootRoots(settings));

            // On-demand entry path -> its first asset pulled in at boot
            var onDemandEntries = new Dictionary<string, string>();
            foreach ((string assetPath, string pulledByPath) in pulledBy)
            {
                if (pulledByPath == null) { continue; } // A root
                AddressableAssetEntry entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(assetPath), true);
                if (entry == null || !IsOnDemandGroup(entry.parentGroup)) { continue; }
                onDemandEntries.TryAdd(GetOwningEntryPath(entry.parentGroup, assetPath), assetPath);
            }
            return onDemandEntries;
        }
        #endregion

        #region Tests
        [Test]
        public void BootDependencies_PullInNoUnexpectedOnDemandEntries()
        {
            Dictionary<string, string> onDemandEntries = GetOnDemandEntriesAtBoot(out Dictionary<string, string> pulledBy);

            List<string> unexpected = onDemandEntries
                .Where(pair => !_residentOnPurpose.ContainsKey(pair.Key))
                .Select(pair => $"{pair.Key}\n    via {DescribeChain(pulledBy, pair.Value)}")
                .ToList();
            Assert.IsEmpty(unexpected, $"On-demand entries loaded at boot (resident until quit) ~ use an AssetReference, split the entry, or add it to the resident-on-purpose list:\n{string.Join("\n", unexpected)}");
        }

        [Test]
        public void ResidentOnPurposeList_HasNoStaleEntries()
        {
            Dictionary<string, string> onDemandEntries = GetOnDemandEntriesAtBoot(out _);

            List<string> stale = _residentOnPurpose.Keys.Where(entryPath => !onDemandEntries.ContainsKey(entryPath)).ToList();
            Assert.IsEmpty(stale, $"Resident-on-purpose entries no longer loaded at boot ~ remove them from the list:\n{string.Join("\n", stale)}");
        }
        #endregion
    }
}
