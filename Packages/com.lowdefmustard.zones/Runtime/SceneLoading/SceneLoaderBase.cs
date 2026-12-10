using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using LowDefMustard.Core;
using LowDefMustard.Utils;

namespace LowDefMustard.Zones
{
    public abstract partial class SceneLoaderBase : MonoBehaviour
    {
        // Notes:
        //  - Scene loader should be used to host every scene load ~ activeLoad is only set by TryLoad (a new one per load) + cleared by CompleteLoad
        //  - Internal fields/methods for test visibility

        // State
        internal bool isLoading;
        private ActiveLoad activeLoad;
        private Coroutine delayedDestroyRoutine;
        private readonly List<GameObject> pendingDestroys = new();

        #region StaticFind
        protected const string sceneLoaderTag = "SceneLoader";
        public static SceneLoaderBase FindSceneLoader()
        {
            // Generic (non-typed) finder - Typed finder below
            var sceneLoaderGameObject = GameObject.FindGameObjectWithTag(sceneLoaderTag);
            return sceneLoaderGameObject != null ? sceneLoaderGameObject.GetComponent<SceneLoaderBase>() : null;
        }
        #endregion
        
        // Static State
        [AutoStaticsCleanup] internal static SceneLoaderBase activeSceneLoaderBase;
        [AutoStaticsCleanup] internal static Zone lastZone;
        [AutoStaticsCleanup] internal static Zone currentZone;
        
        // External Hooks
        [AutoStaticsCleanup] public static Func<Zone> demoZoneOverrideProvider;
        
        // Events
        [AutoStaticsCleanup] public static event Action<Zone> leavingZone;
        [AutoStaticsCleanup] public static event Action<Zone> zoneUpdated;
        
        #region UnityMethods
        protected virtual void Awake()
        {
            // SceneLoader is included in PersistentObjects and thus a singleton by standard implementation
            // So:  Establish sceneLoader in static state for public method calls
            // Note:  Typed version is instantiated below
            activeSceneLoaderBase = this;
        }

        protected virtual void OnDisable()
        {
            HaltSceneLoad();
            HaltDelayedDestroy();
        }

        protected virtual void OnDestroy()
        {
            if (activeSceneLoaderBase == this) { activeSceneLoaderBase = null; }
        }
        #endregion
        
        #region GettersSetters
        private static string GetSceneLabel(Zone zone, string sceneGuid) => zone != null ? $"zone '{zone.name}'" : $"scene '{sceneGuid}'";
        
        public static Zone GetCurrentZone()
        {
            if (currentZone == null) { currentZone = Zone.GetFromSceneName(SceneManager.GetActiveScene().name); }
            return currentZone;
        }
        
        internal static void SetCurrentZone(Zone zone)
        {
            currentZone = zone;
            zoneUpdated?.Invoke(currentZone);
        }

        internal static void SetLastZone()
        {
            lastZone = currentZone;
            leavingZone?.Invoke(lastZone);
        }
        
        public static bool TryGetCurrentSceneGuid(out string sceneGuid)
        {
            Zone zone = GetCurrentZone();
            if (zone != null) { zone.GetSceneReference().TryGetSceneGuid(out sceneGuid); }
            else
            {
#if UNITY_EDITOR
                // Editor-only fallback for zone-less scenes (e.g. debug scenes)
                sceneGuid = UnityEditor.AssetDatabase.AssetPathToGUID(SceneManager.GetActiveScene().path);
#else
                sceneGuid = null;
#endif
            }
            if (!string.IsNullOrWhiteSpace(sceneGuid)) { return true; }
            
            LDMLog.Warning(LDMLogCategory.Zones, "Couldn't find the current scene's GUID.");
            sceneGuid = null;
            return false;
        }
        
        private static bool TryGetZoneSceneGuid(Zone zone, out string sceneGuid)
        {
            if (zone.GetSceneReference().TryGetSceneGuid(out sceneGuid)) { return true; }
            LDMLog.Warning(LDMLogCategory.Zones, $"Zone '{zone.name}' has no scene GUID, so its scene can't load. Staying in the current scene. Re-link the zone's scene in the editor.", zone);
            return false;
        }
        #endregion
        
        #region PrimaryAccess
        protected virtual IEnumerator PrepareLoadedScene() { yield break; }
        
        public static bool IsCurrentlyLoading()
        {
            if (activeSceneLoaderBase == null) { activeSceneLoaderBase = FindSceneLoader(); }
            return activeSceneLoaderBase != null && activeSceneLoaderBase.isLoading;
        }
        
        internal bool TryLoadZone(Zone zone, float delayTime, Action<bool> onLoadComplete, ISceneRestore restore = null)
        {
            if (zone == null) { LDMLog.Error(LDMLogCategory.Zones, "Cannot load a scene for a null zone. Ignoring the request.", this); return false; }
            if (!TryGetZoneSceneGuid(zone, out string sceneGuid)) { return false; }
            return TryLoad(zone, sceneGuid, delayTime, onLoadComplete, restore);
        }

