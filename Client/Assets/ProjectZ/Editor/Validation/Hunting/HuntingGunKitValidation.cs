using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    // Keep the incoming menu entry while using the verified native contracts.
    // The older fixed-duration sleep and delayed three-round burst assertions
    // describe the superseded ProjectZ tuning, not the current NDS implementation.
    public static class HuntingGunKitValidation
    {
        [MenuItem("Tools/Project Z/Wildlife/Validate Hunting Guns (Play Mode)")]
        public static void ValidatePlay()
        {
            int contracts = HuntingEquipmentValidation.ValidateGunContracts();
            int integration = HuntingEquipmentValidation.ValidateGunPlay();
            Debug.Log($"[ProjectZ Hunting Guns] PASS {contracts} inventory/rule checks and {integration} play checks.");
        }
    }
}
