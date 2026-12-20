using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerCombat), typeof(Health))]
public sealed class BorrowedSkillController : MonoBehaviour
{
    [SerializeField] private CommandController commands;
    [SerializeField] private PartyManager party;
    [SerializeField] private Camera gameplayCamera;
    [SerializeField] private LayerMask groundLayers;
    [SerializeField] private Material effectMaterial;
    [SerializeField, Min(0.01f)] private float borrowedScale = 3f;
    [SerializeField, Min(0.01f)] private float castRange = 12f;
    [SerializeField, Min(0.01f)] private float areaRadius = 4f;
    [SerializeField, Min(0f)] private float swordDamage = 40f;
    [SerializeField, Min(0f)] private float swordCooldown = 5f;
    [SerializeField, Min(0f)] private float arrowDamage = 10f;
    [SerializeField, Min(0.01f)] private float arrowDuration = 2f;
    [SerializeField, Min(1)] private int arrowTicks = 4;
    [SerializeField, Min(0f)] private float archerCooldown = 7f;
    [SerializeField, Min(0f)] private float meteorDamage = 60f;
    [SerializeField, Min(0.01f)] private float meteorWindup = 0.6f;
    [SerializeField, Min(0f)] private float meteorShake = 0.2f;
    [SerializeField, Min(0f)] private float mageCooldown = 9f;
    [SerializeField, Min(0.01f)] private float shieldDuration = 2f;
    [SerializeField, Min(0f)] private float guardianCooldown = 10f;

    private readonly Dictionary<AllyDefinition.Role, float> readyAt = new();
    private PlayerCombat combat;
    private Health playerHealth;

    public AllyController Source { get; private set; }
    private float BorrowedRadius => areaRadius * borrowedScale;
    private float BorrowedVfxScale => borrowedScale * combat.EffectScale;

    private void Awake()
    {
        combat = GetComponent<PlayerCombat>();
        playerHealth = GetComponent<Health>();
    }

    private void OnEnable()
    {
        if (commands != null)
            commands.BorrowRequested += Equip;
    }

    private void OnDisable()
    {
        if (commands != null)
            commands.BorrowRequested -= Equip;
    }

    private void Equip(AllyController ally)
    {
        if (ally != null && ally.Health.IsAlive)
            Source = ally;
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (Time.timeScale == 0f || !playerHealth.IsAlive || commands == null || commands.BlocksCombatInput
            || keyboard == null || (!keyboard.leftShiftKey.wasPressedThisFrame && !keyboard.rightShiftKey.wasPressedThisFrame)
            || Source == null || !Source.Health.IsAlive)
            return;

        AllyDefinition.Role role = Source.Role;
        if (RemainingCooldown(role) > 0f || !TryCast(role, Source.Color, out float cooldown))
            return;

        readyAt[role] = Time.time + cooldown * combat.CooldownMultiplier;
        CombatPresentation.Cue cue = role switch
        {
            AllyDefinition.Role.Sword => CombatPresentation.Cue.BorrowSword,
            AllyDefinition.Role.Archer => CombatPresentation.Cue.BorrowArcher,
            AllyDefinition.Role.Mage => CombatPresentation.Cue.BorrowMage,
            _ => CombatPresentation.Cue.BorrowGuardian
        };
        CombatPresentation.Play(cue, transform.position, 0.55f);
    }

    internal void ReduceActiveCooldowns(float multiplier)
    {
        foreach (AllyDefinition.Role role in System.Enum.GetValues(typeof(AllyDefinition.Role)))
            if (readyAt.TryGetValue(role, out float readyTime))
                readyAt[role] = AugmentManager.ScaleRemainingCooldown(readyTime, multiplier);
    }

