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
        // Note:  Internal fields/methods for test visibility
        
        // State
        public Action<Zone, bool> sceneLoadFadeProvider;
        private Coroutine hostedSceneLoad;
        private bool holdsLoadingFlag; // Set once the hosted load acquires the flag ~ a load still on its way to the guard (or refused there) holds nothing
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
        [AutoStaticsCleanup] protected internal static bool isCurrentlyLoading = false;
        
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
            HaltHostedSceneLoad();
            HaltDelayedDestroy();
        }

        protected virtual void OnDestroy()
        {
            if (activeSceneLoaderBase == this) { activeSceneLoaderBase = null; }
        }
        #endregion
        
        #region GettersSetters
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
        
        internal static IEnumerator LoadZoneAsync(Zone zone, float delayTime, Action onLoadStarted, Action<bool> onLoadComplete)
        {
            if (zone == null) { LDMLog.Error(LDMLogCategory.Zones, "Cannot load a scene for a null zone. Ignoring the request."); onLoadComplete?.Invoke(false); yield break; }
            if (!TryGetZoneSceneGuid(zone, out string sceneGuid)) { onLoadComplete?.Invoke(false); yield break; }
            yield return LoadSceneCoreAsync(zone, sceneGuid, delayTime, onLoadStarted, onLoadComplete);
        }
        
        public static IEnumerator LoadSceneByGuidAsync(string sceneGuid, Action<bool> onLoadComplete)
        {
            if (string.IsNullOrWhiteSpace(sceneGuid)) { LDMLog.Warning(LDMLogCategory.Zones, "Cannot load a scene without a GUID. Ignoring the request."); onLoadComplete?.Invoke(false); yield break; }
            yield return LoadSceneCoreAsync(Zone.GetFromSceneGuid(sceneGuid), sceneGuid, 0f, null, onLoadComplete);
        }

        public static void QueueDelayedDestroy(IList<GameObject> entries)
        {
            if (activeSceneLoaderBase == null) { activeSceneLoaderBase = FindSceneLoader(); }
            if (activeSceneLoaderBase == null) { return; }
            activeSceneLoaderBase.StartDelayedDestroy(entries);
        }
        
        internal static void AbandonLoadInProgress()
        {
            if (!isCurrentlyLoading) { return; }
            isCurrentlyLoading = false;
            LDMLog.Warning(LDMLogCategory.Zones, $"A scene load was stopped part-way (Host was disabled or destroyed). Its completion callback won't run, and the scene may still finish loading.");
        }
        #endregion
        
        #region PrivateSupport
        private static IEnumerator LoadSceneCoreAsync(Zone zone, string sceneGuid, float delayTime, Action onLoadStarted, Action<bool> onLoadComplete)
        {
            string sceneLabel = zone != null ? $"zone '{zone.name}'" : $"scene '{sceneGuid}'"; // No zone ~ e.g. an editor debug scene
            if (isCurrentlyLoading) { LDMLog.Info(LDMLogCategory.Zones, $"Already loading a scene. Ignoring the request to load {sceneLabel}."); onLoadComplete?.Invoke(false); yield break; }

            isCurrentlyLoading = true;
            onLoadStarted?.Invoke();
            if (delayTime > 0f) { yield return new WaitForSeconds(delayTime); }
            SetLastZone(); // Before the load ~ leavingZone listeners need the old scene
            var isLoaded = false;
            yield return AddressableSceneLoader.LoadSceneAsync(sceneGuid, result => isLoaded = result);
            if (isLoaded)
            {
                SetCurrentZone(zone);
                LDMLog.Important(LDMLogCategory.Zones, $"Loaded {sceneLabel}.");
                yield return PrepareLoadedSceneOnActiveLoader();
            }
            else { LDMLog.Warning(LDMLogCategory.Zones, $"Couldn't load {sceneLabel} - staying in the current scene.", zone); }
            isCurrentlyLoading = false;
            onLoadComplete?.Invoke(isLoaded);
        }

        private static IEnumerator PrepareLoadedSceneOnActiveLoader()
        {
            if (activeSceneLoaderBase == null) { activeSceneLoaderBase = FindSceneLoader(); }
            if (activeSceneLoaderBase == null) { yield break; } // e.g. tests
            yield return activeSceneLoaderBase.PrepareLoadedScene();
        }

        internal void StartHostedZoneLoad(Zone zone, float delayTime, Action<bool> onLoadComplete)
        {
            if (!isActiveAndEnabled) { LDMLog.Warning(LDMLogCategory.Zones, "The scene loader is disabled, so it can't run the scene load. Ignoring the request.", this); onLoadComplete?.Invoke(false); return; }
            if (hostedSceneLoad != null) { StopCoroutine(hostedSceneLoad); } // this is necessarily a finished load ~ a running one holds the flag, which refuses new requests upstream
            hostedSceneLoad = StartCoroutine(RunHostedZoneLoad(zone, delayTime, onLoadComplete));
        }

        private IEnumerator RunHostedZoneLoad(Zone zone, float delayTime, Action<bool> onLoadComplete)
        {
            yield return LoadZoneAsync(zone, delayTime, () => holdsLoadingFlag = true, isLoaded => { holdsLoadingFlag = false; onLoadComplete?.Invoke(isLoaded); });
            hostedSceneLoad = null;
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
        
        private void HaltHostedSceneLoad()
        {
            if (hostedSceneLoad != null) { StopCoroutine(hostedSceneLoad); }
            hostedSceneLoad = null;
            if (!holdsLoadingFlag) { return; }
            holdsLoadingFlag = false;
            AbandonLoadInProgress();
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
            if (isCurrentlyLoading) { LDMLog.Info(LDMLogCategory.Zones, $"Already loading a scene. Ignoring the request to load scene type '{sceneType}'."); return; }
            
            if (activeSceneLoader == null) { activeSceneLoader = FindSceneLoader<TSceneType>(); }
            if (activeSceneLoader == null) { LDMLog.Error(LDMLogCategory.Zones, $"No scene loader found (tag: '{sceneLoaderTag}'). Cannot load scene type '{sceneType}'."); return; }
            activeSceneLoader.StartSceneLoad(sceneType, sceneLoadRequest);
        }
        #endregion
        
        #region PrivateSupport
        private void StartSceneLoad(TSceneType sceneType, SceneLoadRequest sceneLoadRequest)
        {
            Zone zone = ReconcileZone(sceneType);
            if (zone == null) { LDMLog.Error(LDMLogCategory.Zones, $"No zone mapped to scene type '{sceneType}'. Add it to the scene loader's zone scene type lookup.", this); return; }

            if (sceneLoadRequest.useFader && sceneLoadFadeProvider != null)
            {
                // Standard Behaviour:  Load to GameOver scene while skipping session saving
                // From GameOver scene only player will be present, and we can save session to carry over player exp, etc.
                bool saveSession = true;
                if (IsGameOverSceneType(sceneType)) { saveSession = ShouldSaveSessionOnGameOver(); }
                sceneLoadFadeProvider.Invoke(zone, saveSession);
            }
            else
            {
                Action sceneLoadedCallback = sceneLoadRequest.sceneLoadedCallback;
                StartHostedZoneLoad(zone, sceneLoadRequest.delayTime, isLoaded => { if (isLoaded) { sceneLoadedCallback?.Invoke(); } }); // Skips the callback on fail
            }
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
