namespace LowDefMustard.Zones.Tests
{
    public sealed class SceneLoaderStaticsSnapshot
    {
        // Notes:
        //  - Capture in SetUp, Restore in TearDown
        //  - Covers the scene loader statics a test can leave behind (incl. a loader's Awake registering itself)

        // State
        private readonly Zone currentZone;
        private readonly Zone lastZone;
        private readonly SceneLoaderBase activeSceneLoaderBase;
        private readonly SceneLoaderBase<TestSceneType> activeSceneLoader;

        private SceneLoaderStaticsSnapshot()
        {
            currentZone = SceneLoaderBase.currentZone;
            lastZone = SceneLoaderBase.lastZone;
            activeSceneLoaderBase = SceneLoaderBase.activeSceneLoaderBase;
            activeSceneLoader = SceneLoaderBase<TestSceneType>.activeSceneLoader;
        }

        public static SceneLoaderStaticsSnapshot Capture() => new();

        public void Restore()
        {
            SceneLoaderBase.currentZone = currentZone;
            SceneLoaderBase.lastZone = lastZone;
            SceneLoaderBase.activeSceneLoaderBase = activeSceneLoaderBase;
            SceneLoaderBase<TestSceneType>.activeSceneLoader = activeSceneLoader;
        }
    }
}
