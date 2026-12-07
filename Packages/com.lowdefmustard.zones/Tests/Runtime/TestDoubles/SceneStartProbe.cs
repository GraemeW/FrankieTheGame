using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace LowDefMustard.Zones.Tests
{
    public sealed partial class SceneStartProbe : MonoBehaviour
    {
        // Static State
        [AutoStaticsCleanup] public static int startCount;

        private void Start() => startCount++;
    }
}
