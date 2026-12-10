using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Utils.Tests;
using LowDefMustard.Zones.Editor;

namespace LowDefMustard.Zones.Tests.Editor
{
    public class MultiZoneViewerZoneScenePathsTests
    {
        // Tested:
        //  - GetZoneScenePaths (the non-crawl capture's scene list) - a zone whose scene is loadable is listed by its scene path
        //  - Skips a zone without a scene, a scene that isn't loadable, and a null zone
        //  - Two zones on one scene list it once;  paths sorted (ordinal)
        // Not Tested:
        //  - project-wide wrapper ~ AssetDatabase.FindAssets for zones + AddressableSceneEntries.IsLoadableScene (covered by project-specific AddressableScenesValidationTests)
        // Note:  Uses in-memory zones + stand-in loadable check ~ no scene or Addressables entry needed (i.e. since a scratch scene can't be created in Edit Mode over an unsaved untitled scene)

        // Const
        private const string _loadableGuidA = "0000000000000000000000000000000a";
        private const string _loadableGuidB = "0000000000000000000000000000000b";
        private const string _unloadableGuid = "0000000000000000000000000000000c";
        private const string _scenePathA = "Assets/Scenes/A_Scene.unity";
        private const string _scenePathB = "Assets/Scenes/B_Scene.unity";
        private const string _unloadableScenePath = "Assets/Scenes/C_Scene.unity";
        [NoAutoStaticsCleanup] private static readonly Func<string, bool> _isLoadableScene = sceneGuid => sceneGuid is _loadableGuidA or _loadableGuidB;

        // State
        private readonly TestObjectTracker tracker = new();

        #region Setup
        [TearDown]
        public void TearDown()
        {
            tracker.DestroyAll();
        }
        #endregion

        #region Helpers
        private Zone CreateZone(string scenePath = null, string sceneGuid = null)
        {
            var zone = tracker.Create<Zone>();
            zone.preventLocalizationForTests = true;
            if (scenePath != null) { zone.sceneReference = new SceneReference(System.IO.Path.GetFileNameWithoutExtension(scenePath)) { scenePath = scenePath, sceneGuid = sceneGuid }; }
            return zone;
        }
        #endregion

        #region Tests
        [Test]
        public void GetZoneScenePaths_LoadableZoneScene_IsListed()
        {
            List<string> scenePaths = MultiZoneViewer.GetZoneScenePaths(new[] { CreateZone(_scenePathA, _loadableGuidA) }, _isLoadableScene);

            CollectionAssert.AreEqual(new[] { _scenePathA }, scenePaths);
        }

        [Test]
        public void GetZoneScenePaths_UnloadableOrMissingScenes_AreSkipped()
        {
            Zone[] zones = { CreateZone(), CreateZone(_unloadableScenePath, _unloadableGuid), null, CreateZone(_scenePathA, _loadableGuidA) };

            List<string> scenePaths = MultiZoneViewer.GetZoneScenePaths(zones, _isLoadableScene);

            CollectionAssert.AreEqual(new[] { _scenePathA }, scenePaths);
        }

        [Test]
        public void GetZoneScenePaths_TwoZonesOnOneScene_ListsItOnce()
        {
            List<string> scenePaths = MultiZoneViewer.GetZoneScenePaths(new[] { CreateZone(_scenePathA, _loadableGuidA), CreateZone(_scenePathA, _loadableGuidA) }, _isLoadableScene);

            CollectionAssert.AreEqual(new[] { _scenePathA }, scenePaths);
        }

        [Test]
        public void GetZoneScenePaths_UnsortedZones_ListsPathsSorted()
        {
            List<string> scenePaths = MultiZoneViewer.GetZoneScenePaths(new[] { CreateZone(_scenePathB, _loadableGuidB), CreateZone(_scenePathA, _loadableGuidA) }, _isLoadableScene);

            CollectionAssert.AreEqual(new[] { _scenePathA, _scenePathB }, scenePaths);
        }
        #endregion
    }
}
