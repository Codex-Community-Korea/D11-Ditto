using System;
using UnityEngine;

[DefaultExecutionOrder(50)]
public sealed class AllyWeaponAim : MonoBehaviour
{
    private Transform weapon;
    private Transform rightShoulder;
    private Transform rightElbow;
    private Transform rightHand;
    private Transform leftShoulder;
    private Transform leftElbow;
    private Transform leftHand;
    private bool twoHanded;
    private Vector3 barrelAxis;
    private Vector3 muzzleOffset;

    internal Vector3 Muzzle => transform.TransformPoint(muzzleOffset);
    internal bool HasPose { get; private set; }
    internal bool HoldForward { get; set; }

    internal void Configure(Transform equippedWeapon, bool useBothHands)
    {
        weapon = equippedWeapon;
        twoHanded = useBothHands;
        Animator animator = GetComponentInChildren<Animator>(true);
        if (animator == null)
            return;
        Transform[] rig = animator.GetComponentsInChildren<Transform>(true);
        rightShoulder = Array.Find(rig, bone => bone.name == "upperarm.r");
        rightElbow = Array.Find(rig, bone => bone.name == "lowerarm.r");
        rightHand = Array.Find(rig, bone => bone.name == "hand.r");
        leftShoulder = Array.Find(rig, bone => bone.name == "upperarm.l");
        leftElbow = Array.Find(rig, bone => bone.name == "lowerarm.l");
        leftHand = Array.Find(rig, bone => bone.name == "hand.l");
        HoldForward = true;
    }

    private void LateUpdate()
    {
        HasPose = false;
        if (!HoldForward || weapon == null)
            return;

        Vector3 forward = transform.forward;
        Vector3 right = transform.right;
        if (barrelAxis == Vector3.zero)
        {
            Vector3 localForward = weapon.InverseTransformDirection(forward);
            float x = Mathf.Abs(localForward.x);
            float y = Mathf.Abs(localForward.y);
            float z = Mathf.Abs(localForward.z);
            barrelAxis = x >= y && x >= z ? Vector3.right * Mathf.Sign(localForward.x)
                : y >= z ? Vector3.up * Mathf.Sign(localForward.y) : Vector3.forward * Mathf.Sign(localForward.z);
        }

        if (rightShoulder != null && rightElbow != null && rightHand != null)
        {
            Vector3 grip = twoHanded
                ? rightShoulder.position + forward * 0.6f - Vector3.up * 0.13f - right * 0.18f
                : rightShoulder.position + forward - Vector3.up * 0.035f;
            Reach(rightShoulder, rightElbow, rightHand, grip, right);

            Quaternion correction = Quaternion.FromToRotation(weapon.TransformDirection(barrelAxis), forward);
            rightHand.rotation = correction * rightHand.rotation;
        }

        if (twoHanded && leftShoulder != null && leftElbow != null && leftHand != null)
            Reach(leftShoulder, leftElbow, leftHand, weapon.position + forward * 0.32f - Vector3.up * 0.08f, -right);

        if (!twoHanded)
        {
            Vector3 grip = rightHand != null ? rightHand.position
                : transform.position + right * 0.25f + forward * 0.55f + Vector3.up * 0.25f;
            Quaternion correction = Quaternion.FromToRotation(weapon.TransformDirection(barrelAxis), forward);
            weapon.SetPositionAndRotation(grip + forward * 0.08f, correction * weapon.rotation);
        }

        Vector3 muzzle = weapon.position + forward * 0.2f;
        if (weapon.TryGetComponent(out MeshFilter mesh) && mesh.sharedMesh != null)
        {
            Bounds bounds = mesh.sharedMesh.bounds;
            muzzle = weapon.TransformPoint(bounds.center + Vector3.Scale(bounds.extents, barrelAxis)) + forward * 0.05f;
        }
        muzzleOffset = transform.InverseTransformPoint(muzzle);
        HasPose = true;
    }

    private static void Reach(Transform shoulder, Transform elbow, Transform hand, Vector3 goal, Vector3 side)
    {
        Vector3 start = shoulder.position;
        float upper = Vector3.Distance(start, elbow.position);
        float lower = Vector3.Distance(elbow.position, hand.position);
        Vector3 toward = goal - start;
        if (upper < 0.01f || lower < 0.01f || toward.sqrMagnitude < 0.001f)
            return;

        Vector3 axis = toward.normalized;
        float distance = Mathf.Clamp(toward.magnitude, Mathf.Abs(upper - lower) + 0.001f, upper + lower - 0.001f);
        float along = (upper * upper - lower * lower + distance * distance) / (2f * distance);
        float bend = Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
        Vector3 pole = Vector3.ProjectOnPlane(side * 0.5f - Vector3.up, axis).normalized;
        Vector3 elbowGoal = start + axis * along + pole * bend;
        shoulder.rotation = Quaternion.FromToRotation(elbow.position - start, elbowGoal - start) * shoulder.rotation;
        elbow.rotation = Quaternion.FromToRotation(hand.position - elbow.position, start + axis * distance - elbow.position)
            * elbow.rotation;
    }
}
