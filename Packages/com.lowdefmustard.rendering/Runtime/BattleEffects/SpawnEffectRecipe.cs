using UnityEngine;
using UnityEngine.UIElements;

namespace LowDefMustard.Rendering
{
    public abstract class SpawnEffectRecipe : ScriptableObject
    {
        [Header("Spawn Parameters")]
        [SerializeField] private Material material;
        [SerializeField] private BattleEffectPlacement placement = BattleEffectPlacement.Slide;

        // Editor Field References
        public const string materialField = nameof(material);
        public const string placementField = nameof(placement);

        #region PublicMethods
        public Material GetMaterial() => material;
        public BattleEffectPlacement GetPlacement() => placement;
        
        public abstract void ApplyTo(ref MaterialDefinition materialDefinition, BattleEffectTint tint, out Color vertexTint);
        #endregion

        #region InternalMethods
        internal void SetMaterial(Material setMaterial) => material = setMaterial;
        internal void SetPlacement(BattleEffectPlacement setPlacement) => placement = setPlacement;
        #endregion
    }
}
