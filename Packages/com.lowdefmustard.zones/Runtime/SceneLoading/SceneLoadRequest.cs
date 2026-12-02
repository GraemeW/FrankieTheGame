using System;

namespace LowDefMustard.Zones
{
    public struct SceneLoadRequest
    {
        public readonly float delayTime;
        public readonly Action sceneLoadedCallback;
        
        public SceneLoadRequest(Action sceneLoadedCallback, float delayTime)
        {
            this.sceneLoadedCallback = sceneLoadedCallback;
            this.delayTime = delayTime;
        }
    }
}
