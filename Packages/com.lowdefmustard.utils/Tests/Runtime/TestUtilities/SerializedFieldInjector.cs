#if UNITY_EDITOR
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LowDefMustard.Utils.Tests
{
    public static class SerializedFieldInjector
    {
        // Use in testing to set a private [SerializeField] in the same manner that the inspector would

        private static SerializedProperty GetProperty(SerializedObject serializedObject, Object target, string fieldName)
        {
            SerializedProperty property = serializedObject.FindProperty(fieldName);
            Assert.IsNotNull(property, $"{target.GetType().Name} has no serialized field {fieldName}");
            return property;
        }
        
        public static void Set(Object target, string fieldName, Object value)
        {
            using var serializedObject = new SerializedObject(target);
            GetProperty(serializedObject, target, fieldName).objectReferenceValue = value;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetArray<T>(Object target, string fieldName, params T[] values) where T : Object
        {
            using var serializedObject = new SerializedObject(target);
            SerializedProperty property = GetProperty(serializedObject, target, fieldName);
            Assert.IsTrue(property.isArray, $"{target.GetType().Name}.{fieldName} is not an array/list");
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) { property.GetArrayElementAtIndex(i).objectReferenceValue = values[i]; }
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetValue(Object target, string fieldName, object value)
        {
            // For [Serializable] plain-class/struct fields ~ copied in whole via boxedValue
            using var serializedObject = new SerializedObject(target);
            GetProperty(serializedObject, target, fieldName).boxedValue = value;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetValueArray<T>(Object target, string fieldName, params T[] values)
        {
            // For arrays/lists of [Serializable] plain classes/structs ~ boxedValue can't set the array itself, so each element in turn
            using var serializedObject = new SerializedObject(target);
            SerializedProperty property = GetProperty(serializedObject, target, fieldName);
            Assert.IsTrue(property.isArray, $"{target.GetType().Name}.{fieldName} is not an array/list");
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) { property.GetArrayElementAtIndex(i).boxedValue = values[i]; }
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif
