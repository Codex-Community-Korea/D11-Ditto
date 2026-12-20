using UnityEngine;

internal static class CharacterWallClearance
{
    public static bool Overlaps(CharacterController motor, Vector3 position, int wallLayers)
    {
        Vector3 center = position + motor.transform.rotation * motor.center;
        float halfSegment = Mathf.Max(0f, motor.height * 0.5f - motor.radius);
        Vector3 axis = Vector3.up * halfSegment;
        float radius = Mathf.Max(0.01f, motor.radius - motor.skinWidth);
        return Physics.CheckCapsule(center - axis, center + axis, radius, wallLayers, QueryTriggerInteraction.Ignore);
    }
}
