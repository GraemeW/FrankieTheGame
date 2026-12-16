using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using LowDefMustard.Rendering.Editor;
using static LowDefMustard.Rendering.Tests.Editor.BattleEffectTestData;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Rendering.Tests.Editor
{
    public class BattleEffectMaterialDefinitionTests
    {
        // State
        private readonly TestObjectTracker tracker = new();
        private Material material;
        private BattleEffectRecipe recipe;

        #region Setup
        [SetUp]
        public void SetUp()
        {
            material = tracker.Track(RenderingTestMaterials.CreatePropertiesMaterial());
            recipe = tracker.Create<BattleEffectRecipe>();
            JsonUtility.FromJsonOverwrite("{\"frameRate\":12,\"scaleRatio\":2,\"edgeSoftnessPixels\":1.5,\"glowWidthEU\":0.1}", recipe);
            recipe.SetItems(new[] { CreateItem(new BattleEffectCircle()), CreateItem(new BattleEffectDiamond()) });
            recipe.SetMaterial(material);
        }

        [TearDown]
        public void TearDown()
        {
            BattleEffectPreviewVisibility.ShowAll(recipe);
            tracker.DestroyAll();
        }
        #endregion

        #region Recipe
        [Test]
        public void RecipeApplyTo_BindsTheBakedTextureAndSettings()
        {
            var materialDefinition = new MaterialDefinition(material);

            recipe.ApplyTo(ref materialDefinition);

            Assert.AreSame(recipe.BakeDataTexture(out int itemCount), materialDefinition.GetTexture("_ItemData"));
            Assert.AreEqual(itemCount, materialDefinition.GetFloat("_ItemCount"));
            Assert.AreEqual(12f, materialDefinition.GetFloat("_FrameRate"));
            Assert.AreEqual(1.5f, materialDefinition.GetFloat("_EdgeSoftness"));
            Assert.AreEqual(0.2f, materialDefinition.GetFloat("_GlowWidth"), 1e-5f, "glow width x recipe scale");
            Assert.AreEqual((int)BattleEffectFit.AspectFit, materialDefinition.GetFloat("_FitMode"), "slide placement (aspect fit) by default");
        }

        [TestCase(BattleEffectPlacement.Slide, BattleEffectFit.AspectFit)]
        [TestCase(BattleEffectPlacement.Row, BattleEffectFit.Stretch)]
        [TestCase(BattleEffectPlacement.FullScreen, BattleEffectFit.Stretch)]
        public void RecipeApplyTo_SetsTheFitModeFromThePlacement(BattleEffectPlacement placement, BattleEffectFit expectedFit)
        {
            var materialDefinition = new MaterialDefinition(material);
            recipe.SetPlacement(placement);

            recipe.ApplyTo(ref materialDefinition);

            Assert.AreEqual(expectedFit, recipe.GetFit());
            Assert.AreEqual((int)expectedFit, materialDefinition.GetFloat("_FitMode"));
        }

        [Test]
        public void RecipeApplyTo_WithTint_ColoursInTheShader_AndKeepsAWhiteVertexTint()
        {
            var materialDefinition = new MaterialDefinition(material);

            recipe.ApplyTo(ref materialDefinition, new BattleEffectTint(Color.yellow), out Color vertexTint);

            Assert.AreEqual(2f, materialDefinition.GetFloat("_ItemCount"));
            Assert.AreEqual(Color.yellow, materialDefinition.GetColor("_TintColourA"));
            Assert.AreEqual(Color.white, vertexTint);
        }

        [Test]
        public void CustomMaterialRecipeApplyTo_LeavesTheMaterial_AndUsesColourAAsTheVertexTint()
        {
            var materialRecipe = tracker.Create<CustomMaterialRecipe>();
            var materialDefinition = new MaterialDefinition(material);

            materialRecipe.ApplyTo(ref materialDefinition, new BattleEffectTint(Color.yellow), out Color vertexTint);

            Assert.AreEqual(Color.yellow, vertexTint);
            Assert.IsNull(materialDefinition.GetTexture("_ItemData"), "no recipe data bound");
        }

        [Test]
        public void CustomMaterialRecipeApplyTo_NoTint_IsWhite()
        {
            var materialRecipe = tracker.Create<CustomMaterialRecipe>();
            var materialDefinition = new MaterialDefinition(material);

            materialRecipe.ApplyTo(ref materialDefinition, null, out Color vertexTint);

            Assert.AreEqual(Color.white, vertexTint);
        }

        [Test]
        public void RecipeApplyTo_Filtered_SkipsHiddenEntries_AndLeavesTheCachedBake()
        {
            BattleEffectRecipe child = tracker.Create<BattleEffectRecipe>();
            child.SetItems(new[] { CreateItem(new BattleEffectCircle()), CreateItem(new BattleEffectCircle()) });
            recipe.SetInstances(new[] { new BattleEffectInstance(child, 0f, false, false, Vector2.one, Vector2.zero, new BattleEffectColourSwap[0]) });
            Texture2D filteredTexture = recipe.CreateDataTexture("Test");
            try
            {
                var materialDefinition = new MaterialDefinition(material);

                recipe.ApplyTo(ref materialDefinition, filteredTexture, (hiddenRecipe, index, isInstance) => hiddenRecipe == recipe ? !isInstance && index == 0 : index == 1);

                Assert.AreSame(filteredTexture, materialDefinition.GetTexture("_ItemData"));
                Assert.AreEqual(2f, materialDefinition.GetFloat("_ItemCount"), "4 items - the recipe's first - the child's second");
                recipe.BakeDataTexture(out int cachedItemCount);
                Assert.AreEqual(4, cachedItemCount, "the shared bake keeps everything");

                recipe.ApplyTo(ref materialDefinition, filteredTexture, (_, _, isInstance) => isInstance);
                Assert.AreEqual(2f, materialDefinition.GetFloat("_ItemCount"), "a hidden instance drops all its items");
            }
            finally { Object.DestroyImmediate(filteredTexture); }
        }

        [Test]
        public void RecipeOnDisable_DestroysTheDataTexture()
        {
            Texture2D dataTexture = recipe.BakeDataTexture(out _);

            Object.DestroyImmediate(recipe);

            Assert.IsTrue(dataTexture == null);
        }
        #endregion

        #region Tint
        [Test]
        public void TintApplyTo_WritesColoursAndSettingsInRadians()
        {
            var tint = new BattleEffectTint();
            JsonUtility.FromJsonOverwrite($"{{\"mode\":2,\"colourA\":{ToJson(Color.red)},\"colourB\":{ToJson(Color.blue)},\"angleDegrees\":90,\"bandsPerEU\":3,\"scrollRate\":0.5}}", tint);
            var materialDefinition = new MaterialDefinition(material);

            tint.ApplyTo(ref materialDefinition);

            Assert.AreEqual(Color.red, materialDefinition.GetColor("_TintColourA"));
            Assert.AreEqual(Color.blue, materialDefinition.GetColor("_TintColourB"));
            Vector4 settings = materialDefinition.GetVector("_TintSettings");
            Assert.AreEqual((int)BattleEffectTintMode.Wave, settings.x);
            Assert.AreEqual(Mathf.PI / 2f, settings.y, 1e-5f);
            Assert.AreEqual(3f, settings.z);
            Assert.AreEqual(0.5f, settings.w);
        }
        #endregion

        #region PropertyRefs
        [Test]
        public void IsBattleEffectMaterial_ShaderWithRecipeProperties_IsTrue()
        {
            Assert.IsTrue(BattleEffectPropertyRefs.IsBattleEffectMaterial(material));
        }

        [TestCase(true, true, 0f, 0f)]
        [TestCase(false, false, 1f, 1f)]
        public void SetPreview_WritesTimeFrameRateAndRetroFlags(bool isFlickerEnabled, bool isJitterEnabled, float expectedDisableFlicker, float expectedDisableJitter)
        {
            var materialDefinition = new MaterialDefinition(material);

            BattleEffectPropertyRefs.SetPreview(ref materialDefinition, 0.75f, 24f, isFlickerEnabled, isJitterEnabled);

            Assert.AreEqual(1f, materialDefinition.GetFloat("_IsPreview"));
            Assert.AreEqual(0.75f, materialDefinition.GetFloat("_PreviewTime"));
            Assert.AreEqual(24f, materialDefinition.GetFloat("_FrameRate"));
            Assert.AreEqual(expectedDisableFlicker, materialDefinition.GetFloat("_DisableFlicker"));
            Assert.AreEqual(expectedDisableJitter, materialDefinition.GetFloat("_DisableJitter"));
        }
        #endregion

        #region RenderSettings
        [Test]
        public void CreateMaterialDefinition_AppliesRecipeTintAndPreview()
        {
            var renderSettings = new BattleEffectRenderSettings { recipe = recipe, tint = new BattleEffectTint(Color.yellow) };

            MaterialDefinition materialDefinition = renderSettings.CreateMaterialDefinition(1.25f, new BattleEffectRetroToggles());

            Assert.AreSame(material, materialDefinition.material);
            Assert.AreEqual(2f, materialDefinition.GetFloat("_ItemCount"));
            Assert.AreEqual(Color.yellow, materialDefinition.GetColor("_TintColourA"));
            Assert.AreEqual(1.25f, materialDefinition.GetFloat("_PreviewTime"));
            Assert.AreEqual(12f, materialDefinition.GetFloat("_FrameRate"), "stepped time keeps the recipe's frame rate");
        }

        [Test]
        public void CreateMaterialDefinition_PreviewHidden_SkipsThoseItems()
        {
            var renderSettings = new BattleEffectRenderSettings { recipe = recipe };
            try
            {
                BattleEffectPreviewVisibility.SetHidden(recipe, BattleEffectEntryId.Item(1), true);
                MaterialDefinition hiddenDefinition = renderSettings.CreateMaterialDefinition(0f, new BattleEffectRetroToggles());
                Assert.AreEqual(1f, hiddenDefinition.GetFloat("_ItemCount"));
                Assert.AreNotSame(recipe.BakeDataTexture(out _), hiddenDefinition.GetTexture("_ItemData"), "its own bake");

                BattleEffectPreviewVisibility.ShowAll(recipe);
                MaterialDefinition shownDefinition = renderSettings.CreateMaterialDefinition(0f, new BattleEffectRetroToggles());
                Assert.AreEqual(2f, shownDefinition.GetFloat("_ItemCount"));
                Assert.AreSame(recipe.BakeDataTexture(out _), shownDefinition.GetTexture("_ItemData"), "back on the shared bake");
            }
            finally { renderSettings.ReleaseTextures(); }
        }

        [Test]
        public void ShowAllRecipes_ClearsEveryRecipe_AndRaisesChangedForEach()
        {
            BattleEffectRecipe other = tracker.Create<BattleEffectRecipe>();
            var changedRecipes = new List<BattleEffectRecipe>();
            void HandleChanged(BattleEffectRecipe changedRecipe) => changedRecipes.Add(changedRecipe);
            try
            {
                BattleEffectPreviewVisibility.SetHidden(recipe, BattleEffectEntryId.Item(0), true);
                BattleEffectPreviewVisibility.SetHidden(other, BattleEffectEntryId.Instance(1), true);
                BattleEffectPreviewVisibility.changed += HandleChanged;

                BattleEffectPreviewVisibility.ShowAllRecipes();

                Assert.IsFalse(BattleEffectPreviewVisibility.HasAnyHidden());
                CollectionAssert.AreEquivalent(new[] { recipe, other }, changedRecipes);
            }
            finally
            {
                BattleEffectPreviewVisibility.changed -= HandleChanged;
                BattleEffectPreviewVisibility.ShowAll(other);
            }
        }

        [TestCase(false, TestName = "ShowAllRecipes_RecipeShownAgainThenDestroyed_IsForgotten")]
        [TestCase(true, TestName = "ShowAllRecipes_RecipeDestroyedWhileHidden_IsSkipped")]
        public void ShowAllRecipes_DestroyedRecipe_RaisesNoChange(bool isStillHidden)
        {
            var destroyed = ScriptableObject.CreateInstance<BattleEffectRecipe>();
            var changedRecipes = new List<BattleEffectRecipe>();
            BattleEffectPreviewVisibility.SetHidden(destroyed, BattleEffectEntryId.Item(0), true);
            if (!isStillHidden) { BattleEffectPreviewVisibility.SetHidden(destroyed, BattleEffectEntryId.Item(0), false); }
            Object.DestroyImmediate(destroyed);
            BattleEffectPreviewVisibility.changed += HandleChanged;
            try
            {
                BattleEffectPreviewVisibility.ShowAllRecipes();

                CollectionAssert.IsEmpty(changedRecipes);
            }
            finally { BattleEffectPreviewVisibility.changed -= HandleChanged; }
            return;
            
            // Local Functions
            void HandleChanged(BattleEffectRecipe changedRecipe) => changedRecipes.Add(changedRecipe);
        }

        [Test]
        public void CreateMaterialDefinition_SmoothTime_OverridesTheRecipeFrameRate()
        {
            var renderSettings = new BattleEffectRenderSettings { recipe = recipe };

            MaterialDefinition materialDefinition = renderSettings.CreateMaterialDefinition(0f, new BattleEffectRetroToggles { isSteppedTime = false });

            Assert.AreEqual(0f, materialDefinition.GetFloat("_FrameRate"));
        }

        [Test]
        public void CreateMaterialDefinition_UsesTheRecipesFitMode()
        {
            recipe.SetPlacement(BattleEffectPlacement.FullScreen);
            var renderSettings = new BattleEffectRenderSettings { recipe = recipe };

            MaterialDefinition materialDefinition = renderSettings.CreateMaterialDefinition(0f, new BattleEffectRetroToggles());

            Assert.AreEqual((int)BattleEffectFit.Stretch, materialDefinition.GetFloat("_FitMode"));
        }

        [Test]
        public void IsRenderable_RecipeWithMaterial_IsTrue()
        {
            Assert.IsTrue(new BattleEffectRenderSettings { recipe = recipe }.isRenderable);
        }
        #endregion
    }
}
