using System;
using UnityEngine;

namespace LowDefMustard.Zones
{
    internal sealed class ActiveLoad
    {
        // State
        private readonly ISceneRestore restore;
        private readonly Action<bool> onLoadComplete;
        private Coroutine routine;
        private bool isSceneLive;

        // Constructor
        public ActiveLoad(ISceneRestore restore, Action<bool> onLoadComplete)
        {
            this.restore = restore;
            this.onLoadComplete = onLoadComplete;
        }

        #region GettersSetters
        public ISceneRestore GetRestore() => restore;
        public Coroutine GetRoutine() => routine;
        public void SetRoutine(Coroutine setRoutine) => routine = setRoutine;
        public bool IsSceneLive() => isSceneLive;
        public void MarkSceneLive() => isSceneLive = true;
        #endregion

        #region PublicMethods
        public void GoLive()
        {
            isSceneLive = true;
            restore?.RestoreOnSceneLive();
        }

        public void Complete(bool isLoaded) => onLoadComplete?.Invoke(isLoaded);
        #endregion
    }
}
