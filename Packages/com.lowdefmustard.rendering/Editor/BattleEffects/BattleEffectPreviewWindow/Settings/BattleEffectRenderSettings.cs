#if UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace LowDefMustard.Rendering.Editor
{
    [Serializable]
    public sealed class BattleEffectRenderSettings
    {
        // Note:
        //  - Stash an alternate copy of the recipe texture w/ hidden entries skipped (see BattleEffectPreviewVisibility)
        //  - This is done instead of overriding the Recipe texture to prevent cross-contamination b/w editor testing vs. runtime actual
        //      - Deliberately NOT simply housing the editor texture here (i.e. even with zero hidden entries), because when all items are shown, we want to reproduce the exact runtime path
        
        public BattleEffectRecipe recipe;
        public BattleEffectTint tint = new();
        public Color backgroundColour = Color.black;
        [NonSerialized] private Texture2D visibleDataTexture; // Owned bake w/ the preview-hidden entries skipped

        // Editor Field References
        public const string tintField = nameof(tint);

        public Material material => recipe != null ? recipe.GetMaterial() : null;
        public bool isRenderable => material != null;

        public void RestoreUnsetTint()
        {
            tint ??= new BattleEffectTint(); // e.g. state saved before the tint existed
        }

        public MaterialDefinition CreateMaterialDefinition(float time, BattleEffectRetroToggles retro)
        {
            var materialDefinition = new MaterialDefinition(material);
            if (BattleEffectPreviewVisibility.HasAnyHidden())
            {
                if (visibleDataTexture == null) { visibleDataTexture = recipe.CreateDataTexture("Battle Effect Preview Data"); }
                recipe.ApplyTo(ref materialDefinition, visibleDataTexture, BattleEffectPreviewVisibility.IsHidden);
            }
            else { recipe.ApplyTo(ref materialDefinition); }
            tint.ApplyTo(ref materialDefinition);
            BattleEffectPropertyRefs.SetPreview(ref materialDefinition, time, retro.GetFrameRate(recipe), retro.isFlickerEnabled, retro.isJitterEnabled);
            return materialDefinition;
        }

        public void ReleaseTextures()
        {
            if (visibleDataTexture != null) { UnityEngine.Object.DestroyImmediate(visibleDataTexture); }
            visibleDataTexture = null;
        }
    }
}
#endif
