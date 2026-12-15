using UnityEngine;

namespace Frankie.Inventory
{
    [CreateAssetMenu(fileName = "EquipableItem", menuName = "Inventory/Equipable Item", order = 26)]
    public class EquipableItem : EquipableItemBase
    {
        // Tunables
        [Header("Equipable Item Properties")]
        [SerializeField] private EquipLocation equipLocation;

        // Editor Field References
        internal const string equipLocationField = nameof(equipLocation);

        // Public Methods
        public override EquipLocation GetEquipLocation() => equipLocation;
    }
}
