using System.Collections;

namespace LowDefMustard.Zones
{
    public interface ISceneRestore
    {
        // Notes:
        //  - PreloadBeforeLoad runs before the scene load starts (i.e. old scene is still live)
        //      - thus:  it should NOT release anything
        //  - RestoreOnSceneLive runs inside sceneLoaded, while the Addressables scene load is still in flight
        //      - thus:  it must NOT wait on any load (sync addressables load during addressables scene load deadlocks)

        IEnumerator PreloadBeforeLoad(Zone targetZone); // N.B. targetZone null supported (e.g. a load by scene GUID without a zone)
        void RestoreOnSceneLive();
    }
}
