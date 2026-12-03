using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using LowDefMustard.Core;
using LowDefMustard.Utils;

namespace LowDefMustard.Zones
{
    public abstract partial class FaderBase<TTransitionType> : MonoBehaviour where TTransitionType : struct, Enum
    {
        // Note:  Internal fields/methods for test visibility
        // Note:  View-agnostic ~ the fade overlay(s) are owned by the implementer (see SetOverlayAlpha / ResetOverlays)
        
        // Tunables
        [Header("Hookups")]
        [SerializeField] private SceneLoaderBase sceneLoader;
        [Header("Fader Properties")]
        [SerializeField] internal float fadeInTimer = 2.0f;
        [SerializeField] internal float fadeOutTimer = 1.0f;
        [SerializeField] internal float zoneFadeTimerMultiplier = 0.25f;

        // Const
        private const string _faderTag = "Fader";

        // Editor Field References
        internal const string sceneLoaderField = nameof(sceneLoader);
        
        // Static State
        [AutoStaticsCleanup] internal static FaderBase<TTransitionType> activeFader;
        
        // State
        private FadePhase phase = FadePhase.Idle;
        private Coroutine activeFade;
        private int fadeRunId; // Bumped on every stop ~ a zone fade's load completion checks its fade is still the one running
        private readonly List<Action> fadePeakActions = new();
        
        // Cached References
        private ReInitLazyValue<SceneLoaderBase> activeSceneLoader;

        // Events
        public event Action<TTransitionType> fadingIn;

        #region StaticCallers
        public static bool Fade(TTransitionType transitionType, FaderEventTriggers<TTransitionType> faderEventTriggers)
        {
            if (activeFader == null) { activeFader = TryFindFader(); }
            if (activeFader == null || activeFader.IsFading()) { return false; }
            
            activeFader.RunFade(activeFader.FadeRoutine(transitionType, faderEventTriggers));
            return true;
        }
        
        public static bool FadeAndHold(float holdSeconds, FaderEventTriggers<TTransitionType> faderEventTriggers)
        {
            if (activeFader == null) { activeFader = TryFindFader(); }
            if (activeFader == null || activeFader.IsFading()) { return false; }
            
            activeFader.RunFade(activeFader.FadeRoutine(activeFader.GetSceneLoadTransitionType(), faderEventTriggers, holdSeconds)); // Re-use zone-based fading (black screen)
            return true;
        }

        public static bool FadeToZone(Zone nextZone, FaderEventTriggers<TTransitionType> faderEventTriggers, bool saveSession = true)
        {
            if (activeFader == null) { activeFader = TryFindFader(); }
            if (activeFader == null || activeFader.IsFading() || activeFader.IsSceneLoaderBusy()) { return false; }
            
            activeFader.RunFade(activeFader.FadeToZoneRoutine(nextZone, faderEventTriggers, saveSession));
            return true;
        }
        
        public static bool FadeOutFromPeak()
        {
            // Note:  Interrupts a running fade
            if (activeFader == null) { activeFader = TryFindFader(); }
            if (activeFader == null) { return false; }
            
            activeFader.RunFade(activeFader.FadeOutFromPeakRoutine());
            return true;
        }

        public static void FadeToSceneType<TSceneType>(TSceneType sceneType, Action onLoadFailed = null) where TSceneType : struct, Enum
        {
            // Note:  Interrupts a running fade ~ no fader -> fallback to plain load (onLoadFailed will not be called if a later fade then interrupts this one)
            if (!TryStartFadeToSceneType(sceneType, onLoadFailed)) { onLoadFailed?.Invoke(); }
        }
        
        public static bool HoldAtPeak()
        {
            // Note:  Interrupts a running fade ~ holds the overlay up until a fade replaces it, e.g. FadeOutFromPeak
            if (activeFader == null) { activeFader = TryFindFader(); }
            if (activeFader == null) { return false; }
            
            activeFader.StopActiveFade();
            activeFader.SnapToPeak();
            return true;
        }

        public static bool TryQueueAtFadePeak(Action action)
        {
            // Note: One-shot; queued actions get triggered/cleared on peak *or* on fader disable/destruction
            if (action == null) { return false; }
            if (activeFader == null || activeFader.phase != FadePhase.FadingIn) { return false; }

            activeFader.fadePeakActions.Add(action);
            return true;
        }

        private static FaderBase<TTransitionType> TryFindFader()
        {
            var faderGameObject = GameObject.FindGameObjectWithTag(_faderTag);
            FaderBase<TTransitionType> fader = faderGameObject != null ? faderGameObject.GetComponent<FaderBase<TTransitionType>>() : null;
            if (fader == null) { LDMLog.Warning(LDMLogCategory.Zones, $"No fader found (tag: '{_faderTag}'). Skipping the fade."); }
            return fader;
        }
        #endregion

        #region UnityMethods
        protected virtual void Awake()
        {
            activeSceneLoader ??= new ReInitLazyValue<SceneLoaderBase>(FindSceneLoader);
        }

