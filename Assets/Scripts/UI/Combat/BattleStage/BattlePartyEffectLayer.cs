using UnityEngine.UIElements;

namespace Frankie.Combat.UI
{
    [UxmlElement]
    public sealed partial class BattlePartyEffectLayer : VisualElement
    {
        // Holds targeted battle effects over the party (i.e. over a character slide or the party row)

        // Const Tunables
        private const string _ussClassName = "battle-party-effects";

        public BattlePartyEffectLayer()
        {
            AddToClassList(_ussClassName);
            pickingMode = PickingMode.Ignore;
        }
    }
}