        public bool TryLoadScene(string sceneGuid, Action<bool> onLoadComplete, ISceneRestore restore = null)
        {
            // By scene GUID (e.g. a save's last scene) ~ a scene without a zone (e.g. an editor debug scene) still loads, leaving no current zone
            if (string.IsNullOrWhiteSpace(sceneGuid)) { LDMLog.Warning(LDMLogCategory.Zones, "Cannot load a scene without a GUID. Ignoring the request.", this); return false; }
            return TryLoad(Zone.GetFromSceneGuid(sceneGuid), sceneGuid, 0f, onLoadComplete, restore);
        }

        public static void QueueDelayedDestroy(IList<GameObject> entries)
        {
            if (activeSceneLoaderBase == null) { activeSceneLoaderBase = FindSceneLoader(); }
            if (activeSceneLoaderBase == null) { return; }
            activeSceneLoaderBase.StartDelayedDestroy(entries);
        }
        #endregion

        #region PrivateSupport
        private bool TryLoad(Zone zone, string sceneGuid, float delayTime, Action<bool> onLoadComplete, ISceneRestore restore)
        {
            string sceneLabel = GetSceneLabel(zone, sceneGuid);
            if (!isActiveAndEnabled) { LDMLog.Warning(LDMLogCategory.Zones, $"The scene loader is disabled, so it can't load {sceneLabel}. Ignoring the request.", this); return false; }
            if (isLoading) { LDMLog.Info(LDMLogCategory.Zones, $"Already loading a scene. Ignoring the request to load {sceneLabel}.", this); return false; }

            isLoading = true;
            var load = new ActiveLoad(restore, onLoadComplete);
            activeLoad = load;
            load.SetRoutine(StartCoroutine(LoadScene(zone, sceneGuid, delayTime, load))); // On the local reference ~ load that completes inside StartCoroutine has already cleared activeLoad
            return true;
        }
        
        private IEnumerator LoadScene(Zone zone, string sceneGuid, float delayTime, ActiveLoad load)
        {
            if (delayTime > 0f) { yield return new WaitForSeconds(delayTime); }
            
            // Preload  + Announce Departure
            ISceneRestore restore = load.GetRestore();
            if (restore != null) { yield return restore.PreloadBeforeLoad(zone); } // For assets required available on scene up (after Awake/OnEnable, before Start)
            SetLastZone(); // Before the load ~ leavingZone listeners need the old scene
            
            // Scene Load 
            var isLoaded = false;
            yield return AddressableSceneLoader.LoadSceneAsync(sceneGuid, result => isLoaded = result, () => OnSceneLive(load));
            
            // Scene Initialization
            if (isLoaded)
            {
                load.MarkSceneLive(); // Backstop, nominally handled via OnSceneLive callback
                SetCurrentZone(zone); // After the new scene's Start
                LDMLog.Important(LDMLogCategory.Zones, $"Loaded {GetSceneLabel(zone, sceneGuid)}.");
                yield return PrepareLoadedScene(); // For assets OK-to-load after scene up (after Start)
            }
            else { LDMLog.Warning(LDMLogCategory.Zones, $"Couldn't load {GetSceneLabel(zone, sceneGuid)} - staying in the current scene.", zone); }

            // Close-out + Callbacks
            CompleteLoad(isLoaded);
        }

        private void OnSceneLive(ActiveLoad load)
        {
            if (!isLoading || activeLoad != load) { return; } // Halted before the scene went live ~ reported as failed, so no restore
            load.GoLive();
        }

        private void CompleteLoad(bool isLoaded)
        {
            // Released first, so the caller's completion runs with the load released
            ActiveLoad load = activeLoad;
            isLoading = false;
            activeLoad = null;
            load?.Complete(isLoaded);
        }

        private void StartDelayedDestroy(IList<GameObject> entries)
        {
            if (!isActiveAndEnabled) { return; } // A disabled loader only happens on teardown, which destroys the entries anyway
            pendingDestroys.AddRange(entries);
            delayedDestroyRoutine ??= StartCoroutine(DelayedDestroy());
        }

        private IEnumerator DelayedDestroy()
        {
            yield return null;
            delayedDestroyRoutine = null;
            foreach (GameObject entry in pendingDestroys)
            {
                if (entry != null) { Destroy(entry); }
            }
            pendingDestroys.Clear();
        }
        
        private void HaltDelayedDestroy()
        {
            if (delayedDestroyRoutine != null) { StopCoroutine(delayedDestroyRoutine); }
            delayedDestroyRoutine = null;
            pendingDestroys.Clear();
        }
        
        private void HaltSceneLoad()
        {
            Coroutine routine = activeLoad?.GetRoutine();
            if (routine != null) { StopCoroutine(routine); }
            if (!isLoading) { return; }

            bool isSceneLive = activeLoad != null && activeLoad.IsSceneLive();
            LDMLog.Warning(LDMLogCategory.Zones, isSceneLive
                ? "A scene load was stopped part-way (the scene loader was disabled or destroyed). The new scene is live, so it reports as loaded, but its preparation didn't finish."
                : "A scene load was stopped part-way (the scene loader was disabled or destroyed). It reports as failed, and the scene may still finish loading.", this);
            CompleteLoad(isSceneLive);
        }
        #endregion
    }
    
    public abstract partial class SceneLoaderBase<TSceneType> : SceneLoaderBase where TSceneType : struct, Enum
    {
        // Note:  Internal fields/methods for test visibility
        
        // Tunables
        [Header("Core Scene Listing")]
        [EnumKeyedCollection][SerializeField] internal ZoneSceneTypeLookup<TSceneType> zoneSceneTypeLookup;
        
        // Static
        [AutoStaticsCleanup] internal static SceneLoaderBase<TSceneType> activeSceneLoader;
        private static SceneLoaderBase<T> FindSceneLoader<T>()  where T : struct, Enum
        {
            // Generic (non-typed) finder - Typed finder below
            var sceneLoaderGameObject = GameObject.FindGameObjectWithTag(sceneLoaderTag);
            return sceneLoaderGameObject != null ? sceneLoaderGameObject.GetComponent<SceneLoaderBase<T>>() : null;
        }
        
        #region UnityMethods
        protected override void Awake()
        {
            base.Awake();
            activeSceneLoader = this;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (activeSceneLoader == this) { activeSceneLoader = null; }
        }
        #endregion
        
        #region ProtectedAbstractMethods
        protected virtual bool IsNewGameSceneType(TSceneType sceneType) => false;
        protected virtual bool IsGameOverSceneType(TSceneType sceneType)  => false;
        protected virtual bool ShouldSaveSessionOnGameOver() => false;
        #endregion
        
        #region SupplementaryAccess
        public static void LoadSceneByType(TSceneType sceneType, SceneLoadRequest sceneLoadRequest)
        {
            if (!TryStartLoadSceneByType(sceneType, sceneLoadRequest)) { sceneLoadRequest.sceneLoadFailedCallback?.Invoke(); }
        }

        private static bool TryStartLoadSceneByType(TSceneType sceneType, SceneLoadRequest sceneLoadRequest)
        {
            // false = nothing started (the caller reports the failure);  once started, the load's completion reports either outcome
            if (!TryGetSceneTypeZone(sceneType, out SceneLoaderBase<TSceneType> sceneLoader, out Zone zone)) { return false; }

            Action sceneLoadedCallback = sceneLoadRequest.sceneLoadedCallback;
            Action sceneLoadFailedCallback = sceneLoadRequest.sceneLoadFailedCallback;
            return sceneLoader.TryLoadZone(zone, sceneLoadRequest.delayTime, isLoaded =>
            {
                if (isLoaded) { sceneLoadedCallback?.Invoke(); }
                else { sceneLoadFailedCallback?.Invoke(); }
            });
        }

        internal static bool TryGetSceneTypeFadeTarget(TSceneType sceneType, out Zone zone, out bool shouldSaveSession)
        {
            shouldSaveSession = false;
            if (!TryGetSceneTypeZone(sceneType, out SceneLoaderBase<TSceneType> sceneLoader, out zone)) { return false; }

            // Standard Behaviour:  Load to GameOver scene while skipping session saving
            // From GameOver scene only player will be present, and we can save session to carry over player exp, etc.
            shouldSaveSession = !sceneLoader.IsGameOverSceneType(sceneType) || sceneLoader.ShouldSaveSessionOnGameOver();
            return true;
        }
        #endregion
        
        #region PrivateSupport
        private static bool TryGetSceneTypeZone(TSceneType sceneType, out SceneLoaderBase<TSceneType> sceneLoader, out Zone zone)
        {
            zone = null;
            if (activeSceneLoader == null) { activeSceneLoader = FindSceneLoader<TSceneType>(); }
            sceneLoader = activeSceneLoader;
            if (sceneLoader == null) { LDMLog.Error(LDMLogCategory.Zones, $"No scene loader found (tag: '{sceneLoaderTag}'). Cannot load scene type '{sceneType}'."); return false; }
            if (sceneLoader.isLoading) { LDMLog.Info(LDMLogCategory.Zones, $"Already loading a scene. Ignoring the request to load scene type '{sceneType}'.", sceneLoader); return false; }

            zone = sceneLoader.ReconcileZone(sceneType);
            if (zone == null) { LDMLog.Error(LDMLogCategory.Zones, $"No zone mapped to scene type '{sceneType}'. Add it to the scene loader's zone scene type lookup.", sceneLoader); return false; }
            return true;
        }

        private Zone ReconcileZone(TSceneType sceneType)
        {
            Zone zone = null;
            if (IsNewGameSceneType(sceneType))
            {
                zone = demoZoneOverrideProvider?.Invoke();
                if (zone != null) { return zone; }
            }

            foreach ((TSceneType candidateType, Zone candidateZone) in zoneSceneTypeLookup)
            {
                if (EqualityComparer<TSceneType>.Default.Equals(sceneType, candidateType)) { return candidateZone; }
            }
            return zone;
        }
        #endregion
    }
}
