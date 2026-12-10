using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace LowDefMustard.Zones.Tests
{
    public sealed class HoldingSceneLoader : SceneLoaderBase<TestSceneType>
    {
        // Note:  PrepareLoadedScene can be held open on request as a stable mid-point to interrupt (onPrepare reports when it ends)
        
        // Const
        public const string prepareStep = "prepare";

        // State
        public List<string> steps;
        public bool holdPrepare;
        public bool isPreparing;
        public int prepareEndFrame = -1;
        public Action onPrepare;

        protected override IEnumerator PrepareLoadedScene()
        {
            isPreparing = true;
            yield return null; // load end waits on this yield
            while (holdPrepare) { yield return null; }
            isPreparing = false;
            steps?.Add(prepareStep);
            prepareEndFrame = Time.frameCount;
            onPrepare?.Invoke();
        }
    }
}
