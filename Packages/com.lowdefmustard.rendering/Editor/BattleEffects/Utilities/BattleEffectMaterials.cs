#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using LowDefMustard.Core;

namespace LowDefMustard.Rendering.Editor
{
    public static class BattleEffectMaterials
    {
        public static Material Find()
        {
            Material settingsMaterial = GetSettingsMaterial();
            return settingsMaterial != null ? settingsMaterial : FindByShader();
        }

        internal static Material FindByShader()
        {
            // Note:  matched on the shader's recipe property (not by name / path)
            foreach (string guid in AssetDatabase.FindAssets($"t:{nameof(Material)}", new[] { "Assets" }))
            {
                var candidate = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (BattleEffectPropertyRefs.IsBattleEffectMaterial(candidate)) { return candidate; }
            }
            return null;
        }

        private static Material GetSettingsMaterial()
        {
            BattleEffectSettings settings = BattleEffectSettingsMenu.GetRegisteredSettings();
            Material material = settings != null ? settings.GetDefaultRecipeMaterial() : null;
            if (material == null || BattleEffectPropertyRefs.IsBattleEffectMaterial(material)) { return material; }
            LDMLog.Warning(LDMLogCategory.Rendering, $"{nameof(BattleEffectSettings)}' default recipe material '{material.name}' doesn't use the BattleEffect shader graph ~ will attempt to find battle effect material under Assets.", settings);
            return null;
        }
    }
}
#endif
