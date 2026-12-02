using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LowDefMustard.Zones.Tests
{
    public class SceneLoaderBaseDelayedDestroyTests
    {
        // Tested:
        //  - QueueDelayedDestroy - destroys its entries after one frame

        // State
        private GameObject loaderGameObject;
        private SceneLoaderStaticsSnapshot staticsSnapshot;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            staticsSnapshot = SceneLoaderStaticsSnapshot.Capture();
            loaderGameObject = new GameObject("TestSceneLoader");
            var loader = loaderGameObject.AddComponent<TestSceneLoader>();
            SceneLoaderBase.activeSceneLoaderBase = loader;
        }

        [TearDown]
        public void TearDown()
        {
            staticsSnapshot.Restore();
            if (loaderGameObject != null) { Object.Destroy(loaderGameObject); }
        }
        #endregion

        #region Tests
        [UnityTest]
        public IEnumerator QueueDelayedDestroy_DestroysEntriesAfterOneFrame()
        {
            var target = new GameObject("DestroyTarget");

            SceneLoaderBase.QueueDelayedDestroy(new List<GameObject> { target });

            Assert.IsTrue(target != null);
            yield return null;
            yield return null;

            Assert.IsTrue(target == null);
        }
        #endregion
    }
}
