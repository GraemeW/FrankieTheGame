using System;

namespace LowDefMustard.Zones
{
    public struct FaderEventTriggers<T> where T : struct, Enum
    {
        public readonly Action<T> onFadeIn;
        public readonly Action onFadePeak;
        public readonly Action onFadeOut;
        public readonly Action onFadeComplete;
        public readonly Action onLoadFailed;

        public FaderEventTriggers(Action<T> onFadeIn, Action onFadePeak, Action onFadeOut, Action onFadeComplete, Action onLoadFailed = null)
        {
            this.onFadeIn = onFadeIn;
            this.onFadePeak = onFadePeak;
            this.onFadeOut = onFadeOut;
            this.onFadeComplete = onFadeComplete;
            this.onLoadFailed = onLoadFailed;
        }
    }
}
