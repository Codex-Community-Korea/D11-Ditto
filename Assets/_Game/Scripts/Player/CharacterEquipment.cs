using UnityEngine;

internal static class CharacterEquipment
{
    public static Transform Attach(GameObject visual, GameObject rightHand, GameObject leftHand = null)
    {
        Transform primaryWeapon = null;
        foreach (Transform bone in visual.GetComponentsInChildren<Transform>(true))
        {
            GameObject prefab = bone.name switch
            {
                "handslot.r" => rightHand,
                "handslot.l" => leftHand,
                _ => null
            };

            if (prefab == null)
                continue;

            GameObject equipment = Object.Instantiate(prefab, bone, false);
            equipment.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            if (primaryWeapon == null || bone.name == "handslot.r")
                primaryWeapon = equipment.transform;
        }
        return primaryWeapon;
    }
}
