using UnityEngine;

[RequireComponent(typeof(CharacterController), typeof(Health))]
public sealed class AllyController : MonoBehaviour
{
    private PartyManager party;
    private AllyDefinition definition;
    private CharacterController motor;
    private Health health;
    private AugmentManager augments;
    private Renderer body;
    private Material projectileMaterial;
    private MaterialPropertyBlock properties;
    private Health target;
    private int slot;
    private float nextSearch;
    private float attackTimeRemaining;
    private float verticalSpeed;
    private float rescueTime;
    private float speedBoostUntil;
    private float speedMultiplier = 1f;
    private bool pendingArrival;
    private bool returning;

    public Health Health => health;
    public CharacterController Motor => motor;
    public string DisplayName => definition.displayName;
    public AllyDefinition.Role Role => definition.role;
    public Color Color => definition.color;
    public int RescueNumber => slot + 1;
    public SquadCommand CurrentCommand { get; private set; }
    public Vector3 CommandPosition { get; private set; }
    public float RescueProgress => rescueTime / party.RescueDuration;

    public void Initialize(PartyManager owner, AllyDefinition data, int formationSlot, Material material)
    {
        party = owner;
        definition = data;
        slot = formationSlot;
        projectileMaterial = material;
        motor = GetComponent<CharacterController>();
        health = GetComponent<Health>();
        augments = owner.PlayerHealth.GetComponent<AugmentManager>();
        body = GetComponent<Renderer>();
        properties = new MaterialPropertyBlock();
        health.Initialize(Team.Allies, data.maxHealth);
        ApplyAppearance();
    }

    private void OnEnable()
    {
        health.Died += Fall;
    }

    private void OnDisable()
    {
        health.Died -= Fall;
    }

    public void ApplyAppearance()
    {
        Color baseColor = health.IsAlive ? definition.color : UnityEngine.Color.gray * 0.45f;
        properties.SetColor("_BaseColor", baseColor);
        body.SetPropertyBlock(properties);
    }

    public void ApplyCommand(SquadCommand command, Vector3 position)
    {
        CurrentCommand = command == SquadCommand.Return ? SquadCommand.Follow : command;
        CommandPosition = position;
        target = null;
        nextSearch = 0f;
        speedMultiplier = command == SquadCommand.Charge ? 1.6f : command == SquadCommand.Return ? 1.7f : 1f;
        speedBoostUntil = Time.time + 2f;
        returning = command == SquadCommand.Return;
        pendingArrival = health.IsAlive && (command == SquadCommand.Charge || command == SquadCommand.Defend);
        UpdateDefense();
    }

    private void Update()
    {
        if (Time.deltaTime <= 0f)
            return;

        if (attackTimeRemaining > 0f)
            attackTimeRemaining -= Time.deltaTime * (augments != null ? augments.AllyAttackFrequency : 1f);

        Vector3 playerPosition = party.Player.position;
        if (!health.IsAlive)
        {
            UpdateRescue(playerPosition);
            return;
        }

        SquadCommand command = CurrentCommand;
        bool stationed = command == SquadCommand.Charge || command == SquadCommand.Defend;
        Vector3 center = stationed ? CommandPosition : playerPosition;
        float radius = command == SquadCommand.Charge ? party.ChargeRadius
            : command == SquadCommand.Defend ? party.DefendRadius : party.LeashRadius;
        float angle = (slot % 4) * 90f + (slot / 4) * 45f;
        Vector3 formation = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
        Vector3 goal = center + formation * (stationed ? 0.8f : party.FormationRadius);
        UpdateDefense();

        if (returning)
        {
            if (Time.time < speedBoostUntil && HorizontalDistanceSquared(transform.position, goal) > 0.49f)
            {
                MoveToward(goal);
                return;
            }
            returning = false;
            speedBoostUntil = 0f;
        }

        if (pendingArrival)
        {
            if (HorizontalDistanceSquared(transform.position, goal) > 0.49f)
            {
                MoveToward(goal);
                return;
            }

            pendingArrival = false;
            StartCoroutine(AllyCommandEffects.Arrive(command, definition.role, health, projectileMaterial));
        }

        if (Time.time >= nextSearch)
        {
            target = FindTarget(center, radius);
            nextSearch = Time.time + 0.2f;
        }

        if (target != null && target.CanBeHitBy(Team.Allies, false)
            && HorizontalDistanceSquared(target.transform.position, center) <= radius * radius
            && HorizontalDistanceSquared(transform.position, center) <= radius * radius)
        {
            Vector3 aim = target.transform.position - transform.position;
            aim.y = 0f;
            if (aim.sqrMagnitude <= definition.attackRange * definition.attackRange)
            {
                Face(aim);
                if (attackTimeRemaining <= 0f)
                    Attack(aim);
                Move(Vector3.zero);
                return;
            }
            goal = target.transform.position;
        }

        MoveToward(goal);
    }

