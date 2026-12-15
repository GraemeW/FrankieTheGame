using UnityEngine.UIElements;

namespace Frankie.Combat.UI
{
    [UxmlElement]
    public sealed partial class BattleEffectLayer : VisualElement
    {
        // Holds targeted battle effects over the enemies (i.e. over an enemy slide or row)
        
        // Const Tunables
        private const string _ussClassName = "battle-effects";

        public BattleEffectLayer()
        {
            AddToClassList(_ussClassName);
            pickingMode = PickingMode.Ignore;
        }
    }
}
