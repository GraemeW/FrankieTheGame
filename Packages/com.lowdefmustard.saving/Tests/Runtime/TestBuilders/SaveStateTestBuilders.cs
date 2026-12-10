using Newtonsoft.Json.Linq;

namespace LowDefMustard.Saving.Tests
{
    public static class SaveStateTestBuilders
    {
        public static string StateKey<T>() => SaveableEntity.GetStateKey(typeof(T));
        public static JToken State(LoadPriority loadPriority, object state) => JToken.FromObject(new SaveState(loadPriority, state));
        public static JObject Entity<T>(LoadPriority loadPriority, object state) => new JObject().With<T>(loadPriority, state);

        public static JObject With<T>(this JObject entity, LoadPriority loadPriority, object state)
        {
            entity[StateKey<T>()] = State(loadPriority, state);
            return entity;
        }
    }
}
