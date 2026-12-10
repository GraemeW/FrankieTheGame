using System;
using System.Collections;
using Unity.Scripting.LifecycleManagement;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;
using LowDefMustard.Core;
using LowDefMustard.Utils;

namespace LowDefMustard.Zones
{
    public static partial class AddressableSceneLoader
    {
        // Notes:
        //  - Scenes load as Addressables entries keyed by the scene asset's GUID ~ survives renames + moves
        //  - Single mode:  Addressables releases the previous scene's handle itself, so critical to never mix in SceneManager.LoadScene*
        //  - onSceneLive runs in sceneLoaded (after the new scene's Awake/OnEnable, before its Start), while isLoadingScene is still set
        //      - sceneLoaded handlers subscribed at startup (e.g. reference refreshes) run before it, since this one subscribes per load

        // Static State
        [AutoStaticsCleanup] private static Action _pendingSceneLive;

        public static IEnumerator LoadSceneAsync(string sceneGuid, Action<bool> onLoadComplete, Action onSceneLive = null)
        {
            if (string.IsNullOrWhiteSpace(sceneGuid))
            {
                LDMLog.Warning(LDMLogCategory.Zones, "Cannot load a scene without a GUID. Ignoring the request.");
                onLoadComplete?.Invoke(false);
                yield break;
            }

            yield return LocalizationSettings.InitializationOperation; // Synchronous Addressables loads (WaitForCompletion, LocalizedString.GetLocalizedString on an unloaded table) deadlock inside a scene load from a bundle (so yield prior to scene load)
            
            AddressablesSceneLoadState.isLoadingScene = true;
            _pendingSceneLive = onSceneLive;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            
            AsyncOperationHandle<SceneInstance> handle = Addressables.LoadSceneAsync(sceneGuid, LoadSceneMode.Single);
            yield return handle;
            EndSceneLoad(); // Also clears the flag if onSceneLive aborted (or sceneLoaded never came, e.g. a failed load)
            if (handle.Status == AsyncOperationStatus.Succeeded)
            {
                onLoadComplete?.Invoke(true);
                yield break;
            }

            LDMLog.Warning(LDMLogCategory.Zones, $"Failed to load scene '{sceneGuid}' through Addressables ({handle.OperationException?.Message}). Check it's an Addressables scene entry in a group with Include GUIDs in Catalogue.");
            Addressables.Release(handle);
            onLoadComplete?.Invoke(false);
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode loadSceneMode)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Action onSceneLive = _pendingSceneLive;
            _pendingSceneLive = null;
            onSceneLive?.Invoke();
            AddressablesSceneLoadState.isLoadingScene = false;
        }

        private static void EndSceneLoad()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            _pendingSceneLive = null;
            AddressablesSceneLoadState.isLoadingScene = false;
        }
    }
}
