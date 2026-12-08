using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.ResourceManagement.AsyncOperations;
using LowDefMustard.Saving;
using LowDefMustard.Utils;

namespace Frankie.Tests.Editor
{
    internal sealed class UncoveredWaitSaveable : ISaveableBase
    {
        public LoadPriority GetLoadPriority() => LoadPriority.ObjectProperty;
        public SaveState CaptureState() => null;
        public void RestoreState(SaveState saveState)
        {
            // Covers every bad wait for completion sink pathway
            new AddressablesKeyedAssetCache<UncoveredWaitSaveable, SingleAssetSlot, GameObject>(default, null, null).TryGet(this, default, out GameObject _);
            default(AsyncOperationHandle).WaitForCompletion();
            default(AsyncOperationHandle<GameObject>).WaitForCompletion();

            Task<int> task = Task.FromResult(0);
            task.Wait();
            _ = task.Result;
            task.GetAwaiter().GetResult();
            ((Task)task).GetAwaiter().GetResult();
        }
    }
}
