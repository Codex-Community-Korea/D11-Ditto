using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(CharacterController), typeof(Health))]
public sealed class EnemyController : MonoBehaviour
{
    private enum AttackType { Melee, Ranged, Slam }

    [SerializeField] private AttackType attackType;
    [SerializeField, Min(0f)] private float moveSpeed = 3.5f;
    [SerializeField, Min(0f)] private float attackDamage = 8f;
    [SerializeField, Min(0.01f)] private float attackInterval = 1f;
    [SerializeField, Min(0.01f)] private float attackRange = 1.5f;
    [SerializeField, Min(0f)] private float retreatDistance = 6f;
    [SerializeField, Min(0.01f)] private float projectileSpeed = 15f;
    [SerializeField, Min(0.01f)] private float slamWindup = 0.7f;
    [SerializeField] private Material effectMaterial;
    [SerializeField] private Color warningColor = new(1f, 0.18f, 0.08f);

    private readonly List<Health> slamTargets = new();
    private CharacterController motor;
    private Health health;
    private LineRenderer warning;
    private float verticalSpeed;
    private float nextAttack;
    private float slamAt;
    private float clearWarningAt;

    private void Awake()
    {
        motor = GetComponent<CharacterController>();
        health = GetComponent<Health>();
    }

    private void OnEnable()
    {
        health.Died += OnDied;
    }

    private void OnDisable()
    {
        health.Died -= OnDied;
        slamAt = 0f;
        clearWarningAt = 0f;
        if (warning != null)
            warning.enabled = false;
    }

    private void OnDied(Health defeated)
    {
        gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!health.IsAlive || Time.deltaTime <= 0f)
            return;

        if (clearWarningAt > 0f && Time.time >= clearWarningAt)
        {
            warning.enabled = false;
            clearWarningAt = 0f;
        }

        if (slamAt > 0f)
        {
            if (Time.time >= slamAt)
                FinishSlam();
            return;
        }

        Health target = FindTarget();
        if (target == null)
        {
            Move(Vector3.zero);
            return;
        }

        Vector3 offset = target.transform.position - transform.position;
        offset.y = 0f;
        float distance = offset.magnitude;
        Vector3 direction = offset.normalized;
        if (distance > 0.001f)
            transform.rotation = Quaternion.LookRotation(direction);

        if (distance > attackRange)
            Move(direction);
        else if (attackType == AttackType.Ranged && distance < retreatDistance)
            Move(-direction);
        else
            Move(Vector3.zero);

        if (distance <= attackRange && Time.time >= nextAttack)
            Attack(target);
    }

    private Health FindTarget()
    {
        Health nearest = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (Health candidate in Health.ActiveTargets)
        {
            if (!candidate.CanBeHitBy(health.Team, false))
                continue;

            float distance = (candidate.transform.position - transform.position).sqrMagnitude;
            if (distance < nearestDistance)
            {
                nearest = candidate;
                nearestDistance = distance;
            }
        }
        return nearest;
    }

    private void Move(Vector3 direction)
    {
        if (motor.isGrounded && verticalSpeed < 0f)
            verticalSpeed = 0f;

        verticalSpeed += Physics.gravity.y * Time.deltaTime;
        motor.Move((direction * moveSpeed + Vector3.up * verticalSpeed) * Time.deltaTime);
    }

    private void Attack(Health target)
    {
        nextAttack = Time.time + attackInterval;
        switch (attackType)
        {
            case AttackType.Melee:
                target.TryDamage(attackDamage, health.Team);
                break;
            case AttackType.Ranged:
                Vector3 direction = target.transform.position - transform.position;
                if (direction.sqrMagnitude > 0.0001f)
                    Projectile.Spawn(health, transform.position, direction, effectMaterial,
                        attackDamage, projectileSpeed, attackRange);
                break;
            case AttackType.Slam:
                slamAt = Time.time + slamWindup;
                ShowSlamWarning();
                break;
        }
    }

    private void ShowSlamWarning()
    {
        if (warning == null)
        {
            GameObject ring = new("Slam Warning");
            ring.transform.SetParent(transform, false);
            warning = ring.AddComponent<LineRenderer>();
            warning.useWorldSpace = false;
            warning.loop = true;
            warning.alignment = LineAlignment.TransformZ;
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            warning.positionCount = 48;
            if (effectMaterial != null)
                warning.sharedMaterial = effectMaterial;
            MaterialPropertyBlock properties = new();
            properties.SetColor("_BaseColor", warningColor);
            warning.SetPropertyBlock(properties);
        }

        warning.transform.localPosition = motor.center + Vector3.down * (motor.height * 0.5f - 0.04f);
        warning.widthMultiplier = 0.08f;
        for (int index = 0; index < warning.positionCount; index++)
        {
            float angle = index * Mathf.PI * 2f / warning.positionCount;
            warning.SetPosition(index, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * attackRange);
        }
        warning.enabled = true;
    }

    private void FinishSlam()
    {
        slamAt = 0f;
        warning.widthMultiplier = 0.28f;
        clearWarningAt = Time.time + 0.12f;
        slamTargets.Clear();
        foreach (Health candidate in Health.ActiveTargets)
        {
            if (!candidate.CanBeHitBy(health.Team, false))
                continue;

            Vector3 offset = candidate.transform.position - transform.position;
            offset.y = 0f;
            if (offset.sqrMagnitude <= attackRange * attackRange)
                slamTargets.Add(candidate);
        }
        foreach (Health target in slamTargets)
            target.TryDamage(attackDamage, health.Team);
    }
}
