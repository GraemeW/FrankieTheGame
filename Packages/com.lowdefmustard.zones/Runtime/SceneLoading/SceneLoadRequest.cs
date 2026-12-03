using System;

namespace LowDefMustard.Zones
{
    public struct SceneLoadRequest
    {
        public readonly float delayTime;
        public readonly Action sceneLoadedCallback;
        public readonly Action sceneLoadFailedCallback;

        public SceneLoadRequest(Action sceneLoadedCallback, float delayTime, Action sceneLoadFailedCallback = null)
        {
            this.sceneLoadedCallback = sceneLoadedCallback;
            this.delayTime = delayTime;
            this.sceneLoadFailedCallback = sceneLoadFailedCallback;
        }
    }
}
