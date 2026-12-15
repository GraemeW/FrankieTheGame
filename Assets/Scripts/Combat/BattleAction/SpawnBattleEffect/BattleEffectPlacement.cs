namespace Frankie.Combat
{
    public enum BattleEffectPlacement
    {
        Slide = 0, // Over each recipient's slide (aspect fit)
        Row = 1, // Across each recipient's row (per enemy row, or party row), spanning the full stage width at the row's height (stretched)
        FullScreen = 2 // Over the whole battle stage (stretched)
    }
}
