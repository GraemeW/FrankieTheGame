using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using LowDefMustard.Rendering.Editor;
using LowDefMustard.Utils.Tests;

namespace LowDefMustard.Rendering.Tests.Editor
{
    public class BattleEffectDrawerTests
    {
        // Notes:
        //  - Bound values + TrackPropertyValue callbacks land over the next editor updates ~ tests wait on the expected state
        //  - Tracking takes its starting value on an update, missing any edit before it ~ a fresh inspector settles before a test touches it
        //  - The drawers + sections track only their own property (tests verify that parent tracks on child edits)
        //      - this does NOT apply to [SerializeReference] parents (e.g. a shape)
        //      - the shape drawer + the recipe inspector's item / instance headers track the whole object instead

        // State
        private readonly TestObjectTracker tracker = new();
        private EditorWindow window;
        private EditorWindow narrow;
        private DrawerTarget target;
        private SerializedObject serializedObject;

        // Data Structures
        private sealed class DrawerTarget : ScriptableObject
        {
            public BattleEffectFloatRange floatRange = new(1f, 2f);
            public BattleEffectFloatRange constantRange = new(3f);
            public BattleEffectVector2Range halfChangingRange = new(Vector2.zero, new Vector2(0f, 1f));
            public BattleEffectVector2Range vectorRange = new(Vector2.zero, Vector2.one);
            public BattleEffectTint tint = new();
            public SpawnEffectRecipe recipe;
            [BattleEffectTintRecipeField(nameof(recipe))] public BattleEffectTint recipeTint = new();
            public BattleEffectAltColours altColours = new();
            public BattleEffectColourCycle colourCycle = new();
            public BattleEffectBeats beats = new();
            public BattleEffectStripes stripes = new();
            public BattleEffectClip clip = new();
            public BattleEffectOutlineEdgeGradient outlineEdgeGradient = new();
            [SerializeReference] public BattleEffectShape shape = new BattleEffectCircle();
        }
        
        #region Setup
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            window = HeadlessEditorWindow.CreateOffscreenWindow(600f, 800f);
            target = tracker.Create<DrawerTarget>();
            serializedObject = new SerializedObject(target);
            yield return RebuildInspector();
        }

        [TearDown]
        public void TearDown()
        {
            HeadlessEditorWindow.Close(window);
            HeadlessEditorWindow.Close(narrow);
            tracker.DestroyAll();
            window = null;
            narrow = null;
        }
        #endregion

        #region PrivateMethods
        private IEnumerator RebuildInspector()
        {
            window.rootVisualElement.Clear();
            window.rootVisualElement.Add(new InspectorElement(serializedObject));
            yield return TestWait.Until(() => window.rootVisualElement.Query<PropertyField>().First() != null);
            Assert.IsNotNull(window.rootVisualElement.Query<PropertyField>().First(), "Inspector never built");
            yield return HeadlessEditorWindow.Settle();
        }

        private PropertyField FindPropertyField(string propertyPath) => window.rootVisualElement.Query<PropertyField>().Where(field => field.bindingPath == propertyPath).First();
        private static bool IsShown(VisualElement element) => element.style.display != DisplayStyle.None;
        private BattleEffectSection FindSection(string title) => window.rootVisualElement.Query<BattleEffectSection>().Where(section => section.text == title).First();
        private PropertyField FindTintField(string fieldName) => FindPropertyField($"{nameof(DrawerTarget.tint)}.{fieldName}");
        private PropertyField FindRecipeTintField(string fieldName) => FindPropertyField($"{nameof(DrawerTarget.recipeTint)}.{fieldName}");

        private void SetRecipeTintMode(BattleEffectTintMode mode)
        {
            serializedObject.FindProperty($"{nameof(DrawerTarget.recipeTint)}.{BattleEffectTint.modeField}").intValue = (int)mode;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }

        private void SetRecipe(SpawnEffectRecipe recipe)
        {
            serializedObject.FindProperty(nameof(DrawerTarget.recipe)).objectReferenceValue = recipe;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }

        private bool IsRecipeTintSolidOnly()
        {
            return !IsShown(FindRecipeTintField(BattleEffectTint.modeField)) && FindRecipeTintField(BattleEffectTint.colourAField).label == "Colour"
                && !IsShown(FindRecipeTintField(BattleEffectTint.colourBField)) && !IsShown(FindRecipeTintField(BattleEffectTint.angleDegreesField))
                && !IsShown(FindRecipeTintField(BattleEffectTint.bandsPerEUField)) && !IsShown(FindRecipeTintField(BattleEffectTint.scrollRateField));
        }

        private bool IsRecipeTintWaveShown()
        {
            return IsShown(FindRecipeTintField(BattleEffectTint.modeField)) && FindRecipeTintField(BattleEffectTint.colourAField).label == "Colour A"
                && IsShown(FindRecipeTintField(BattleEffectTint.colourBField)) && IsShown(FindRecipeTintField(BattleEffectTint.scrollRateField));
        }
        private PropertyField FindColourCycleField(string fieldName) => FindPropertyField($"{nameof(DrawerTarget.colourCycle)}.{fieldName}");
        private PropertyField FindAltColoursField(string fieldName) => FindPropertyField($"{nameof(DrawerTarget.altColours)}.{fieldName}");
        private static StyleColor GetInputColour(VisualElement field, int index) => field.Query(className: TextInputBaseField<float>.inputUssClassName).AtIndex(index).style.backgroundColor;
        private PropertyField FindBeatsField(string fieldName) => FindPropertyField($"{nameof(DrawerTarget.beats)}.{fieldName}");
        #endregion
        
        #region Tracking
        [UnityTest]
        public IEnumerator TrackPropertyValue_Parent_FiresOnAChildEdit([Values(nameof(DrawerTarget.altColours), nameof(DrawerTarget.floatRange))] string parentName)
        {
            bool isFired = false;
            var trackingElement = new VisualElement();
            window.rootVisualElement.Add(trackingElement);
            trackingElement.TrackPropertyValue(serializedObject.FindProperty(parentName), _ => isFired = true);
            yield return HeadlessEditorWindow.Settle();
            isFired = false;

            if (parentName == nameof(DrawerTarget.altColours)) { serializedObject.FindProperty($"{parentName}.{BattleEffectAltColours.countField}").intValue = 2; }
            else { serializedObject.FindProperty($"{parentName}.{BattleEffectFloatRange.endField}").floatValue = 7f; }
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => isFired);