    private void MoveToward(Vector3 goal)
    {
        Vector3 movement = goal - transform.position;
        movement.y = 0f;
        if (movement.sqrMagnitude < 0.04f)
            movement = Vector3.zero;
        Face(movement);
        Move(Vector3.ClampMagnitude(movement / Mathf.Max(0.001f, Time.deltaTime * MovementSpeed), 1f));
    }

    private Health FindTarget(Vector3 center, float radius)
    {
        Health nearest = null;
        float bestDistance = float.PositiveInfinity;
        foreach (Health candidate in Health.ActiveTargets)
        {
            if (!candidate.CanBeHitBy(Team.Allies, false)
                || HorizontalDistanceSquared(candidate.transform.position, center) > radius * radius)
                continue;

            float distance = (candidate.transform.position - transform.position).sqrMagnitude;
            if (distance < bestDistance)
            {
                nearest = candidate;
                bestDistance = distance;
            }
        }
        return nearest;
    }

    private void Attack(Vector3 aim)
    {
        float damage = definition.damage * (augments != null ? augments.AllyDamageMultiplier : 1f);
        if (definition.ranged)
        {
            if (aim.sqrMagnitude > 0.001f)
                Projectile.Spawn(health, transform.position, aim, projectileMaterial,
                    damage, 18f, definition.attackRange);
        }
        else
        {
            target.TryDamage(damage, Team.Allies);
        }
        attackTimeRemaining = definition.attackInterval;
    }

    private float MovementSpeed => definition.moveSpeed * (Time.time < speedBoostUntil ? speedMultiplier : 1f);

    private void Move(Vector3 direction)
    {
        if (motor.isGrounded && verticalSpeed < 0f)
            verticalSpeed = 0f;

        verticalSpeed += Physics.gravity.y * Time.deltaTime;
        motor.Move((direction * MovementSpeed + Vector3.up * verticalSpeed) * Time.deltaTime);
    }

    private void Face(Vector3 direction)
    {
        if (direction.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(direction);
    }

    private void Fall(Health source)
    {
        target = null;
        pendingArrival = false;
        returning = false;
        health.DamageMultiplier = 1f;
        rescueTime = 0f;
        verticalSpeed = 0f;
        motor.enabled = false;
        ApplyAppearance();
        party.RefreshSelection();
    }

    private void UpdateRescue(Vector3 playerPosition)
    {
        if (!party.PlayerHealth.IsAlive
            || (playerPosition - transform.position).sqrMagnitude > party.RescueRadius * party.RescueRadius)
        {
            rescueTime = 0f;
            return;
        }

        rescueTime += Time.deltaTime;
        if (rescueTime < party.RescueDuration || !health.TryRevive(0.4f))
            return;

        rescueTime = 0f;
        motor.enabled = true;
        party.IgnorePartyCollisions(this);
        ApplyAppearance();
        party.RefreshSelection();
    }

    private void UpdateDefense()
    {
        bool defending = health.IsAlive && CurrentCommand == SquadCommand.Defend
            && HorizontalDistanceSquared(transform.position, CommandPosition) <= party.DefendRadius * party.DefendRadius;
        health.DamageMultiplier = defending ? party.DefendDamageMultiplier : 1f;
    }

    private static float HorizontalDistanceSquared(Vector3 first, Vector3 second)
    {
        Vector3 difference = first - second;
        difference.y = 0f;
        return difference.sqrMagnitude;
    }
}
