using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class Health : MonoBehaviour
{
    private static readonly List<Health> activeTargets = new();

    [SerializeField] private Team team;
    [SerializeField, Min(1f)] private float maxHealth = 100f;

    private float invulnerableUntil;

    public Team Team => team;
    public float MaxHealth => maxHealth;
    public float CurrentHealth { get; private set; }
    public bool IsAlive => CurrentHealth > 0f;
    public static IReadOnlyList<Health> ActiveTargets => activeTargets;
    public event Action<Health> Died;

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

    public void GrantInvulnerability(float duration)
    {
        invulnerableUntil = Mathf.Max(invulnerableUntil, Time.time + duration);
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

        CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
        if (!IsAlive)
            Died?.Invoke(this);

        return true;
    }
}