        protected virtual void Start()
        {
            ResetOverlays();
            activeSceneLoader.ForceInit();
        }
        
        protected virtual void OnEnable()
        {
            // Fader is included in PersistentObjects and thus a singleton by standard implementation
            // So:  establish fader in static state for public method calls
            activeFader = this;
        }

        protected virtual void OnDisable()
        {
            StopActiveFade();
            RunFadePeakActions(); // queued action must still run if its fade never peaks
        }
        #endregion

        #region Getters
        private bool IsFading() => phase != FadePhase.Idle;
        internal FadePhase GetFadePhase() => phase;
        protected virtual bool IsSceneLoadFade(TTransitionType transitionType) => true;
        
        protected float GetFadeTime(bool isFadeIn, TTransitionType transitionType)
        {
            float fadeTime = 1.0f;
            if (isFadeIn) { fadeTime *= fadeInTimer; }
            else { fadeTime *= fadeOutTimer; }
            if (IsSceneLoadFade(transitionType)) { fadeTime *= zoneFadeTimerMultiplier; }

            return fadeTime;
        }
        #endregion
        
        #region SceneLoadAndSave
        protected abstract TTransitionType GetSceneLoadTransitionType();
        protected abstract void TriggerSave();
        protected abstract void TriggerLoad();
        private SceneLoaderBase FindSceneLoader() => sceneLoader != null ? sceneLoader : SceneLoaderBase.FindSceneLoader(); // Ideally, just hook up the scene loader directly in persistent objects - if for some reason this doesn't work, fallback to finder
        private bool IsSceneLoaderBusy() => activeSceneLoader.TryGetSafely(out SceneLoaderBase sceneLoaderInstance) && sceneLoaderInstance.isLoading;

        private bool TryLoadZone(Zone zone, Action<bool> onLoadComplete)
        {
            if (activeSceneLoader.TryGetSafely(out SceneLoaderBase sceneLoaderInstance)) { return sceneLoaderInstance.TryLoadZone(zone, 0f, onLoadComplete); }
            
            LDMLog.Warning(LDMLogCategory.Zones, "No scene loader found, so the zone fade can't load its scene. Fading back in to the current scene.", this);
            return false;
        }
        #endregion
        
        #region FadeControl
        private void RunFade(IEnumerator fade)
        {
            StopActiveFade();
            activeFade = StartCoroutine(fade);
        }

        private void SnapToPeak()
        {
            phase = FadePhase.AtPeak;
            SetOverlayAlpha(GetSceneLoadTransitionType(), 1f);
            RunFadePeakActions();
        }

        private void StopActiveFade()
        {
            if (activeFade != null) { StopCoroutine(activeFade); }
            activeFade = null;
            fadeRunId++;
            if (phase == FadePhase.Idle) { return; }

            phase = FadePhase.Idle;
            ResetOverlays();
        }
        #endregion

        #region Coroutines
        private IEnumerator FadeRoutine(TTransitionType transitionType, FaderEventTriggers<TTransitionType> faderEventTriggers, float holdSeconds = 0f)
        {
            yield return QueueFadeEntry(transitionType, faderEventTriggers.onFadeIn, faderEventTriggers.onFadePeak);
            if (holdSeconds > 0f) { yield return new WaitForSeconds(holdSeconds); }
            yield return QueueFadeExit(transitionType, faderEventTriggers.onFadeOut, faderEventTriggers.onFadeComplete);
        }

        private static bool TryStartFadeToSceneType<TSceneType>(TSceneType sceneType, Action onLoadFailed) where TSceneType : struct, Enum
        {
            if (!SceneLoaderBase<TSceneType>.TryGetSceneTypeFadeTarget(sceneType, out Zone zone, out bool shouldSaveSession)) { return false; }
            if (activeFader == null) { activeFader = TryFindFader(); }
            if (activeFader == null)
            {
                SceneLoaderBase<TSceneType>.LoadSceneByType(sceneType, new SceneLoadRequest(null, 0f, onLoadFailed));
                return true;
            }

            activeFader.RunFade(activeFader.FadeToZoneRoutine(zone, new FaderEventTriggers<TTransitionType>(null, null, null, null, onLoadFailed), shouldSaveSession));
            return true;
        }

