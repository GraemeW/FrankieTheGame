using NUnit.Framework;

namespace LowDefMustard.Zones.Tests.Editor
{
    public class SceneLoadRequestTests
    {
        // Tested:
        //  - Constructor assigns the callback + delay;  the default has neither

        [Test]
        public void Constructor_AssignsAllFields()
        {
            bool called = false;

            var data = new SceneLoadRequest(Callback, 1.5f);

            Assert.AreEqual(1.5f, data.delayTime);
            Assert.IsNotNull(data.sceneLoadedCallback);

            data.sceneLoadedCallback.Invoke();
            Assert.IsTrue(called);
            return;

            
            // Local Functions
            void Callback() => called = true;
        }

        [Test]
        public void DefaultRequest_HasNoCallbackOrDelay()
        {
            var data = new SceneLoadRequest();

            Assert.AreEqual(0f, data.delayTime);
            Assert.IsNull(data.sceneLoadedCallback);
        }
    }
}
