namespace LowDefMustard.Zones
{
    internal enum FadePhase
    {
        Idle,
        FadingIn, // Accepts TryQueueAtFadePeak actions
        AtPeak, // Overlay fully up
        FadingOut
    }
}
