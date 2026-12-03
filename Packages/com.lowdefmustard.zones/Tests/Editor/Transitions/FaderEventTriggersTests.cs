using NUnit.Framework;

namespace LowDefMustard.Zones.Tests.Editor
{
    public class FaderEventTriggersTests
    {
        // Tested:
        //  - Constructor assigns every delegate (incl. the optional onLoadFailed);  onLoadFailed defaults to null;  the default has none

        // State
        private enum TestTransitionType { None, Fade }

        //Tests
        [Test]
        public void Constructor_AssignsAllDelegates()
        {
            bool fadeInCalled = false;
            bool fadePeakCalled = false;
            bool fadeOutCalled = false;
            bool fadeCompleteCalled = false;
            bool loadFailedCalled = false;

            var triggers = new FaderEventTriggers<TestTransitionType>(
                _ => fadeInCalled = true,
                () => fadePeakCalled = true,
                () => fadeOutCalled = true,
                () => fadeCompleteCalled = true,
                () => loadFailedCalled = true);

            triggers.onFadeIn.Invoke(TestTransitionType.Fade);
            triggers.onFadePeak.Invoke();
            triggers.onFadeOut.Invoke();
            triggers.onFadeComplete.Invoke();
            triggers.onLoadFailed.Invoke();

            Assert.IsTrue(fadeInCalled);
            Assert.IsTrue(fadePeakCalled);
            Assert.IsTrue(fadeOutCalled);
            Assert.IsTrue(fadeCompleteCalled);
            Assert.IsTrue(loadFailedCalled);
        }

        [Test]
        public void Constructor_WithoutLoadFailed_LeavesItNull()
        {
            var triggers = new FaderEventTriggers<TestTransitionType>(null, null, null, null);

            Assert.IsNull(triggers.onLoadFailed);
        }

        [Test]
        public void DefaultInstance_AllDelegatesNull()
        {
            var triggers = default(FaderEventTriggers<TestTransitionType>);

            Assert.IsNull(triggers.onFadeIn);
            Assert.IsNull(triggers.onFadePeak);
            Assert.IsNull(triggers.onFadeOut);
            Assert.IsNull(triggers.onFadeComplete);
            Assert.IsNull(triggers.onLoadFailed);
        }
    }
}
