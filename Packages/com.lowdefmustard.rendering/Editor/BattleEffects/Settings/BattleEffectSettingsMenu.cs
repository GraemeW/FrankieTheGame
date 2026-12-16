#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace LowDefMustard.Rendering.Editor
{
    public static class BattleEffectSettingsMenu
    {
        // Const Tunables
        internal const string editorConfigKey = "com.lowdefmustard.rendering.battleeffectsettings";
        internal const string defaultAssetPath = "Assets/Settings/BattleEffectSettings.asset";

        [MenuItem("Tools/Battle Effects/Settings", priority = 33)]
        public static void SelectOrCreateSettings()
        {
            BattleEffectSettings settings = GetRegisteredSettings();
            if (settings == null) { settings = AssetDatabase.LoadAssetAtPath<BattleEffectSettings>(defaultAssetPath); }
            if (settings == null) { settings = CreateSettingsAsset(); }
            Register(settings);

            Selection.activeObject = settings;
            EditorGUIUtility.PingObject(settings);
        }

        internal static void Register(BattleEffectSettings settings) => EditorBuildSettings.AddConfigObject(editorConfigKey, settings, true);
        
        internal static BattleEffectSettings GetRegisteredSettings()
        {
            EditorBuildSettings.TryGetConfigObject(editorConfigKey, out BattleEffectSettings settings);
            return settings;
        }
        
        private static BattleEffectSettings CreateSettingsAsset()
        {
            string folder = Path.GetDirectoryName(defaultAssetPath)?.Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(folder)) { AssetDatabase.CreateFolder(Path.GetDirectoryName(folder), Path.GetFileName(folder)); }

            var settings = ScriptableObject.CreateInstance<BattleEffectSettings>();
            settings.SetDefaultRecipeMaterial(BattleEffectMaterials.FindByShader());
            AssetDatabase.CreateAsset(settings, defaultAssetPath);
            AssetDatabase.SaveAssets();
            return settings;
        }
    }
}
#endif
