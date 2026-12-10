using System;
using System.Collections.Generic;

namespace LowDefMustard.Zones.Tests
{
    public sealed class ZoneFadeTestFader : FaderBase<ZoneFadeTestTransitionType>
    {
        // Const
        public const string saveStep = "save";

        // State
        public List<string> steps;
        public bool holdPreload;
        public int resetCount;
        public SceneLoaderBase loader;
        [NonSerialized] public TestSceneRestore lastRestore;

        protected override ZoneFadeTestTransitionType GetSceneLoadTransitionType() => ZoneFadeTestTransitionType.Zone;
        protected override void TriggerSave() => steps?.Add(saveStep);

        protected override ISceneRestore CreateSessionRestore()
        {
            lastRestore = new TestSceneRestore { steps = steps, loader = loader, holdPreload = holdPreload };
            return lastRestore;
        }

        protected override void SetOverlayAlpha(ZoneFadeTestTransitionType transitionType, float alpha) { }
        protected override void ResetOverlays() => resetCount++;
    }
}
