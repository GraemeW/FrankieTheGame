using System;

namespace LowDefMustard.Saving
{
    public readonly struct RestorePreloadProvider<TContext> where TContext : RestorePreloadContextBase
    {
        public readonly Type saveableType; // ISaveable -> see below constructor
        public readonly Action<SaveState, TContext> addPreloads; // callback to parse SaveState and add relevant preload items to TContext (which is then used via SaveRestoreBase)

        private RestorePreloadProvider(Type saveableType, Action<SaveState, TContext> addPreloads)
        {
            this.saveableType = saveableType;
            this.addPreloads = addPreloads;
        }

        public bool IsSet() => saveableType != null && addPreloads != null;

        public static RestorePreloadProvider<TContext> For<TSaveable>(Action<SaveState, TContext> addPreloads) where TSaveable : ISaveableBase => new(typeof(TSaveable), addPreloads);
    }
}
