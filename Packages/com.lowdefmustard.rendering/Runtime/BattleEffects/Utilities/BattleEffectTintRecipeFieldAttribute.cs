using System;

namespace LowDefMustard.Rendering
{
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class BattleEffectTintRecipeFieldAttribute : Attribute
    {
        // Why:  Any recipe other than a BattleEffectRecipe only uses colour A, so the tint drawer hides the rest
        // How:  Inspector only:  Define with the sibling SpawnEffectRecipe field that a tint is applied with
        
        public string fieldName { get; }
        public BattleEffectTintRecipeFieldAttribute(string fieldName) { this.fieldName = fieldName; }
    }
}
