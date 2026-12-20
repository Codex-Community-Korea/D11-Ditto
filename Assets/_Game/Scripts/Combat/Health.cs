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
    private bool unlimitedHealth;
    private AugmentManager augments;
    private float maxHealthMultiplier = 1f;
    private float chargeBonusUntil;
    private float defendBonusUntil;
    private Health tauntSource;
    private float tauntUntil;

    public Team Team => team;
    public float MaxHealth => maxHealth * maxHealthMultiplier;
    public float CurrentHealth { get; private set; }
    public float DamageMultiplier { get; set; } = 1f;
    public bool IsAlive => CurrentHealth > 0f;
    public static IReadOnlyList<Health> ActiveTargets => activeTargets;
    public event Action<Health> Died;
    public static event Action<Health, float> Damaged;
    internal float AttackFrequency => (augments != null ? augments.AttackFrequency : 1f)
        * (Time.time < defendBonusUntil ? 2f : 1f);
    internal Health TauntTarget => Time.time < tauntUntil && tauntSource != null
        && tauntSource.CanBeHitBy(Team, false) ? tauntSource : null;

    private void Awake()
    {
        if (TryGetComponent(out PlayerController player))
            maxHealth *= player.MaxHealthScale;
        CurrentHealth = MaxHealth;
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
        maxHealthMultiplier = 1f;
        CurrentHealth = MaxHealth;
        invulnerableUntil = 0f;
        shield = 0f;
        shieldUntil = 0f;
        DamageMultiplier = 1f;
        unlimitedHealth = false;
        chargeBonusUntil = 0f;
        defendBonusUntil = 0f;
        tauntSource = null;
        tauntUntil = 0f;
    }

    internal void EnableUnlimitedHealth() => unlimitedHealth = true;

    public bool TryRevive(float healthFraction)
    {
        if (IsAlive || healthFraction <= 0f)
            return false;

        CurrentHealth = MaxHealth * Mathf.Clamp01(healthFraction);
        return true;
    }

    internal void SetAugments(AugmentManager manager)
    {
        augments = manager;
        RefreshMaxHealth();
    }

    internal void RefreshMaxHealth()
    {
        float multiplier = augments != null ? augments.MaxHealthMultiplier : 1f;
        if (maxHealthMultiplier == multiplier)
            return;

        float fraction = CurrentHealth / MaxHealth;
        maxHealthMultiplier = multiplier;
        CurrentHealth = fraction * MaxHealth;
    }

    internal void Heal(float amount)
    {
        if (IsAlive && amount > 0f)
            CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + amount);
    }

    internal void BoostCharge() => chargeBonusUntil = Time.time + 2f;
    internal void BoostDefend() => defendBonusUntil = Time.time + 2f;
    internal void Taunt(Health source, float duration)
    {
        tauntSource = source;
        tauntUntil = Time.time + duration;
    }

    internal bool TryDamage(float amount, Health source, Team attacker, bool canDamagePrison = false)
        => TryDamage(amount, source, attacker, out _, canDamagePrison);

    internal bool TryDamage(float amount, Health source, Team attacker, out float lostHealth, bool canDamagePrison = false)
    {
        if (source != null)
        {
            if (source.augments != null)
                amount *= source.augments.AttackMultiplier;
            if (Time.time < source.chargeBonusUntil)
                amount *= 2f;
        }
        return TryDamage(amount, attacker, canDamagePrison, source, out lostHealth);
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

        return team != global::Team.Prison && attacker != global::Team.Prison;
    }

    public bool TryDamage(float amount, Team attacker, bool canDamagePrison = false)
        => TryDamage(amount, attacker, canDamagePrison, null, out _);

    private bool TryDamage(float amount, Team attacker, bool canDamagePrison, Health source, out float lostHealth)
    {
        lostHealth = 0f;
        if (amount <= 0f || Time.time < invulnerableUntil || !CanBeHitBy(attacker, canDamagePrison))
            return false;

        if (attacker == global::Team.Enemies)
            amount *= 0.5f;
        amount *= Mathf.Max(0f, DamageMultiplier);
        if (unlimitedHealth)
        {
            if (amount > 0f)
                Damaged?.Invoke(this, amount);
            return true;
        }
        if (Time.time < shieldUntil && shield > 0f)
        {
            float absorbed = Mathf.Min(amount, shield);
            shield -= absorbed;
            amount -= absorbed;
        }
        lostHealth = Mathf.Min(CurrentHealth, amount);
        CurrentHealth -= lostHealth;
        if (lostHealth > 0f && source != null && source.augments != null)
            source.Heal(lostHealth * source.augments.LifeSteal);
        if (lostHealth > 0f)
            Damaged?.Invoke(this, lostHealth);
        if (!IsAlive)
            Died?.Invoke(this);

        return true;
    }
}
