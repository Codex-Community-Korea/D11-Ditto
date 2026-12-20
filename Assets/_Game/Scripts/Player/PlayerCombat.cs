using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerController), typeof(Health))]
public sealed class PlayerCombat : MonoBehaviour
{
    [SerializeField] private Material projectileMaterial;
    [SerializeField, Min(0.01f)] private float attackInterval = 0.35f;
    [SerializeField, Min(1f)] private float projectileSpeed = 22f;
    [SerializeField, Min(0.01f)] private float attackRange = 14f;
    [SerializeField, Min(0f)] private float attackDamage = 12f;
    [SerializeField, Min(0.01f)] private float dashDistance = 5f;
    [SerializeField, Min(0.01f)] private float dashDuration = 0.2f;
    [SerializeField, Min(0f)] private float dashCooldown = 3f;
    [SerializeField, Min(0f)] private float skillRadius = 4f;
    [SerializeField, Min(0f)] private float skillDamage = 30f;
    [SerializeField, Min(0f)] private float skillCooldown = 6f;
    [SerializeField, Min(0f)] private float ultimateRadius = 7f;
    [SerializeField, Min(0f)] private float ultimateDamage = 65f;
    [SerializeField, Min(0f)] private float ultimateCooldown = 20f;
    [SerializeField] private bool showHud = true;
    [SerializeField] private Health practiceTarget;
    [SerializeField] private PartyManager party;
    [SerializeField] private CommandController commands;

    private readonly HashSet<Health> areaTargets = new();
    private PlayerController player;
    private Health health;
    private float nextAttack;
    private float nextDash;
    private float nextSkill;
    private float nextUltimate;

    private void Awake()
    {
        player = GetComponent<PlayerController>();
        health = GetComponent<Health>();
    }

    private void Update()
    {
        if (!health.IsAlive || Time.timeScale == 0f || (commands != null && commands.BlocksCombatInput))
            return;

        float now = Time.time;
        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.isPressed && now >= nextAttack
            && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject())
            && (party == null || !party.IsPointerOverHud(mouse.position.ReadValue())))
        {
            Fire();
            nextAttack = now + attackInterval;
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (keyboard.qKey.wasPressedThisFrame && now >= nextDash && player.TryDash(dashDistance, dashDuration))
            nextDash = now + dashCooldown;
        if (keyboard.eKey.wasPressedThisFrame && now >= nextSkill)
        {
            AttackArea(transform.position, skillRadius, skillDamage, true);
            nextSkill = now + skillCooldown;
        }
        if (keyboard.rKey.wasPressedThisFrame && now >= nextUltimate)
        {
            AttackArea(transform.position, ultimateRadius, ultimateDamage, true);
            nextUltimate = now + ultimateCooldown;
        }
    }

    private void Fire()
    {
        Projectile.Spawn(health, transform.position, transform.forward, projectileMaterial,
            attackDamage, projectileSpeed, attackRange, true);
    }

    public void AttackArea(Vector3 center, float radius, float damage, bool canDamagePrison = false)
    {
        areaTargets.Clear();
        foreach (Collider hit in Physics.OverlapSphere(center, radius))
        {
            Health target = hit.GetComponentInParent<Health>();
            if (target != null && areaTargets.Add(target))
                target.TryDamage(damage, health.Team, canDamagePrison);
        }
    }

    private void OnGUI()
    {
        if (!showHud)
            return;

        string status = $"HP {health.CurrentHealth:0}/{health.MaxHealth:0}    Q {CooldownText(nextDash)}    E {CooldownText(nextSkill)}    R {CooldownText(nextUltimate)}";
        GUI.Label(new Rect(16f, 40f, 420f, 24f), status);
        if (practiceTarget != null)
            GUI.Label(new Rect(16f, 64f, 420f, 24f), $"Target HP {practiceTarget.CurrentHealth:0}/{practiceTarget.MaxHealth:0}");
    }

    private static string CooldownText(float readyAt)
    {
        float remaining = readyAt - Time.time;
        return remaining > 0f ? $"{remaining:0.0}s" : "Ready";
    }
}
