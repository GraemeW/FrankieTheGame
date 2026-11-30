using System;

namespace LowDefMustard.Zones
{
    public struct SceneLoadRequest
    {
        public readonly float delayTime;
        public readonly Action sceneLoadedCallback;
        public readonly bool useFader;
        
        public SceneLoadRequest(Action sceneLoadedCallback, float delayTime, bool useFader)
        {
            this.sceneLoadedCallback = sceneLoadedCallback;
            this.delayTime = delayTime;
            this.useFader = useFader;
        }

        public SceneLoadRequest(bool useFader)
        {
            this.useFader = useFader;
            sceneLoadedCallback = null;
            delayTime = 0f;
        }
    }
}