#if UNITY_EDITOR
using UnityEngine;

namespace LowDefMustard.Rendering.Editor
{
    public sealed class BattleEffectSettings : ScriptableObject
    {
        // Tunables
        [SerializeField][Tooltip("Bound to new battle effect recipes (must use BattleEffect shader graph)")] private Material defaultRecipeMaterial;

        // Editor Field References
        public const string defaultRecipeMaterialField = nameof(defaultRecipeMaterial);

        #region PublicMethods
        public Material GetDefaultRecipeMaterial() => defaultRecipeMaterial;
        #endregion

        #region InternalMethods
        internal void SetDefaultRecipeMaterial(Material setMaterial) => defaultRecipeMaterial = setMaterial;
        #endregion
    }
}
#endif
