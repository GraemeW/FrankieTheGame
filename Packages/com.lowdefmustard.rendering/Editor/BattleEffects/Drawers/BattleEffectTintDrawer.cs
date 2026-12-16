#if UNITY_EDITOR
using System.Reflection;
using UnityEditor;
using UnityEngine.UIElements;
using LowDefMustard.Utils.Editor;

namespace LowDefMustard.Rendering.Editor
{
    [CustomPropertyDrawer(typeof(BattleEffectTint))]
    public sealed class BattleEffectTintDrawer : PropertyDrawer
    {
        // Tunables
        private const string _colourALabel = "Colour A";
        private const string _solidColourLabel = "Colour";

        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            SerializedProperty modeProperty = property.FindPropertyRelative(BattleEffectTint.modeField);
            SerializedProperty recipeProperty = GetRecipeProperty(property);
            var tintSection = new BattleEffectSection(property, null, section =>
            {
                bool isSolidOnly = IsSolidOnly(recipeProperty);
                var mode = isSolidOnly ? BattleEffectTintMode.Solid : (BattleEffectTintMode)modeProperty.intValue;
                section.SetShown(BattleEffectTint.modeField, !isSolidOnly);
                section.SetLabel(BattleEffectTint.colourAField, isSolidOnly ? _solidColourLabel : _colourALabel);
                section.SetShown(BattleEffectTint.colourBField, mode != BattleEffectTintMode.Solid);
                section.SetShown(BattleEffectTint.angleDegreesField, mode is BattleEffectTintMode.Linear or BattleEffectTintMode.Wave);
                section.SetShown(BattleEffectTint.bandsPerEUField, mode != BattleEffectTintMode.Solid);
                section.SetShown(BattleEffectTint.scrollRateField, mode is BattleEffectTintMode.Wave or BattleEffectTintMode.Radial);
            });
            if (recipeProperty != null) { tintSection.TrackAlso(recipeProperty); }
            return tintSection;
        }

        private static bool IsSolidOnly(SerializedProperty recipeProperty) => recipeProperty is { objectReferenceValue: not BattleEffectRecipe };
        private SerializedProperty GetRecipeProperty(SerializedProperty property)
        {
            var recipeField = fieldInfo?.GetCustomAttribute<BattleEffectTintRecipeFieldAttribute>();
            return recipeField != null ? property.FindSiblingProperty(recipeField.fieldName) : null;
        }
    }
}
#endif
