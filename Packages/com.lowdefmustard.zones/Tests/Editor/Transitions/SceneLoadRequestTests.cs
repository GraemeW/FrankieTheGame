using NUnit.Framework;

namespace LowDefMustard.Zones.Tests.Editor
{
    public class SceneLoadRequestTests
    {
        // Tested:
        //  - Constructor assigns the callbacks + delay (the failed callback is optional, null when left out);  the default has none

        [Test]
        public void Constructor_AssignsAllFields()
        {
            bool called = false;

            var data = new SceneLoadRequest(Callback, 1.5f);

            Assert.AreEqual(1.5f, data.delayTime);
            Assert.IsNotNull(data.sceneLoadedCallback);

            data.sceneLoadedCallback.Invoke();
            Assert.IsTrue(called);
            Assert.IsNull(data.sceneLoadFailedCallback);
            return;

            
            // Local Functions
            void Callback() => called = true;
        }

        [Test]
        public void Constructor_WithFailedCallback_AssignsIt()
        {
            bool failedCalled = false;

            var data = new SceneLoadRequest(null, 0f, () => failedCalled = true);

            Assert.IsNotNull(data.sceneLoadFailedCallback);
            data.sceneLoadFailedCallback.Invoke();
            Assert.IsTrue(failedCalled);
        }

        [Test]
        public void DefaultRequest_HasNoCallbackOrDelay()
        {
            var data = new SceneLoadRequest();

            Assert.AreEqual(0f, data.delayTime);
            Assert.IsNull(data.sceneLoadedCallback);
            Assert.IsNull(data.sceneLoadFailedCallback);
        }
    }
}