    private bool TryCast(AllyDefinition.Role role, Color color, out float cooldown)
    {
        cooldown = 0f;
        float damageMultiplier = combat.BorrowedDamageMultiplier;
        switch (role)
        {
            case AllyDefinition.Role.Sword:
                combat.AttackArea(transform.position, BorrowedRadius, swordDamage * damageMultiplier);
                AreaIndicator.Show(PlayerGround(), BorrowedRadius, 0.25f, effectMaterial, color, 0.25f);
                CombatVfx.Play(Source.SkillVfx, PlayerGround(), transform.rotation, scale: BorrowedVfxScale);
                cooldown = swordCooldown;
                return true;
            case AllyDefinition.Role.Archer:
                if (!TryGetGroundTarget(out Vector3 arrows))
                    return false;

                StartCoroutine(ArrowRain(arrows, color, arrowDamage * damageMultiplier));
                CombatVfx.Play(Source.SkillVfx, arrows, transform.rotation, scale: BorrowedVfxScale);
                cooldown = archerCooldown;
                return true;
            case AllyDefinition.Role.Mage:
                if (!TryGetGroundTarget(out Vector3 meteor))
                    return false;

                StartCoroutine(Meteor(meteor, color, Source.SkillVfx, meteorDamage * damageMultiplier));
                cooldown = mageCooldown;
                return true;
            case AllyDefinition.Role.Guardian:
                playerHealth.GrantInvulnerability(shieldDuration);
                AreaIndicator.Show(PlayerGround(), 0.85f * BorrowedVfxScale, shieldDuration, effectMaterial, color, 0.24f, transform);
                CombatVfx.Play(Source.SkillVfx, PlayerGround(), transform.rotation, transform, scale: BorrowedVfxScale);
                cooldown = guardianCooldown;
                return true;
            default:
                return false;
        }
    }

    private Vector3 PlayerGround()
    {
        return Physics.Raycast(transform.position, Vector3.down, out RaycastHit ground, 5f, groundLayers,
            QueryTriggerInteraction.Ignore) ? ground.point : transform.position - Vector3.up;
    }

    private bool TryGetGroundTarget(out Vector3 target)
    {
        target = default;
        Mouse mouse = Mouse.current;
        if (mouse == null || gameplayCamera == null)
            return false;

        Vector2 pointer = mouse.position.ReadValue();
        if ((party != null && party.IsPointerOverHud(pointer))
            || (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
            return false;

        Ray ray = CameraFollow.AimRay(gameplayCamera, pointer);
        if (!Physics.Raycast(ray, out RaycastHit hit, gameplayCamera.farClipPlane, groundLayers,
                QueryTriggerInteraction.Ignore))
            return false;

        Vector3 offset = hit.point - transform.position;
        offset.y = 0f;
        if (offset.sqrMagnitude <= castRange * castRange)
        {
            target = hit.point;
            return true;
        }

        Vector3 clamped = transform.position + offset.normalized * castRange;
        clamped.y = Mathf.Max(transform.position.y, hit.point.y) + 2f;
        if (!Physics.Raycast(clamped, Vector3.down, out hit, 30f, groundLayers, QueryTriggerInteraction.Ignore))
            return false;

        target = hit.point;
        return true;
    }

    private IEnumerator ArrowRain(Vector3 target, Color color, float damage)
    {
        AreaIndicator.Show(target, BorrowedRadius, arrowDuration, effectMaterial, color);
        WaitForSeconds interval = new(arrowDuration / arrowTicks);
        for (int tick = 0; tick < arrowTicks; tick++)
        {
            yield return interval;
            combat.AttackArea(target, BorrowedRadius, damage);
            AreaIndicator.Show(target, BorrowedRadius * 0.8f, 0.15f, effectMaterial, color, 0.2f);
        }
    }

    private IEnumerator Meteor(Vector3 target, Color color, GameObject vfx, float damage)
    {
        AreaIndicator.Show(target, BorrowedRadius, meteorWindup, effectMaterial, color);
        yield return new WaitForSeconds(meteorWindup);
        combat.AttackArea(target, BorrowedRadius, damage);
        CombatVfx.Play(vfx, target, transform.rotation, scale: BorrowedVfxScale);
        AreaIndicator.Show(target, BorrowedRadius, 0.25f, effectMaterial, color, 0.35f);
        if (gameplayCamera != null && gameplayCamera.TryGetComponent(out CameraFollow follow))
            follow.Shake(meteorShake, 0.22f);
    }

    private float RemainingCooldown(AllyDefinition.Role role)
    {
        return readyAt.TryGetValue(role, out float readyTime) ? Mathf.Max(0f, readyTime - Time.time) : 0f;
    }

    internal (float Remaining, float Duration) SkillTimer
    {
        get
        {
            if (Source == null)
                return default;
            AllyDefinition.Role role = Source.Role;
            float cooldown = role switch
            {
                AllyDefinition.Role.Sword => swordCooldown,
                AllyDefinition.Role.Archer => archerCooldown,
                AllyDefinition.Role.Mage => mageCooldown,
                AllyDefinition.Role.Guardian => guardianCooldown,
                _ => 0f
            };
            return (RemainingCooldown(role), cooldown * combat.CooldownMultiplier);
        }
    }

}
