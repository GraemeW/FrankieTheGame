#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using LowDefMustard.Rendering;
using LowDefMustard.Rendering.Editor;

namespace Frankie.Combat.Editor
{
    [InitializeOnLoad]
    public static class BattleEffectPreviewSizeRegistration
    {
        // Notes:
        //  - Slide sizes from EnemySlide.uss (--enemy-slide-width / height) + CharacterSlide.uss (.character-slide width / height) - keep in sync for accurate preview
        //  - Full screen is the 2560x1440 panel at 1/4 scale
        //  - A row spans the full panel width at its slides' height, also at 1/4 scale

        static BattleEffectPreviewSizeRegistration()
        {
            BattleEffectPreviewSizes.Register("Standard slide (280x320)", new Vector2(280f, 320f), BattleEffectPlacement.Slide);
            BattleEffectPreviewSizes.Register("Mook slide (175x200)", new Vector2(175f, 200f));
            BattleEffectPreviewSizes.Register("Boss slide (420x480)", new Vector2(420f, 480f));
            BattleEffectPreviewSizes.Register("Enemy row, standard (640x80)", new Vector2(640f, 80f), BattleEffectPlacement.Row);
            BattleEffectPreviewSizes.Register("Character slide (350x360)", new Vector2(350f, 360f));
            BattleEffectPreviewSizes.Register("Party row (640x90)", new Vector2(640f, 90f));
            BattleEffectPreviewSizes.Register("Full screen (640x360)", new Vector2(640f, 360f), BattleEffectPlacement.FullScreen);
        }
    }
}
#endif
