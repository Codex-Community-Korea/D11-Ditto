using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class Health : MonoBehaviour
{
    private static readonly List<Health> activeTargets = new();

    [SerializeField] private Team team;
    [SerializeField, Min(1f)] private float maxHealth = 100f;

    private float invulnerableUntil;
    private float shield;
    private float shieldUntil;

    public Team Team => team;
    public float MaxHealth => maxHealth;
    public float CurrentHealth { get; private set; }
    public float DamageMultiplier { get; set; } = 1f;
    public bool IsAlive => CurrentHealth > 0f;
    public static IReadOnlyList<Health> ActiveTargets => activeTargets;
    public event Action<Health> Died;
    public static event Action<Health, float> Damaged;

    private void Awake()
    {
        CurrentHealth = maxHealth;
    }

    private void OnEnable()
    {
        activeTargets.Add(this);
    }

    private void OnDisable()
    {
        activeTargets.Remove(this);
    }

    public void Initialize(Team initialTeam, float initialMaxHealth)
    {
        team = initialTeam;
        maxHealth = Mathf.Max(1f, initialMaxHealth);
        CurrentHealth = maxHealth;
        invulnerableUntil = 0f;
        shield = 0f;
        shieldUntil = 0f;
        DamageMultiplier = 1f;
    }

    public bool TryRevive(float healthFraction)
    {
        if (IsAlive || healthFraction <= 0f)
            return false;

        CurrentHealth = maxHealth * Mathf.Clamp01(healthFraction);
        return true;
    }

    public void GrantInvulnerability(float duration)
    {
        invulnerableUntil = Mathf.Max(invulnerableUntil, Time.time + duration);
    }

    public void GrantShield(float amount, float duration)
    {
        if (!IsAlive || amount <= 0f || duration <= 0f)
            return;

        shield = Time.time < shieldUntil ? Mathf.Max(shield, amount) : amount;
        shieldUntil = Time.time + duration;
    }

    public bool CanBeHitBy(Team attacker, bool canDamagePrison)
    {
        if (!isActiveAndEnabled || !IsAlive || attacker == team)
            return false;

        if (team == global::Team.Prison)
            return attacker == global::Team.Allies && canDamagePrison;

        return attacker != global::Team.Prison;
    }

    public bool TryDamage(float amount, Team attacker, bool canDamagePrison = false)
    {
        if (amount <= 0f || Time.time < invulnerableUntil || !CanBeHitBy(attacker, canDamagePrison))
            return false;

        amount *= Mathf.Max(0f, DamageMultiplier);
        if (Time.time < shieldUntil && shield > 0f)
        {
            float absorbed = Mathf.Min(amount, shield);
            shield -= absorbed;
            amount -= absorbed;
        }
        float lostHealth = Mathf.Min(CurrentHealth, amount);
        CurrentHealth -= lostHealth;
        if (lostHealth > 0f)
            Damaged?.Invoke(this, lostHealth);
        if (!IsAlive)
            Died?.Invoke(this);

        return true;
    }
}
