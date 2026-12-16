using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using LowDefMustard.Rendering.Editor;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Rendering.Tests.Editor
{
    public class BattleEffectSettingsTests
    {
        // Tested:
        //  - BattleEffectMaterials.Find - settings material first, warning + shader scan fallback on a non battle effect material, shader scan w/o settings
        //  - BattleEffectRecipeMaterialBinder - binds new recipe assets w/o a material, leaves a set material alone
        // Not Tested:
        //  - BattleEffectSettingsMenu.SelectOrCreateSettings - would create / register project's own settings asset (Register is covered via the swap here)

        // State
        private readonly TestObjectTracker tracker = new();
        private BattleEffectSettings originalSettings;
        private TempAssetFolder tempFolder;
        private BattleEffectSettings settings;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            originalSettings = BattleEffectSettingsMenu.GetRegisteredSettings();
            tempFolder = new TempAssetFolder(nameof(BattleEffectSettingsTests));
            settings = tempFolder.CreateAsset<BattleEffectSettings>("Settings");
            BattleEffectSettingsMenu.Register(settings);
        }

        [TearDown]
        public void TearDown()
        {
            if (originalSettings != null) { BattleEffectSettingsMenu.Register(originalSettings); }
            else { EditorBuildSettings.RemoveConfigObject(BattleEffectSettingsMenu.editorConfigKey); }
            tempFolder.Dispose();
            tracker.DestroyAll();
        }
        #endregion

        #region Helpers
        private Material CreateBattleEffectMaterialOrIgnore()
        {
            Material projectMaterial = BattleEffectMaterials.FindByShader();
            if (projectMaterial == null) { Assert.Ignore("No BattleEffect material in this project (import the Battle Effect sample)"); }
            return tracker.Track(new Material(projectMaterial) { name = "SettingsMaterial" });
        }
        #endregion

        #region Tests
        [Test]
        public void Find_SettingsMaterial_WinsOverTheShaderScan()
        {
            Material settingsMaterial = CreateBattleEffectMaterialOrIgnore();
            settings.SetDefaultRecipeMaterial(settingsMaterial);

            Assert.AreSame(settingsMaterial, BattleEffectMaterials.Find());
        }

        [Test]
        public void Find_SettingsMaterialNotBattleEffect_WarnsAndFallsBackToTheShaderScan()
        {
            settings.SetDefaultRecipeMaterial(tracker.Track(new Material(Shader.Find("Hidden/Internal-Colored"))));

            LogAssert.Expect(LogType.Warning, new Regex("doesn't use the BattleEffect shader graph"));
            Assert.AreSame(BattleEffectMaterials.FindByShader(), BattleEffectMaterials.Find());
        }

        [Test]
        public void Find_NoSettings_UsesTheShaderScan()
        {
            EditorBuildSettings.RemoveConfigObject(BattleEffectSettingsMenu.editorConfigKey);

            Assert.AreSame(BattleEffectMaterials.FindByShader(), BattleEffectMaterials.Find());
        }

        [Test]
        public void ImportedRecipe_WithoutAMaterial_IsBoundToTheSettingsMaterial()
        {
            Material settingsMaterial = CreateBattleEffectMaterialOrIgnore();
            AssetDatabase.CreateAsset(settingsMaterial, tempFolder.Path("SettingsMaterial.mat"));
            settings.SetDefaultRecipeMaterial(settingsMaterial);

            var recipe = tempFolder.CreateAsset<BattleEffectRecipe>("Recipe");

            Assert.AreSame(settingsMaterial, recipe.GetMaterial());
        }

        [Test]
        public void ImportedRecipe_WithAMaterial_IsLeftAlone()
        {
            Material settingsMaterial = CreateBattleEffectMaterialOrIgnore();
            AssetDatabase.CreateAsset(settingsMaterial, tempFolder.Path("SettingsMaterial.mat"));
            settings.SetDefaultRecipeMaterial(settingsMaterial);
            Material ownMaterial = tracker.Track(new Material(settingsMaterial));
            AssetDatabase.CreateAsset(ownMaterial, tempFolder.Path("OwnMaterial.mat"));
            var recipe = ScriptableObject.CreateInstance<BattleEffectRecipe>();
            recipe.SetMaterial(ownMaterial);

            AssetDatabase.CreateAsset(recipe, tempFolder.Path("Recipe.asset"));

            Assert.AreSame(ownMaterial, recipe.GetMaterial());
        }
        #endregion
    }
}
