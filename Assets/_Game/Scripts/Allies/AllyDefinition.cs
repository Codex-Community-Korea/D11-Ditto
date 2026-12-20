using System;
using UnityEngine;

[Serializable]
public sealed class AllyDefinition
{
    public enum Role { Sword, Archer, Mage, Guardian }
    public enum ShotOrigin { Body, Barrel, StaffTip, Bow }

    public string displayName = "Sword";
    [TextArea] public string description;
    public Role role;
    public GameObject visualPrefab;
    public GameObject rightHand;
    public GameObject leftHand;
    public GameObject skillVfx;
    public AnimationClip attackClip;
    public AnimationClip aimClip;
    public ShotOrigin shotOrigin;
    public GameObject projectileModel;
    [Range(0f, 1f)] public float shotRelease = 0.35f;
    [Min(0f)] public float orbitRadius;
    [Min(0.1f)] public float orbitDuration = 2f;
    [Min(0.05f)] public float orbitHitInterval = 0.4f;
    [Min(0f)] public float orbitDamage = 6f;
    public Color color = new(0.3f, 0.85f, 1f);
    [Min(1f)] public float maxHealth = 120f;
    [Min(0f)] public float moveSpeed = 5.5f;
    [Min(0f)] public float damage = 15f;
    [Min(0.01f)] public float attackInterval = 0.75f;
    [Min(0.01f)] public float attackRange = 2f;
    public bool ranged;
}
