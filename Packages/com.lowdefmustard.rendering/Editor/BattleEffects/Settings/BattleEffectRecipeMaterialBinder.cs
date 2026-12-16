#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LowDefMustard.Rendering.Editor
{
    internal sealed class BattleEffectRecipeMaterialBinder : AssetPostprocessor
    {
        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { return; }

            List<BattleEffectRecipe> unboundRecipes = importedAssets
                .Where(path => AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(BattleEffectRecipe))
                .Select(AssetDatabase.LoadAssetAtPath<BattleEffectRecipe>)
                .Where(recipe => recipe != null && recipe.GetMaterial() == null)
                .ToList();
            if (unboundRecipes.Count == 0) { return; }

            Material material = BattleEffectMaterials.Find();
            if (material == null) { return; }
            foreach (BattleEffectRecipe recipe in unboundRecipes) { Bind(recipe, material); }
        }

        // Note:  Internal for test visibility
        internal static void Bind(BattleEffectRecipe recipe, Material material)
        {
            var serializedRecipe = new SerializedObject(recipe);
            serializedRecipe.FindProperty(SpawnEffectRecipe.materialField).objectReferenceValue = material;
            serializedRecipe.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(recipe);
        }
    }
}
#endif
