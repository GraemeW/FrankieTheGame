using UnityEngine;
using UnityEngine.UIElements;

namespace LowDefMustard.Rendering
{
    [CreateAssetMenu(fileName = "New Custom Material Recipe", menuName = "Combat/BattleActions/Spawn Effects/Custom Material Recipe", order = 28)]
    public sealed class CustomMaterialRecipe : SpawnEffectRecipe
    {
        public override void ApplyTo(ref MaterialDefinition materialDefinition, BattleEffectTint tint, out Color vertexTint)
        {
            vertexTint = tint?.GetColourA() ?? Color.white;
        }
    }
}
