using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using LowDefMustard.Utils;

namespace LowDefMustard.Zones.Tests
{
    public sealed class TestSceneRestore : ISceneRestore
    {
        // Const
        public const string preloadStep = "preload";
        public const string restoreStep = "restore";

        // State
        public List<string> steps;
        public SceneLoaderBase loader;
        
        public bool holdPreload;
        public bool isPreloading;
        public Zone preloadZone;
        public string activeSceneAtPreloadEnd;
        public bool isLoadingSceneAtPreloadEnd;
        
        public int restoreCount;
        public int restoreFrame = -1;
        public string activeSceneAtRestore;
        public bool isLoadingSceneAtRestore;
        public bool loadHeldAtRestore;
        public int sceneStartsAtRestore = -1;

        public IEnumerator PreloadBeforeLoad(Zone targetZone)
        {
            isPreloading = true;
            preloadZone = targetZone;
            yield return null; // The load waits on this yield
            while (holdPreload) { yield return null; }
            isPreloading = false;
            activeSceneAtPreloadEnd = SceneManager.GetActiveScene().name;
            isLoadingSceneAtPreloadEnd = AddressablesSceneLoadState.isLoadingScene;
            steps?.Add(preloadStep);
        }

        public void RestoreOnSceneLive()
        {
            restoreCount++;
            restoreFrame = Time.frameCount;
            activeSceneAtRestore = SceneManager.GetActiveScene().name;
            isLoadingSceneAtRestore = AddressablesSceneLoadState.isLoadingScene;
            loadHeldAtRestore = loader != null && loader.isLoading;
            sceneStartsAtRestore = SceneStartProbe.startCount;
            steps?.Add(restoreStep);
        }
    }
}
