namespace LowDefMustard.Utils
{
    public sealed class ObjectProbabilityPair<T> : IObjectProbabilityPair<T>
    {
        // Note:  Plain runtime pair, never serialized ~ for candidates built on the fly

        public ObjectProbabilityPair(T value, int weight)
        {
            this.value = value;
            this.weight = weight;
        }

        public T value { get; }
        public int weight { get; }
    }
}