            Assert.IsTrue(isFired);
        }

        [UnityTest]
        public IEnumerator TrackPropertyValue_Parent_IgnoresASiblingsEdit()
        {
            bool isFired = false;
            var trackingElement = new VisualElement();
            window.rootVisualElement.Add(trackingElement);
            trackingElement.TrackPropertyValue(serializedObject.FindProperty(nameof(DrawerTarget.altColours)), _ => isFired = true);
            yield return HeadlessEditorWindow.Settle(); // Settle first:  an edit before the tracking element's baseline would also never fire (would pass for wrong reason)

            serializedObject.FindProperty($"{nameof(DrawerTarget.beats)}.{BattleEffectBeats.countField}").intValue = 2;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => isFired, 0.5f);

            Assert.IsFalse(isFired);
        }
        #endregion

        #region RangeDrawer
        [UnityTest]
        public IEnumerator RangeDrawer_FloatRange_IsOneRowBoundToStartAndEnd()
        {
            FloatField startField = window.rootVisualElement.Query<FloatField>().Where(field => field.label == "Float Range").First();
            Assert.IsNotNull(startField, "aligned start field labelled w/ the property name");
            FloatField endField = startField.Query<FloatField>().Where(field => field != startField).First();
            Assert.IsNotNull(endField, "end field sits inside the start field");
            Assert.IsNotNull(startField.Query<Label>().Where(label => label.text == "→").First());

            yield return TestWait.Until(() => Mathf.Approximately(endField.value, 2f));
            Assert.AreEqual(1f, startField.value);
            Assert.AreEqual(2f, endField.value);
        }

        [UnityTest]
        public IEnumerator RangeDrawer_EditingTheEndField_WritesTheProperty()
        {
            FloatField startField = window.rootVisualElement.Query<FloatField>().Where(field => field.label == "Float Range").First();
            FloatField endField = startField.Query<FloatField>().Where(field => field != startField).First();
            yield return TestWait.Until(() => Mathf.Approximately(endField.value, 2f));

            endField.value = 5f;
            yield return TestWait.Until(() => Mathf.Approximately(target.floatRange.GetEnd(), 5f));

            Assert.AreEqual(5f, target.floatRange.GetEnd());
            Assert.AreEqual(1f, target.floatRange.GetStart());
        }

        [UnityTest]
        public IEnumerator RangeDrawer_Vector2Range_IsOneRowBoundToStartAndEnd()
        {
            Vector2Field startField = window.rootVisualElement.Query<Vector2Field>().Where(field => field.label == "Vector Range").First();
            Assert.IsNotNull(startField);
            Vector2Field endField = startField.Query<Vector2Field>().Where(field => field != startField).First();
            Assert.IsNotNull(endField);

            yield return TestWait.Until(() => endField.value == Vector2.one);
            Assert.AreEqual(Vector2.zero, startField.value);
            Assert.AreEqual(Vector2.one, endField.value);
        }
        
        [Test]
        public void RangeDrawer_TintsOnlyTheChangingInputs()
        {
            FloatField changing = window.rootVisualElement.Query<FloatField>().Where(field => field.label == "Float Range").First();
            FloatField constant = window.rootVisualElement.Query<FloatField>().Where(field => field.label == "Constant Range").First();
            Vector2Field half = window.rootVisualElement.Query<Vector2Field>().Where(field => field.label == "Half Changing Range").First();
            StyleColor tint = BattleEffectInspectorColours.changingInput;

            Assert.AreEqual(tint, GetInputColour(changing, 0), "1 -> 2:  start");
            Assert.AreEqual(tint, GetInputColour(changing, 1), "1 -> 2:  end");
            Assert.AreEqual(StyleKeyword.Null, GetInputColour(constant, 0).keyword, "3 -> 3");
            Assert.AreEqual(StyleKeyword.Null, GetInputColour(half, 0).keyword, "x 0 -> 0:  start");
            Assert.AreEqual(tint, GetInputColour(half, 1), "y 0 -> 1:  start");
            Assert.AreEqual(StyleKeyword.Null, GetInputColour(half, 2).keyword, "x 0 -> 0:  end");
            Assert.AreEqual(tint, GetInputColour(half, 3), "y 0 -> 1:  end");
        }

        [UnityTest]
        public IEnumerator RangeDrawer_NarrowWindow_KeepsEveryInputInsideTheRow([Values(nameof(DrawerTarget.floatRange), nameof(DrawerTarget.vectorRange))] string rangeName, [Values(300f, 260f)] float width)
        {
            narrow = HeadlessEditorWindow.CreateOffscreenWindow(width, 800f);
            narrow.rootVisualElement.Add(new InspectorElement(serializedObject));
            PropertyField range = null;
            List<VisualElement> inputs = null;
            yield return TestWait.Until(() =>
            {
                range = narrow.rootVisualElement.Query<PropertyField>().Where(field => field.bindingPath == rangeName).First();
                inputs = range?.Query(className: TextInputBaseField<float>.inputUssClassName).ToList();
                return inputs is { Count: > 0 } && inputs[^1].resolvedStyle.width > 0f && !float.IsNaN(inputs[^1].resolvedStyle.width);
            });
            Assert.IsTrue(inputs is { Count: > 0 }, "Range inputs never laid out");

            yield return TestWait.Frames(20); // Layout settles over a few updates
            float rowEdge = narrow.rootVisualElement.worldBound.xMax;
            foreach (VisualElement input in inputs)
            {
                Assert.LessOrEqual(input.worldBound.xMax, rowEdge + 0.5f, $"{input.parent.name} past the edge");
                if (width >= 300f) { Assert.GreaterOrEqual(input.resolvedStyle.width, 12f, "still has room for its value"); }
            }
            Assert.AreEqual(inputs[0].resolvedStyle.width, inputs[inputs.Count / 2].resolvedStyle.width, 7f, "start + end share the row (the end's margin aside)");
        }

        [UnityTest]
        public IEnumerator ClipDrawer_RingLabels_AreNotCutOff()
        {
            serializedObject.FindProperty($"{nameof(DrawerTarget.clip)}.{BattleEffectClip.shapeField}").intValue = (int)BattleEffectClipShape.Ring;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            string path = $"{nameof(DrawerTarget.clip)}.{BattleEffectClip.halfSizeSUField}";
            List<FloatField> axes = null;
            yield return TestWait.Until(() =>
            {
                PropertyField field = window.rootVisualElement.Query<PropertyField>().Where(candidate => candidate.bindingPath == path).First();
                axes = field?.Query<FloatField>().ToList();
                if (field?.GetFirstAncestorOfType<BattleEffectSection>() is { } section) { section.value = true; }
                return axes is { Count: 4 } && axes[0].label == "OR" && axes[0].labelElement.resolvedStyle.width > 0f;
            });

            foreach (FloatField axis in axes)
            {
                Vector2 text = axis.labelElement.MeasureTextSize(axis.label, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                IResolvedStyle style = axis.labelElement.resolvedStyle;
                Assert.GreaterOrEqual(style.width - style.paddingLeft - style.paddingRight, text.x, axis.label);
            }
        }

        [UnityTest]
        public IEnumerator ClipDrawer_ShapeEdit_SwapsTheAxisLabels()
        {
            SerializedProperty shape = serializedObject.FindProperty($"{nameof(DrawerTarget.clip)}.{BattleEffectClip.shapeField}");
            string path = $"{nameof(DrawerTarget.clip)}.{BattleEffectClip.halfSizeSUField}";
            FloatField axis = null;
            yield return TestWait.Until(() =>
            {
                axis = window.rootVisualElement.Query<PropertyField>().Where(candidate => candidate.bindingPath == path).First()?.Q<FloatField>();
                return axis != null;
            });
            Assert.AreEqual("X", axis.label);

            shape.intValue = (int)BattleEffectClipShape.Ring;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => axis.label == "OR");

            shape.intValue = (int)BattleEffectClipShape.Box;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => axis.label == "X");
        }

        [UnityTest]
        public IEnumerator RangeDrawer_EndEdit_RefreshesTheTint()
        {
            FloatField constant = window.rootVisualElement.Query<FloatField>().Where(field => field.label == "Constant Range").First();

            serializedObject.FindProperty($"{nameof(DrawerTarget.constantRange)}.{BattleEffectFloatRange.endField}").floatValue = 4f;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => GetInputColour(constant, 0).keyword != StyleKeyword.Null);

            Assert.AreEqual((StyleColor)BattleEffectInspectorColours.changingInput, GetInputColour(constant, 0));
        }
        #endregion

        #region TintDrawer
        [Test]
        public void TintDrawer_IsAFoldoutNamedForTheProperty()
        {
            Assert.IsNotNull(window.rootVisualElement.Query<Foldout>().Where(foldout => foldout.text == "Tint").First());
        }

        [UnityTest]
        [TestCase(BattleEffectTintMode.Solid, false, false, false, false, ExpectedResult = null)]
        [TestCase(BattleEffectTintMode.Linear, true, true, true, false, ExpectedResult = null)]
        [TestCase(BattleEffectTintMode.Wave, true, true, true, true, ExpectedResult = null)]
        [TestCase(BattleEffectTintMode.Radial, true, false, true, true, ExpectedResult = null)]
        public IEnumerator TintDrawer_ShowsOnlyTheModesFields(BattleEffectTintMode mode, bool isColourBShown, bool isAngleShown, bool isFrequencyShown, bool isSpeedShown)
        {
            // Rebuilt per mode (the drawer reads the mode when it's created)
            serializedObject.FindProperty($"{nameof(DrawerTarget.tint)}.{BattleEffectTint.modeField}").intValue = (int)mode;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return RebuildInspector();

            Assert.AreEqual(isColourBShown, IsShown(FindTintField(BattleEffectTint.colourBField)), "colour B");
            Assert.AreEqual(isAngleShown, IsShown(FindTintField(BattleEffectTint.angleDegreesField)), "angle");
            Assert.AreEqual(isFrequencyShown, IsShown(FindTintField(BattleEffectTint.bandsPerEUField)), "frequency");
            Assert.AreEqual(isSpeedShown, IsShown(FindTintField(BattleEffectTint.scrollRateField)), "speed");
        }

        [UnityTest]
        public IEnumerator TintDrawer_ModeChange_RefreshesTheShownFields()
        {
            PropertyField speedField = FindTintField(BattleEffectTint.scrollRateField);
            Assert.IsFalse(IsShown(speedField), "solid hides speed");

            serializedObject.FindProperty($"{nameof(DrawerTarget.tint)}.{BattleEffectTint.modeField}").intValue = (int)BattleEffectTintMode.Wave;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => IsShown(speedField));

            Assert.IsTrue(IsShown(speedField));
        }

        [UnityTest]
        public IEnumerator TintDrawer_RecipeField_NoRecipe_ShowsOnlyTheColour()
        {
            SetRecipeTintMode(BattleEffectTintMode.Wave);
            yield return RebuildInspector();

            Assert.IsTrue(IsRecipeTintSolidOnly());
        }

        [UnityTest]
        public IEnumerator TintDrawer_NoRecipeField_ShowsTheModesFields()
        {
            serializedObject.FindProperty($"{nameof(DrawerTarget.tint)}.{BattleEffectTint.modeField}").intValue = (int)BattleEffectTintMode.Wave;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return RebuildInspector();

            Assert.IsTrue(IsShown(FindTintField(BattleEffectTint.modeField)), "mode");
            Assert.IsTrue(IsShown(FindTintField(BattleEffectTint.colourBField)), "colour B");
        }

        [UnityTest]
        public IEnumerator TintDrawer_RecipeField_BattleEffectRecipe_ShowsTheModesFields()
        {
            SetRecipeTintMode(BattleEffectTintMode.Wave);
            SetRecipe(tracker.Create<BattleEffectRecipe>());
            yield return RebuildInspector();

            Assert.IsTrue(IsRecipeTintWaveShown());
        }

        [UnityTest]
        public IEnumerator TintDrawer_RecipeField_CustomMaterialRecipe_ShowsOnlyTheColourAndKeepsTheMode()
        {
            SetRecipeTintMode(BattleEffectTintMode.Wave);
            SetRecipe(tracker.Create<CustomMaterialRecipe>());
            yield return RebuildInspector();

            Assert.IsTrue(IsRecipeTintSolidOnly());
            Assert.AreEqual((int)BattleEffectTintMode.Wave, serializedObject.FindProperty($"{nameof(DrawerTarget.recipeTint)}.{BattleEffectTint.modeField}").intValue, "hidden, not rewritten");
        }

        [UnityTest]
        public IEnumerator TintDrawer_RecipeField_RecipeChange_RefreshesTheShownFields()
        {
            SetRecipeTintMode(BattleEffectTintMode.Wave);
            SetRecipe(tracker.Create<BattleEffectRecipe>());
            yield return RebuildInspector();
            Assert.IsTrue(IsRecipeTintWaveShown(), "battle effect recipe shows the mode");

            SetRecipe(tracker.Create<CustomMaterialRecipe>());
            yield return TestWait.Until(IsRecipeTintSolidOnly);
            Assert.IsTrue(IsRecipeTintSolidOnly(), "custom material recipe shows only the colour");

            SetRecipe(tracker.Create<BattleEffectRecipe>());
            yield return TestWait.Until(IsRecipeTintWaveShown);
            Assert.IsTrue(IsRecipeTintWaveShown(), "back to a battle effect recipe shows the mode again");
        }
        #endregion

        #region AltColoursDrawer
        [Test]
        public void AltColoursDrawer_IsAFoldoutNamedForTheProperty()
        {
            Assert.IsNotNull(window.rootVisualElement.Query<Foldout>().Where(foldout => foldout.text == "Alt Colours").First());
        }

        [UnityTest]
        [TestCase(0, false, false, false, ExpectedResult = null)]
        [TestCase(1, true, false, false, ExpectedResult = null)]
        [TestCase(3, true, true, true, ExpectedResult = null)]
        public IEnumerator AltColoursDrawer_ShowsOnlyTheCountsColours(int count, bool isColourBShown, bool isColourCShown, bool isColourDShown)
        {
            // Rebuilt per count (the drawer reads the count when it's created)
            serializedObject.FindProperty($"{nameof(DrawerTarget.altColours)}.{BattleEffectAltColours.countField}").intValue = count;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return RebuildInspector();

            Assert.AreEqual(isColourBShown, IsShown(FindAltColoursField(BattleEffectAltColours.colourBField)), "colour B");
            Assert.AreEqual(isColourCShown, IsShown(FindAltColoursField(BattleEffectAltColours.colourCField)), "colour C");
            Assert.AreEqual(isColourDShown, IsShown(FindAltColoursField(BattleEffectAltColours.colourDField)), "colour D");
        }

        [UnityTest]
        public IEnumerator AltColoursDrawer_CountChange_RefreshesTheShownColours()
        {
            PropertyField colourBField = FindAltColoursField(BattleEffectAltColours.colourBField);
            Assert.IsFalse(IsShown(colourBField), "a count of 0 hides colour B");

            serializedObject.FindProperty($"{nameof(DrawerTarget.altColours)}.{BattleEffectAltColours.countField}").intValue = 1;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => IsShown(colourBField));

            Assert.IsTrue(IsShown(colourBField));
        }
        #endregion

        #region ColourCycleDrawer
        [Test]
        public void ColourCycleDrawer_IsAFoldoutNamedForTheProperty()
        {
            Assert.IsNotNull(window.rootVisualElement.Query<Foldout>().Where(foldout => foldout.text == "Colour Cycle").First());
        }

        [UnityTest]
        public IEnumerator ColourCycleDrawer_CopySource_HidesTheRate()
        {
            PropertyField rateField = FindColourCycleField(BattleEffectColourCycle.rateField);
            Assert.IsTrue(IsShown(rateField), "time source shows the rate");

            serializedObject.FindProperty($"{nameof(DrawerTarget.colourCycle)}.{BattleEffectColourCycle.sourceField}").enumValueIndex = (int)BattleEffectColourSource.Copy;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => !IsShown(rateField));

            Assert.IsFalse(IsShown(rateField));
        }

        [UnityTest]
        public IEnumerator ColourCycleDrawer_PatternSource_ShowsThePatternAndRate()
        {
            PropertyField patternField = FindColourCycleField(BattleEffectColourCycle.patternField);
            Assert.IsFalse(IsShown(patternField), "time source hides the pattern");

            serializedObject.FindProperty($"{nameof(DrawerTarget.colourCycle)}.{BattleEffectColourCycle.sourceField}").enumValueIndex = (int)BattleEffectColourSource.Pattern;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => IsShown(patternField));

            Assert.IsTrue(IsShown(patternField));
            Assert.IsTrue(IsShown(FindColourCycleField(BattleEffectColourCycle.rateField)), "its steps per second");
        }
        #endregion

        #region BeatsDrawer
        [UnityTest]
        public IEnumerator BeatsDrawer_ShowsOnlyTheCountsBeats()
        {
            PropertyField beatAField = FindBeatsField(BattleEffectBeats.beatAField);
            PropertyField beatCField = FindBeatsField(BattleEffectBeats.beatCField);
            Assert.IsFalse(IsShown(beatAField), "a count of 0 hides every beat");

            serializedObject.FindProperty($"{nameof(DrawerTarget.beats)}.{BattleEffectBeats.countField}").intValue = 2;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => IsShown(beatAField));

            Assert.IsTrue(IsShown(FindBeatsField(BattleEffectBeats.beatBField)), "beat B");
            Assert.IsFalse(IsShown(beatCField), "beat C");
        }

        [UnityTest]
        public IEnumerator BeatsDrawer_ShowsThePatternOnceBeatsAreInUse()
        {
            PropertyField patternField = FindBeatsField(BattleEffectBeats.patternField);
            Assert.IsFalse(IsShown(patternField), "a count of 0 hides the pattern");

            serializedObject.FindProperty($"{nameof(DrawerTarget.beats)}.{BattleEffectBeats.countField}").intValue = 1;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => IsShown(patternField));

            Assert.IsTrue(IsShown(patternField));
            Assert.IsTrue(IsShown(FindBeatsField(BattleEffectBeats.patternRateField)), "its steps per second");
        }

        [UnityTest]
        public IEnumerator BeatsDrawer_APatternInUse_HidesTheBeatStarts()
        {
            PropertyField startField = FindBeatsField($"{BattleEffectBeats.beatAField}.{BattleEffectBeat.startSecondsField}");
            Assert.IsTrue(IsShown(startField), "no pattern shows the start");

            serializedObject.FindProperty($"{nameof(DrawerTarget.beats)}.{BattleEffectBeats.patternField}").stringValue = "0101";
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return null;
            yield return null;
            Assert.IsTrue(IsShown(startField), "a pattern w/o a rate is unused");

            serializedObject.FindProperty($"{nameof(DrawerTarget.beats)}.{BattleEffectBeats.patternRateField}").floatValue = 20f;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => !IsShown(startField));

            Assert.IsFalse(IsShown(startField));
        }
        #endregion

        #region SectionDrawers
        [Test]
        public void SectionDrawers_Unused_AreFoldedWithTheirSettingsHidden()
        {
            Assert.IsFalse(FindSection("Stripes").value, "stripes (0 per EU) folded");
            Assert.IsFalse(IsShown(FindPropertyField($"{nameof(DrawerTarget.stripes)}.{BattleEffectStripes.dutyFractionField}")));
            Assert.IsFalse(FindSection("Clip").value, "clip (none) folded");
            Assert.IsFalse(IsShown(FindPropertyField($"{nameof(DrawerTarget.clip)}.{BattleEffectClip.halfSizeSUField}")));
            Assert.IsFalse(IsShown(FindPropertyField($"{nameof(DrawerTarget.clip)}.{BattleEffectClip.offsetSUField}")));
            Assert.IsFalse(FindSection("Outline Edge Gradient").value, "edge gradient (off) folded");
            Assert.IsFalse(IsShown(FindPropertyField($"{nameof(DrawerTarget.outlineEdgeGradient)}.{BattleEffectOutlineEdgeGradient.colourField}")));
            Assert.IsFalse(FindSection("Alt Colours").IsEnabled(), "alt colours (count 0)");
        }

        [UnityTest]
        public IEnumerator SectionDrawers_TurningOn_EnablesAndShowsTheSettings()
        {
            PropertyField dutyField = FindPropertyField($"{nameof(DrawerTarget.stripes)}.{BattleEffectStripes.dutyFractionField}");

            serializedObject.FindProperty($"{nameof(DrawerTarget.stripes)}.{BattleEffectStripes.stripesPerEUField}").floatValue = 8f;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => IsShown(dutyField));

            Assert.IsTrue(IsShown(dutyField));
            Assert.IsTrue(FindSection("Stripes").IsEnabled());
        }

        [UnityTest]
        public IEnumerator SectionDrawers_InUse_StartUnfolded()
        {
            serializedObject.FindProperty($"{nameof(DrawerTarget.clip)}.{BattleEffectClip.shapeField}").intValue = (int)BattleEffectClipShape.Diamond;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return RebuildInspector();

            Assert.IsTrue(FindSection("Clip").value);
            Assert.IsTrue(IsShown(FindPropertyField($"{nameof(DrawerTarget.clip)}.{BattleEffectClip.halfSizeSUField}")));
            Assert.IsTrue(IsShown(FindPropertyField($"{nameof(DrawerTarget.clip)}.{BattleEffectClip.offsetSUField}")));
        }
        #endregion

        #region ShapeDrawer
        [Test]
        public void ShapeDrawer_ListsEveryShapeAndShowsTheCurrentOne()
        {
            DropdownField typeField = window.rootVisualElement.Query<DropdownField>().Where(field => field.label == "Shape").First();

            Assert.IsNotNull(typeField);
            CollectionAssert.IsSubsetOf(new[] { "Chevron", "Circle", "Diamond", "Segment", "Squiggle" }, typeField.choices);
            Assert.AreEqual(TypeCache.GetTypesDerivedFrom<BattleEffectShape>().Count(type => !type.IsAbstract), typeField.choices.Count);
            Assert.AreEqual("Circle", typeField.value);
        }

        [UnityTest]
        public IEnumerator ShapeDrawer_PickingAType_SwapsTheShapeAndItsSettings()
        {
            DropdownField typeField = window.rootVisualElement.Query<DropdownField>().Where(field => field.label == "Shape").First();

            typeField.value = "Diamond";
            yield return TestWait.Until(() => FindPropertyField($"{nameof(DrawerTarget.shape)}.{BattleEffectDiamond.aspectRatioField}") != null);

            Assert.IsInstanceOf<BattleEffectDiamond>(target.shape);
            Assert.IsNotNull(FindPropertyField($"{nameof(DrawerTarget.shape)}.{BattleEffectDiamond.aspectRatioField}"), "diamond settings shown");
        }

        [UnityTest]
        public IEnumerator ShapeDrawer_ShapeSwappedOutsideTheDrawer_UpdatesTheDropdown()
        {
            // e.g. undo / redo
            DropdownField typeField = window.rootVisualElement.Query<DropdownField>().Where(field => field.label == "Shape").First();

            serializedObject.FindProperty(nameof(DrawerTarget.shape)).managedReferenceValue = new BattleEffectSquiggle();
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => typeField.value == "Squiggle");

            Assert.AreEqual("Squiggle", typeField.value);
            Assert.IsNotNull(FindPropertyField($"{nameof(DrawerTarget.shape)}.{BattleEffectSquiggle.wavelengthSUField}"), "squiggle settings shown");
        }

        [UnityTest]
        public IEnumerator ShapeDrawer_ShownWhen_ShowsTheSettingOnlyForItsValues()
        {
            serializedObject.FindProperty(nameof(DrawerTarget.shape)).managedReferenceValue = new BattleEffectSquiggle();
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => FindPropertyField($"{nameof(DrawerTarget.shape)}.{BattleEffectSquiggle.plateauFractionField}") != null);
            PropertyField plateauField = FindPropertyField($"{nameof(DrawerTarget.shape)}.{BattleEffectSquiggle.plateauFractionField}");
            Assert.IsFalse(IsShown(plateauField), "sine");

            serializedObject.FindProperty($"{nameof(DrawerTarget.shape)}.{BattleEffectSquiggle.waveformField}").intValue = (int)BattleEffectWaveform.Trapezoid;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => IsShown(plateauField));

            Assert.IsTrue(IsShown(plateauField), "trapezoid");
            Assert.IsFalse(IsShown(FindPropertyField($"{nameof(DrawerTarget.shape)}.{BattleEffectSquiggle.dutyFractionField}")), "duty:  pulse only");

            serializedObject.FindProperty($"{nameof(DrawerTarget.shape)}.{BattleEffectSquiggle.waveformField}").intValue = (int)BattleEffectWaveform.Pulse;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            yield return TestWait.Until(() => IsShown(FindPropertyField($"{nameof(DrawerTarget.shape)}.{BattleEffectSquiggle.dutyFractionField}")));

            Assert.IsTrue(IsShown(plateauField), "pulse plateau");
            Assert.IsTrue(IsShown(FindPropertyField($"{nameof(DrawerTarget.shape)}.{BattleEffectSquiggle.dutyFractionField}")), "pulse duty");
        }
        #endregion
    }
}
