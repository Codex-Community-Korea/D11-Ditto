using System.Collections.Generic;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

[RequireComponent(typeof(PlayerController), typeof(Health))]
public sealed class PlayerCombat : MonoBehaviour
{
    [SerializeField] private Material projectileMaterial;
    [FormerlySerializedAs("dashVfx")]
    [SerializeField] private GameObject spinVfx;
    [SerializeField] private GameObject skillVfx;
    [SerializeField] private GameObject ultimateVfx;
    [SerializeField, Min(0.01f)] private float effectScale = 1.5f;
    [SerializeField, Min(0f)] private float skillShake = 0.1f;
    [SerializeField, Min(0.01f)] private float attackInterval = 0.35f;
    [SerializeField, Min(0.01f)] private float attackRange = 2.4f;
    [SerializeField, Range(1f, 90f)] private float swingHalfAngle = 55f;
    [SerializeField, Min(0f)] private float attackDamage = 12f;
    [SerializeField, Min(0f)] private float healthRegenPerSecond = 1f;
    [SerializeField, Min(0.1f)] private float spinDuration = 3f;
    [SerializeField, Min(0.1f)] private float spinHitInterval = 0.3f;
    [SerializeField, Min(0f)] private float spinTurnsPerSecond = 2.2f;
    [SerializeField, Min(0f)] private float spinRadius = 3.2f;
    [SerializeField, Min(0f)] private float spinDamage = 8f;
    [SerializeField, Min(0f)] private float spinCooldown = 7f;
    [SerializeField, Min(0f)] private float skillDamage = 36f;
    [SerializeField, Min(0.1f)] private float bladeSpeed = 18f;
    [SerializeField, Min(0.1f)] private float bladeRange = 12f;
    [SerializeField, Min(0f)] private float bladeWidth = 0.55f;
    [SerializeField, ColorUsage(false, true)] private Color bladeGlow = new(3.5f, 1.45f, 0.5f);
    [SerializeField, Min(0f)] private float skillCooldown = 6f;
    [SerializeField, Min(0.1f)] private float frenzyDuration = 5f;
    [SerializeField, Min(1f)] private float frenzyAttackSpeed = 3f;
    [SerializeField, Min(0f)] private float ultimateCooldown = 20f;
    [SerializeField] private bool showHud = true;
    [SerializeField] private PartyManager party;
    [SerializeField] private CommandController commands;

    private readonly HashSet<Health> areaTargets = new();
    private PlayerController player;
    private Health health;
    private AugmentManager augments;
    private CameraFollow cameraFollow;
    private Material bladeCore;
    private float nextAttack;
    private float healthRegenElapsed;
    private float lastAttackInterval;
    private float nextSpin;
    private float nextSkill;
    private float nextUltimate;
    private float spinStartedAt;
    private float spinEndsAt;
    private float nextSpinHit;
    private float frenzyEndsAt;
    private CombatVfx activeSpinVfx;
    private CombatVfx activeFrenzyVfx;
    private bool spinning;
    private bool frenzied;

    internal CommandController Commands => commands;
    internal float EffectScale => effectScale;