        private IEnumerator FadeToZoneRoutine(Zone zone, FaderEventTriggers<TTransitionType> faderEventTriggers, bool shouldSaveSession = true)
        {
            yield return QueueFadeEntry(GetSceneLoadTransitionType(), faderEventTriggers.onFadeIn, faderEventTriggers.onFadePeak);
            if (shouldSaveSession) { TriggerSave(); }
            
            int thisFadeRunId = fadeRunId;
            var loadComplete = false;
            var isLoadFailed = false;
            if (!TryLoadZone(zone, OnLoadComplete)) { loadComplete = true; isLoadFailed = true; } // Refused ~ nothing loaded, the session already matches the live scene (no restore)
            while (!loadComplete) { yield return null; }
            if (isLoadFailed) { faderEventTriggers.onLoadFailed?.Invoke(); } // Before the fade out ~ the caller undoes its peak work while still covered

            yield return QueueFadeExit(GetSceneLoadTransitionType(), faderEventTriggers.onFadeOut, faderEventTriggers.onFadeComplete);
            if (shouldSaveSession) { TriggerSave(); }

            yield break;

            // Local Functions
            void OnLoadComplete(bool isLoaded)
            {
                if (fadeRunId != thisFadeRunId) { return; }
                loadComplete = true;
                isLoadFailed = !isLoaded;
                if (shouldSaveSession && isLoaded) { TriggerLoad(); } // Failed / halted ~ the old scene stays live + already matches the session (no restore)
            }
        }

        private IEnumerator FadeOutFromPeakRoutine()
        {
            SnapToPeak();
            yield return QueueFadeExit(GetSceneLoadTransitionType(), null, null);
        }

        private IEnumerator QueueFadeEntry(TTransitionType transitionType, Action<TTransitionType> onFadeIn, Action onFadePeak)
        {
            if (IsSkipFade(transitionType)) { RunFadePeakActions(); yield break; } // Skipped fade stays Idle (avoids blocking another fade) ~ its exit still waits + fires its callbacks

            phase = FadePhase.FadingIn;
            if (UsesStandaloneFade(transitionType)) { TriggerStandaloneFadeIn(transitionType); }
            fadingIn?.Invoke(transitionType);
            onFadeIn?.Invoke(transitionType);
            yield return FadeOverlay(transitionType, 0f, 1f, GetFadeTime(true, transitionType));
            phase = FadePhase.AtPeak; // Before the queued actions run ~ one queueing another runs it at once
            RunFadePeakActions();
            onFadePeak?.Invoke();
        }

        private void RunFadePeakActions()
        {
            if (fadePeakActions.Count == 0) { return; }

            var actions = new List<Action>(fadePeakActions);
            fadePeakActions.Clear();
            foreach (Action action in actions) { action?.Invoke(); }
        }
        
        private IEnumerator QueueFadeExit(TTransitionType transitionType, Action onFadeOut, Action onFadeComplete)
        {
            if (phase != FadePhase.Idle) { phase = FadePhase.FadingOut; } // Idle ~ a skipped fade

            // Note:  order of operations for alpha fading slightly different on zone fades
            if (IsSceneLoadFade(transitionType)) { onFadeOut?.Invoke(); }
            if (UsesStandaloneFade(transitionType)) { TriggerStandaloneFadeOut(transitionType); }
            if (!IsSceneLoadFade(transitionType)) { onFadeOut?.Invoke(); }
            
            yield return FadeOverlay(transitionType, 1f, 0f, GetFadeTime(false, transitionType));
            if (UsesStandaloneFade(transitionType)) { TriggerStandaloneFadeCleanup(); }
            phase = FadePhase.Idle;
            onFadeComplete?.Invoke();
        }
        #endregion

        #region AlphaBlends
        protected abstract void SetOverlayAlpha(TTransitionType transitionType, float alpha); // Alpha 0 ~ overlay hidden
        protected abstract void ResetOverlays(); // Hide every overlay + end any standalone fade

        protected virtual bool IsSkipFade(TTransitionType transitionType) => false;
        protected virtual bool TransitionUsesStandaloneFadeControl(TTransitionType transitionType) => false;

        protected virtual void TriggerStandaloneFadeIn(TTransitionType transitionType) { } 
        
        protected virtual void TriggerStandaloneFadeOut(TTransitionType transitionType) { }
        
        protected virtual void TriggerStandaloneFadeCleanup() { }

        private bool UsesStandaloneFade(TTransitionType transitionType) => !IsSkipFade(transitionType) && TransitionUsesStandaloneFadeControl(transitionType);
        private bool UsesOverlayFade(TTransitionType transitionType) => !IsSkipFade(transitionType) && !TransitionUsesStandaloneFadeControl(transitionType);

        private IEnumerator FadeOverlay(TTransitionType transitionType, float startAlpha, float endAlpha, float fadeTime)
        {
            // Note:  Overlay alpha is stepped here (i.e. rather than handed to the view)
            //  - A. this way the fade shares a clock with the fade sequence
            //  - B. in-line with this, we're tracking fade time here even with a StandaloneFadeControl (in lieu callbacks) to ensure Fader is always the master timer
            
            bool usesOverlayFade = UsesOverlayFade(transitionType);
            float elapsedTime = 0f;
            while (elapsedTime < fadeTime)
            {
                if (usesOverlayFade) { SetOverlayAlpha(transitionType, Mathf.Lerp(startAlpha, endAlpha, elapsedTime / fadeTime)); }
                yield return null;
                elapsedTime += Time.deltaTime;
            }
            if (usesOverlayFade) { SetOverlayAlpha(transitionType, endAlpha); }
        }
        #endregion
    }
}
