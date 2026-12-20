using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerController), typeof(Health))]
public sealed class PlayerCombat : MonoBehaviour
{
    [SerializeField] private Material projectileMaterial;
    [SerializeField] private Material impactMaterial;
    [SerializeField, Min(0f)] private float skillShake = 0.1f;
    [SerializeField, Min(0f)] private float ultimateShake = 0.22f;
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
    private AugmentManager augments;
    private CameraFollow cameraFollow;
    private float nextAttack;
    private float nextDash;
    private float nextSkill;
    private float nextUltimate;

    internal CommandController Commands => commands;

    private void Awake()
    {
        player = GetComponent<PlayerController>();
        health = GetComponent<Health>();
        augments = GetComponent<AugmentManager>();
    }

    internal void SetAugments(AugmentManager manager)
    {
        augments = manager;
    }

    private void Start()
    {
        if (player.GameplayCamera != null)
            cameraFollow = player.GameplayCamera.GetComponent<CameraFollow>();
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
            ShowImpact(skillRadius, skillShake, 0.16f, new Color(0.35f, 0.8f, 1f));
            nextSkill = now + skillCooldown;
        }
        if (keyboard.rKey.wasPressedThisFrame && now >= nextUltimate)
        {
            AttackArea(transform.position, ultimateRadius, ultimateDamage, true);
            ShowImpact(ultimateRadius, ultimateShake, 0.25f, new Color(0.75f, 0.55f, 1f));
            nextUltimate = now + ultimateCooldown;
        }
    }

    private void ShowImpact(float radius, float shake, float duration, Color color)
    {
        Vector3 center = transform.position - Vector3.up * player.GetComponent<CharacterController>().height * 0.5f;
        AreaIndicator.Show(center, radius, duration, impactMaterial != null ? impactMaterial : projectileMaterial,
            color, 0.24f);
        if (cameraFollow != null)
            cameraFollow.Shake(shake, duration);
    }

    private void Fire()
    {
        float damage = attackDamage * (augments != null ? augments.PlayerDamageMultiplier : 1f);
        Projectile.Spawn(health, transform.position, transform.forward, projectileMaterial,
            damage, projectileSpeed, attackRange, true);
        if (augments == null || !augments.HasExtraShot)
            return;

        float extraDamage = damage * augments.ExtraShotDamageMultiplier;
        float angle = augments.ExtraShotAngle;
        Projectile.Spawn(health, transform.position, Quaternion.AngleAxis(-angle, Vector3.up) * transform.forward,
            projectileMaterial, extraDamage, projectileSpeed, attackRange, true);
        Projectile.Spawn(health, transform.position, Quaternion.AngleAxis(angle, Vector3.up) * transform.forward,
            projectileMaterial, extraDamage, projectileSpeed, attackRange, true);
    }

    public void AttackArea(Vector3 center, float radius, float damage, bool canDamagePrison = false)
    {
        ApplyAreaDamage(center, radius, damage * (augments != null ? augments.PlayerDamageMultiplier : 1f),
            canDamagePrison);
    }

    internal void ApplyAreaDamage(Vector3 center, float radius, float damage, bool canDamagePrison)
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
        Color previous = GUI.color;
        GUI.color = new Color(0.12f, 0.19f, 0.22f);
        GUI.DrawTexture(new Rect(16f, 59f, 156f, 4f), Texture2D.whiteTexture);
        GUI.color = new Color(0.35f, 0.92f, 0.68f);
        GUI.DrawTexture(new Rect(16f, 59f, 156f * Mathf.Clamp01(health.CurrentHealth / health.MaxHealth), 4f),
            Texture2D.whiteTexture);
        GUI.color = previous;
        if (practiceTarget != null)
            GUI.Label(new Rect(16f, 112f, 420f, 24f), $"Target HP {practiceTarget.CurrentHealth:0}/{practiceTarget.MaxHealth:0}");
    }

    private static string CooldownText(float readyAt)
    {
        float remaining = readyAt - Time.time;
        return remaining > 0f ? $"{remaining:0.0}s" : "Ready";
    }
}
