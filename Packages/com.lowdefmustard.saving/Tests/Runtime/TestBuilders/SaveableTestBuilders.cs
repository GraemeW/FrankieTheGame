using UnityEngine;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Saving.Tests
{
    public static class SaveableTestBuilders
    {
        public static (GameObject gameObject, SaveableEntity entity, TestSaveableComponent component) SpawnSaveableEntity(TestObjectTracker tracker, string name, object captureValue, LoadPriority loadPriority = LoadPriority.ObjectProperty, bool isCorePlayerState = false)
        {
            GameObject gameObject = tracker.CreateGameObject(name);
            var entity = gameObject.AddComponent<SaveableEntity>();
            var component = gameObject.AddComponent<TestSaveableComponent>();
            component.captureStateReturns = captureValue;
            component.loadPriority = loadPriority;
            component.isCorePlayerState = isCorePlayerState;

            return (gameObject, entity, component);
        }
    }
}