    private void Awake()
    {
        player = GetComponent<PlayerController>();
        health = GetComponent<Health>();
        if (showHud)
        {
            gameObject.AddComponent<PlayerSkillBar>();
            gameObject.AddComponent<PlayerHealthBar>();
        }
        augments = GetComponent<AugmentManager>();
        if (projectileMaterial != null)
        {
            bladeCore = new Material(projectileMaterial);
            bladeCore.SetColor("_BaseColor", new Color(1f, 0.72f, 0.35f));
            bladeCore.SetColor("_EmissionColor", bladeGlow);
            bladeCore.EnableKeyword("_EMISSION");
        }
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
        if (!health.IsAlive)
        {
            healthRegenElapsed = 0f;
            EndSpin();
            EndFrenzy();
            return;
        }
        if (Time.timeScale == 0f)
            return;

        UpdateHealthRegeneration();
        float now = Time.time;
        UpdateSpin(now);
        if (frenzied && now >= frenzyEndsAt)
            EndFrenzy();
        if (commands != null && commands.BlocksCombatInput)
            return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.qKey.wasPressedThisFrame && !spinning && now >= nextSpin)
                StartSpin(now);
            if (keyboard.eKey.wasPressedThisFrame && now >= nextSkill)
                FireBlade(now);
            if (keyboard.rKey.wasPressedThisFrame && !frenzied && now >= nextUltimate)
                StartFrenzy(now);
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.isPressed && !spinning && now >= nextAttack
            && (cameraFollow == null || !cameraFollow.IsOrbiting)
            && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject())
            && (party == null || !party.IsPointerOverHud(mouse.position.ReadValue())))
        {
            float interval = attackInterval / health.AttackFrequency / (frenzied ? frenzyAttackSpeed : 1f);
            StartCoroutine(Swing(interval));
            lastAttackInterval = interval;
            nextAttack = now + interval;
        }
    }

    private void UpdateHealthRegeneration()
    {
        if (health.CurrentHealth >= health.MaxHealth)
        {
            healthRegenElapsed = 0f;
            return;
        }

        healthRegenElapsed += Time.deltaTime;
        int ticks = Mathf.FloorToInt(healthRegenElapsed);
        if (ticks <= 0)
            return;

        healthRegenElapsed -= ticks;
        health.Heal(ticks * healthRegenPerSecond);
    }

    private void StartSpin(float now)
    {
        spinning = true;
        spinStartedAt = now;
        spinEndsAt = now + spinDuration;
        nextSpin = now + spinCooldown * CooldownMultiplier;
        nextSpinHit = now;
        activeSpinVfx = CombatVfx.Play(spinVfx, Feet(), transform.rotation, transform, continuous: true, scale: effectScale);
        CombatPresentation.Play(CombatPresentation.Cue.Spin, transform.position);
        UpdateSpin(now);
    }

    private void UpdateSpin(float now)
    {
        if (!spinning)
            return;
        if (now >= spinEndsAt)
        {
            EndSpin();
            return;
        }

        player.SetSpinAngle(Mathf.Repeat((now - spinStartedAt) * spinTurnsPerSecond * 360f, 360f));
        if (now >= nextSpinHit)
        {
            float interval = spinHitInterval / health.AttackFrequency;
            player.PlaySwing(Mathf.Min(interval, spinEndsAt - now));
            DamageArea(transform.position, spinRadius, spinDamage, false, blockAtWalls: true);
            nextSpinHit = now + interval;
        }
    }

    private void FireBlade(float now)
    {
        if (augments != null && augments.HasDoubleBlade)
        {
            SpawnBlade(Quaternion.AngleAxis(-8f, Vector3.up) * transform.forward);
            SpawnBlade(Quaternion.AngleAxis(8f, Vector3.up) * transform.forward);
        }
        else
            SpawnBlade(transform.forward);

        cameraFollow?.Shake(skillShake, 0.16f);
        CombatPresentation.Play(CombatPresentation.Cue.Blade, transform.position);
        nextSkill = now + skillCooldown * CooldownMultiplier;
    }

    private void SpawnBlade(Vector3 direction)
    {
        Projectile.Spawn(health, transform.position, direction, projectileMaterial,
            skillDamage, bladeSpeed, bladeRange,
            visual: skillVfx, width: bladeWidth, pierce: true, bladeCore: bladeCore, visualPitch: 90f, visualScale: effectScale);
    }

    private void StartFrenzy(float now)
    {
        frenzied = true;
        frenzyEndsAt = now + frenzyDuration;
        nextUltimate = now + ultimateCooldown * CooldownMultiplier;
        nextAttack = Mathf.Min(nextAttack, now + attackInterval / health.AttackFrequency / frenzyAttackSpeed);
        player.SetFrenzyTint(true);
        activeFrenzyVfx = CombatVfx.Play(ultimateVfx, transform.position, transform.rotation, transform, continuous: true, scale: effectScale);
        CombatPresentation.Play(CombatPresentation.Cue.Frenzy, transform.position, 0.6f);
    }

    private void EndSpin()
    {
        if (!spinning)
            return;
        spinning = false;
        player.SetSpinAngle(0f);
        StopEffect(ref activeSpinVfx);
    }

    private void EndFrenzy()
    {
        if (!frenzied)
            return;
        frenzied = false;
        player.SetFrenzyTint(false);
        StopEffect(ref activeFrenzyVfx);
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        EndSpin();
        EndFrenzy();
    }

    private void OnDestroy()
    {
        if (bladeCore != null)
            Destroy(bladeCore);
    }

    private static void StopEffect(ref CombatVfx effect)
    {
        if (effect != null)
            effect.StopEmitting();
        effect = null;
    }

    internal float CooldownMultiplier => augments != null ? augments.CooldownMultiplier : 1f;
    internal float BorrowedDamageMultiplier => augments != null ? augments.BorrowedDamageMultiplier : 1f;
    internal (float Remaining, float Duration) SpinTimer =>
        (Mathf.Max(nextSpin, spinning ? spinEndsAt : 0f) - Time.time, Mathf.Max(spinCooldown * CooldownMultiplier, spinDuration));
    internal (float Remaining, float Duration) BladeTimer => (nextSkill - Time.time, skillCooldown * CooldownMultiplier);
    internal (float Remaining, float Duration) FrenzyTimer =>
        (Mathf.Max(nextUltimate, frenzied ? frenzyEndsAt : 0f) - Time.time, Mathf.Max(ultimateCooldown * CooldownMultiplier, frenzyDuration));
    internal (float Remaining, float Duration) AttackTimer => (nextAttack - Time.time, lastAttackInterval);

    internal void ReduceActiveCooldowns(float multiplier)
    {
        nextSpin = AugmentManager.ScaleRemainingCooldown(nextSpin, multiplier);
        nextSkill = AugmentManager.ScaleRemainingCooldown(nextSkill, multiplier);
        nextUltimate = AugmentManager.ScaleRemainingCooldown(nextUltimate, multiplier);
        player.ReduceRollCooldown(multiplier);
    }
    private Vector3 Feet() => transform.position - Vector3.up * player.GetComponent<CharacterController>().height * 0.5f;

    private IEnumerator Swing(float interval)
    {
        player.PlaySwing(interval);
        CombatPresentation.Play(CombatPresentation.Cue.Swing, transform.position, 0.27f);
        yield return new WaitForSeconds(interval * 0.28f);
        if (!health.IsAlive || spinning)
            yield break;

        Vector3 center = transform.position;
        int walls = LayerMask.GetMask("Wall");
        areaTargets.Clear();
        foreach (Collider hit in Physics.OverlapSphere(center, attackRange))
        {
            Health target = hit.GetComponentInParent<Health>();
            if (target == null || !target.CanBeHitBy(health.Team, false) || areaTargets.Contains(target))
                continue;

            Vector3 contact = hit.ClosestPoint(center);
            Vector3 direction = Vector3.ProjectOnPlane(contact - center, Vector3.up);
            float angle = Vector3.Angle(transform.forward, direction);
            if (angle > swingHalfAngle)
                continue;
            if (Physics.Linecast(center, contact, out RaycastHit wall, walls, QueryTriggerInteraction.Ignore)
                && wall.collider.GetComponentInParent<Health>() != target)
                continue;

            areaTargets.Add(target);
            target.TryDamage(attackDamage, health, health.Team);
        }
    }

    public void AttackArea(Vector3 center, float radius, float damage, bool canDamagePrison = false)
        => DamageArea(center, radius, damage, canDamagePrison, blockAtWalls: false);

    private void DamageArea(Vector3 center, float radius, float damage, bool canDamagePrison, bool blockAtWalls)
    {
        int walls = blockAtWalls ? LayerMask.GetMask("Wall") : 0;
        areaTargets.Clear();
        foreach (Collider hit in Physics.OverlapSphere(center, radius))
        {
            Health target = hit.GetComponentInParent<Health>();
            if (target == null || areaTargets.Contains(target))
                continue;
            if (walls != 0 && Physics.Linecast(center, hit.ClosestPoint(center), out RaycastHit wall, walls,
                    QueryTriggerInteraction.Ignore) && wall.collider.GetComponentInParent<Health>() != target)
                continue;
            areaTargets.Add(target);
            target.TryDamage(damage, health, health.Team, canDamagePrison);
        }
    }

}
