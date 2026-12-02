using System.Collections.Generic;
using UnityEngine;

namespace LowDefMustard.Zones.Tests
{
    public sealed class ZoneFadeTestFader : FaderBase<ZoneFadeTestTransitionType>
    {
        // Note:  Use to record session save / restore steps (+ when the restore ran) instead of touching a save system
        
        // Const
        public const string saveStep = "save";
        public const string restoreStep = "restore";

        // State
        public List<string> steps;
        public SceneLoaderBase loader;
        public int restoreFrame = -1;
        public bool loadHeldAtRestore;
        public int resetCount;

        protected override ZoneFadeTestTransitionType GetSceneLoadTransitionType() => ZoneFadeTestTransitionType.Zone;
        protected override void TriggerSave() => steps?.Add(saveStep);

        protected override void TriggerLoad()
        {
            steps?.Add(restoreStep);
            restoreFrame = Time.frameCount;
            loadHeldAtRestore = loader != null && loader.isLoading;
        }

        protected override void SetOverlayAlpha(ZoneFadeTestTransitionType transitionType, float alpha) { }
        protected override void ResetOverlays() => resetCount++;
    }
}
