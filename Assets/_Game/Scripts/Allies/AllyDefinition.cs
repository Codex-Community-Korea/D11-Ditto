using System;
using UnityEngine;

[Serializable]
public sealed class AllyDefinition
{
    public enum Role { Sword, Archer, Mage, Guardian }

    public string displayName = "Sword";
    [TextArea] public string description;
    public Role role;
    public GameObject visualPrefab;
    public GameObject rightHand;
    public GameObject leftHand;
    public Color color = new(0.3f, 0.85f, 1f);
    [Min(1f)] public float maxHealth = 120f;
    [Min(0f)] public float moveSpeed = 5.5f;
    [Min(0f)] public float damage = 15f;
    [Min(0.01f)] public float attackInterval = 0.75f;
    [Min(0.01f)] public float attackRange = 2f;
    public bool ranged;
}
