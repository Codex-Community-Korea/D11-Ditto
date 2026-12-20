using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(CharacterController), typeof(Health))]
public sealed class AllyController : MonoBehaviour
{
    private PartyManager party;
    private AllyDefinition definition;
    private CharacterController motor;
    private Health health;
    private Renderer body;
    private Material projectileMaterial;
    private MaterialPropertyBlock properties;
    private Health target;
    private int slot;
    private CharacterLocomotion locomotion;
    private CombatVfx attackVfx;
    private Transform weapon;
    private MeshFilter weaponMesh;
    private AllyWeaponAim weaponAim;
    private Health shotTarget;
    private float shotAt;
    private float shotDamage;
    private readonly List<Health> areaTargets = new();
    private const float TauntRadius = 4f;
    private const float TauntDuration = 1f;
    private const float DruidAttackRadius = 2.5f;
    private const float MageImpactRadius = 2.5f;
    private float orbitStartedAt;
    private float orbitEndsAt;
    private float nextOrbitHit;
    private float OrbitRadius => definition.orbitRadius > 0f ? definition.orbitRadius
        : definition.visualPrefab != null && definition.visualPrefab.name == "Rogue" ? 2.8f : 0f;
    private float nextSearch;
    private float attackTimeRemaining;
    private float verticalSpeed;
    private float rescueTime;
    private float speedBoostUntil;
    private float speedMultiplier = 1f;
    private bool pendingArrival;
    private bool returning;
    private int wallLayers;
    private NavMeshPath route;
    private Vector3[] waypoints = System.Array.Empty<Vector3>();
    private int nextWaypoint;
    private int routeVersion = -1;
    private float nextRouteUpdate;
    private Vector3 routeGoal;

    public Health Health => health;
    public CharacterController Motor => motor;
    public string DisplayName => definition.displayName;
    public AllyDefinition.Role Role => definition.role;
    public Color Color => definition.color;
    public GameObject SkillVfx => definition.skillVfx;
    public int RescueNumber => slot + 1;
    public SquadCommand CurrentCommand { get; private set; }
    public Vector3 CommandPosition { get; private set; }
    public float RescueProgress => rescueTime / party.RescueDuration;

    public void Initialize(PartyManager owner, AllyDefinition data, int formationSlot, Material material,
        Transform equippedWeapon = null)
    {
        party = owner;
        definition = data;
        slot = formationSlot;
        projectileMaterial = material;
        weapon = equippedWeapon;
        weaponMesh = weapon != null ? weapon.GetComponentInChildren<MeshFilter>() : null;
        if (weapon != null && (data.displayName == "Engineer" || data.displayName == "Rogue_Hooded"))
        {
            weaponAim = gameObject.AddComponent<AllyWeaponAim>();
            weaponAim.Configure(weapon, data.displayName == "Engineer");
        }
        motor = GetComponent<CharacterController>();
        wallLayers = LayerMask.GetMask("Wall");
        route = new NavMeshPath();
        health = GetComponent<Health>();
        body = GetComponent<Renderer>();
        locomotion = GetComponentInChildren<CharacterLocomotion>(true);
        properties = new MaterialPropertyBlock();
        health.Initialize(Team.Allies, data.maxHealth * 1.5f * (data.displayName == "Barbarian_Large" ? 2.25f : 1f));
        health.SetAugments(owner.PlayerHealth.GetComponent<AugmentManager>());
        ApplyAppearance();
    }

    private void OnEnable()
    {
        health.Died += Fall;
    }

    private void OnDisable()
    {
        health.Died -= Fall;
        EndOrbit();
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
        routeVersion = -1;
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
            attackTimeRemaining -= Time.deltaTime * health.AttackFrequency;

        Vector3 playerPosition = party.Player.position;
        if (!health.IsAlive)
        {
            UpdateRescue(playerPosition);
            return;
        }

        UpdateOrbit();
        if (shotTarget != null && Time.time >= shotAt)
        {
            if (shotTarget.CanBeHitBy(Team.Allies, false) && CanSee(shotTarget))
                Fire(shotTarget, shotDamage);
            shotTarget = null;
        }

        SquadCommand command = CurrentCommand;
        bool stationed = command == SquadCommand.Charge || command == SquadCommand.Defend;
        Vector3 center = stationed ? CommandPosition : playerPosition;
        float radius = command == SquadCommand.Charge ? party.ChargeRadius
            : command == SquadCommand.Defend ? party.DefendRadius : party.LeashRadius;
        float angle = (slot % 4) * 90f + (slot / 4) * 45f;
        Vector3 formation = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
        Vector3 goal = center + formation * (stationed ? 0.8f : party.FormationRadius);
        if (Physics.Linecast(center, goal, wallLayers, QueryTriggerInteraction.Ignore)
            || CharacterWallClearance.Overlaps(motor, goal, wallLayers))
            goal = center;
        UpdateDefense();

        bool atGoal = HorizontalDistanceSquared(transform.position, goal) <= 0.49f;
        if (returning && (atGoal || Time.time >= speedBoostUntil))
        {
            returning = false;
            speedBoostUntil = 0f;
        }

        if (pendingArrival && atGoal)
        {
            if (shotTarget != null || orbitEndsAt > 0f)
            {
                Move(Vector3.zero);
                return;
            }

            pendingArrival = false;
            if (OrbitRadius > 0f)
                StartOrbit();
            else if (DisplayName == "Knight")
                TauntNearby();
            else if (DisplayName == "Barbarian_Large" || DisplayName == "Druid")
            {
                Health enemy = FindTarget(transform.position, DisplayName == "Druid" ? definition.attackRange : 3f);
                if (enemy != null && CanSee(enemy))
                {
                    Face(Vector3.ProjectOnPlane(enemy.transform.position - transform.position, Vector3.up));
                    locomotion?.PlaySwing(0.5f);
                    Strike(enemy);
                }
            }
            else if (definition.ranged && (definition.aimClip != null || weaponAim != null
                || DisplayName == "Mage" || DisplayName == "Ranger"))
            {
                Health enemy = FindTarget(center, radius);
                if (enemy != null && CanSee(enemy))
                {
                    Face(Vector3.ProjectOnPlane(enemy.transform.position - transform.position, Vector3.up));
                    float duration = Mathf.Min(0.55f, definition.attackInterval / health.AttackFrequency);
                    locomotion?.PlaySwing(duration);
                    QueueShot(enemy, duration, command == SquadCommand.Charge ? 30f : 20f);
                    Move(Vector3.zero);
                    return;
                }
            }
            else
            {
                attackVfx = CombatVfx.Play(SkillVfx, transform.position - Vector3.up, transform.rotation);
                CombatPresentation.Play(CombatPresentation.Cue.AllyAttack, transform.position, 0.27f);
                StartCoroutine(AllyCommandEffects.Arrive(command, definition.role, health, projectileMaterial));
            }
        }

        float searchRadius = stationed ? radius : radius + party.FormationRadius;
        if (Time.time >= nextSearch || (target != null && !IsEnemyInRange(target, center, searchRadius)))
        {
            target = FindTarget(center, searchRadius);
            nextSearch = Time.time + 0.2f;
        }

        bool movingToOrder = returning || (pendingArrival && !atGoal);
        if (target != null && (movingToOrder || HorizontalDistanceSquared(transform.position, center)
            <= (radius + party.FormationRadius) * (radius + party.FormationRadius)))
        {
            Vector3 aim = target.transform.position - transform.position;
            aim.y = 0f;
            if (aim.sqrMagnitude <= definition.attackRange * definition.attackRange
                && CanSee(target))
            {
                bool canAttack = attackTimeRemaining <= 0f && shotTarget == null && orbitEndsAt <= 0f;
                if (!movingToOrder || canAttack)
                {
                    Face(aim);
                    if (canAttack)
                        Attack();
                    Move(Vector3.zero);
                    return;
                }
            }
            if (!movingToOrder)
                goal = target.transform.position;
        }

        if (movingToOrder && shotTarget != null)
        {
            Face(Vector3.ProjectOnPlane(shotTarget.transform.position - transform.position, Vector3.up));
            Move(Vector3.zero);
            return;
        }

        MoveToward(goal);
    }

    private void MoveToward(Vector3 goal)
    {
        Vector3 position = transform.position;
        Vector3 direct = Vector3.ProjectOnPlane(goal - position, Vector3.up);
        if (party.NavigationVersion > 0 && BlocksMovement(direct))
        {
            if (routeVersion != party.NavigationVersion || Time.time >= nextRouteUpdate
                || HorizontalDistanceSquared(routeGoal, goal) > 0.64f)
                UpdateRoute(position, goal);

            while (nextWaypoint < waypoints.Length
                && HorizontalDistanceSquared(position, waypoints[nextWaypoint]) < 0.012f)
                nextWaypoint++;

            if (nextWaypoint >= waypoints.Length)
            {
                Move(Vector3.zero);
                return;
            }
            goal = waypoints[nextWaypoint];
        }
        else
            routeVersion = -1;

        Vector3 movement = goal - position;
        movement.y = 0f;
        Face(movement);
        Move(Vector3.ClampMagnitude(movement / Mathf.Max(0.001f, Time.deltaTime * MovementSpeed), 1f));
    }

    private bool BlocksMovement(Vector3 offset)
    {
        float distance = offset.magnitude;
        if (distance <= 0.01f)
            return false;

        Vector3 center = transform.TransformPoint(motor.center);
        float radius = Mathf.Max(0.01f, motor.radius - motor.skinWidth);
        float halfSegment = Mathf.Max(0f, motor.height * 0.5f - motor.radius);
        Vector3 axis = Vector3.up * halfSegment;
        return Physics.CapsuleCast(center - axis, center + axis, radius, offset / distance,
            distance, wallLayers, QueryTriggerInteraction.Ignore);
    }

    private void UpdateRoute(Vector3 position, Vector3 goal)
    {
        routeVersion = party.NavigationVersion;
        nextRouteUpdate = Time.time + 0.24f + 0.02f * slot;
        routeGoal = goal;
        nextWaypoint = 0;
        waypoints = System.Array.Empty<Vector3>();

        float feetOffset = motor.center.y - motor.height * 0.5f;
        position.y += feetOffset;
        goal.y = position.y;
        if (!NavMesh.SamplePosition(position, out NavMeshHit start, 1.1f, NavMesh.AllAreas)
            || !NavMesh.SamplePosition(goal, out NavMeshHit destination, 1.6f, NavMesh.AllAreas))
            return;

        if (NavMesh.CalculatePath(start.position, destination.position, NavMesh.AllAreas, route))
            waypoints = route.corners;
    }

    private Health FindTarget(Vector3 center, float radius)
    {
        Health nearest = null;
        Health nearestVisible = null;
        float bestDistance = float.PositiveInfinity;
        float bestVisibleDistance = float.PositiveInfinity;
        foreach (Health candidate in Health.ActiveTargets)
        {
            if (!IsEnemyInRange(candidate, center, radius))
                continue;

            float distance = (candidate.transform.position - transform.position).sqrMagnitude;
            if (distance < bestDistance)
            {
                nearest = candidate;
                bestDistance = distance;
            }
            if (distance < bestVisibleDistance && CanSee(candidate))
            {
                nearestVisible = candidate;
                bestVisibleDistance = distance;
            }
        }
        return nearestVisible != null ? nearestVisible : nearest;
    }

    private bool IsEnemyInRange(Health candidate, Vector3 center, float radius)
        => candidate.Team == Team.Enemies && candidate.CanBeHitBy(Team.Allies, false)
            && HorizontalDistanceSquared(candidate.transform.position, center) <= radius * radius;

    private bool CanSee(Health candidate)
        => !Physics.Linecast(transform.position, candidate.transform.position, wallLayers, QueryTriggerInteraction.Ignore);

    private void Attack()
    {
        float interval = definition.attackInterval * (DisplayName switch
        {
            "Barbarian_Large" => 1.7f,
            "Rogue_Hooded" => 0.5f,
            "Ranger" => 0.65f,
            _ => 1f
        });
        float animationDuration = Mathf.Min(0.55f, interval / health.AttackFrequency);
        locomotion?.PlaySwing(animationDuration);
        if (definition.ranged && DisplayName != "Druid")
        {
            if (definition.shotOrigin == AllyDefinition.ShotOrigin.Body && weaponAim == null)
                Fire(target, AttackDamage);
            else
                QueueShot(target, animationDuration, AttackDamage);
        }
        else if (OrbitRadius > 0f)
            StartOrbit();
        else
            Strike(target);
        attackTimeRemaining = interval;
    }

    private void Strike(Health enemy)
    {
        CombatPresentation.Play(CombatPresentation.Cue.AllyAttack, transform.position, 0.22f);
        if (Role == AllyDefinition.Role.Guardian)
            attackVfx = CombatVfx.Play(SkillVfx, transform.position - Vector3.up, transform.rotation, transform);
        else
            attackVfx = CombatVfx.Play(SkillVfx, enemy.transform.position, transform.rotation);

        if (DisplayName != "Druid")
        {
            enemy.TryDamage(AttackDamage, health, Team.Allies);
            return;
        }

        Vector3 center = enemy.transform.position;
        CollectAreaTargets(center, DruidAttackRadius);
        float totalDamage = 0f;
        foreach (Health victim in areaTargets)
        {
            victim.TryDamage(AttackDamage, health, Team.Allies, out float damage);
            totalDamage += damage;
        }
        party.PlayerHealth.Heal(totalDamage);
        AreaIndicator.Show(center - Vector3.up, DruidAttackRadius, 0.3f, projectileMaterial, UnityEngine.Color.green);
    }

    private void TauntNearby()
    {
        CombatPresentation.Play(CombatPresentation.Cue.AllyAttack, transform.position, 0.3f);
        health.GrantInvulnerability(TauntDuration);
        CollectAreaTargets(transform.position, TauntRadius);
        foreach (Health enemy in areaTargets)
            enemy.Taunt(health, TauntDuration);
        Vector3 feet = transform.position - Vector3.up;
        attackVfx = CombatVfx.Play(SkillVfx, feet, transform.rotation, transform);
        AreaIndicator.Show(feet, TauntRadius, TauntDuration, projectileMaterial, Color);
    }

    private void CollectAreaTargets(Vector3 center, float radius)
    {
        areaTargets.Clear();
        foreach (Health enemy in Health.ActiveTargets)
            if (IsEnemyInRange(enemy, center, radius) && CanSee(enemy))
                areaTargets.Add(enemy);
    }

    private void QueueShot(Health enemy, float animationDuration, float damage)
    {
        shotTarget = enemy;
        shotDamage = damage;
        shotAt = Time.time + animationDuration * definition.shotRelease;
    }

    private void StartOrbit()
    {
        CombatPresentation.Play(CombatPresentation.Cue.AllyAttack, transform.position, 0.27f);
        orbitStartedAt = Time.time;
        orbitEndsAt = Time.time + definition.orbitDuration;
        nextOrbitHit = Time.time;
        attackVfx = CombatVfx.Play(SkillVfx, transform.position - Vector3.up * 0.85f, transform.rotation, transform,
            continuous: true, localParticles: true);
        UpdateOrbit();
    }

    private void UpdateOrbit()
    {
        if (orbitEndsAt <= 0f)
            return;

        float elapsed = Time.time - orbitStartedAt;
        if (attackVfx != null)
        {
            Quaternion rotation = Quaternion.Euler(0f, elapsed * 280f, 0f);
            attackVfx.transform.SetLocalPositionAndRotation(Vector3.down * 0.85f, rotation);
        }
        if (Time.time >= orbitEndsAt)
        {
            EndOrbit();
            return;
        }
        if (Time.time < nextOrbitHit)
            return;

        nextOrbitHit = Time.time + definition.orbitHitInterval / health.AttackFrequency;
        CollectAreaTargets(transform.position, OrbitRadius);
        foreach (Health enemy in areaTargets)
            enemy.TryDamage(definition.orbitDamage, health, Team.Allies);
    }

    private void EndOrbit()
    {
        if (orbitEndsAt <= 0f)
            return;
        orbitEndsAt = 0f;
        if (attackVfx != null)
            attackVfx.StopEmitting();
    }

    private void Fire(Health victim, float damage)
    {
        Vector3 targetPoint = victim.transform.position;
        Vector3 forward = Vector3.ProjectOnPlane(targetPoint - transform.position, Vector3.up).normalized;
        Vector3 origin = GetShotOrigin(forward);
        Vector3 direction = targetPoint - origin;
        if (Vector3.Dot(direction, forward) <= 0.05f)
            direction = forward;
        if (direction.sqrMagnitude <= 0.001f)
            return;

        CombatPresentation.Play(CombatPresentation.Cue.AllyAttack, origin, 0.2f);
        float range = Mathf.Max(definition.attackRange + 0.5f, direction.magnitude + 0.25f);
        int shotCount = DisplayName == "Rogue_Hooded" ? 5 : DisplayName == "Mage" ? 3 : 1;
        if (shotCount > 1)
        {
            for (int i = 0; i < shotCount; i++)
            {
                float angle = Mathf.Lerp(-22.5f, 22.5f, i / (float)(shotCount - 1));
                Vector3 shotDirection = Quaternion.AngleAxis(angle, Vector3.up) * direction;
                SpawnShot(origin, shotDirection, damage, range);
            }
            return;
        }

        attackVfx = SpawnShot(origin, direction, damage, range);
    }

    private CombatVfx SpawnShot(Vector3 origin, Vector3 direction, float damage, float range)
    {
        return Projectile.Spawn(health, origin, direction, projectileMaterial, damage,
            18f, range, visual: SkillVfx, pierce: DisplayName == "Ranger", flightModel: definition.projectileModel,
            followFlightVisual: definition.shotOrigin != AllyDefinition.ShotOrigin.Body || weaponAim != null,
            keepVfxAfterFlight: definition.shotOrigin != AllyDefinition.ShotOrigin.Bow,
            impactRadius: DisplayName == "Mage" ? MageImpactRadius : 0f);
    }

    private Vector3 GetShotOrigin(Vector3 forward)
    {
        if (weaponAim != null && weaponAim.HasPose)
            return weaponAim.Muzzle;
        if (weaponAim != null && weapon != null)
            return weapon.position + forward * 0.3f;
        if (weapon == null || definition.shotOrigin == AllyDefinition.ShotOrigin.Body)
            return transform.position;
        if (definition.shotOrigin == AllyDefinition.ShotOrigin.Bow || weaponMesh == null || weaponMesh.sharedMesh == null)
            return weapon.position + forward * 0.18f;

        Bounds bounds = weaponMesh.sharedMesh.bounds;
        Vector3 size = bounds.size;
        Vector3 axis = size.x > size.y && size.x > size.z ? Vector3.right
            : size.y > size.z ? Vector3.up : Vector3.forward;
        Transform meshTransform = weaponMesh.transform;
        Vector3 tipDirection = definition.shotOrigin == AllyDefinition.ShotOrigin.StaffTip ? Vector3.up : forward;
        float end = Vector3.Dot(meshTransform.TransformDirection(axis), tipDirection) >= 0f ? 1f : -1f;
        Vector3 localTip = bounds.center + Vector3.Scale(bounds.extents, axis) * end;
        return meshTransform.TransformPoint(localTip) + forward * 0.06f;
    }

    private float AttackDamage => definition.damage * (DisplayName switch
    {
        "Barbarian_Large" => 2.6f,
        "Druid" => 0.3f,
        "Engineer" => 2.8f,
        "Rogue_Hooded" => 0.5f,
        _ => 1f
    });

    private float MovementSpeed => definition.moveSpeed * (Time.time < speedBoostUntil ? speedMultiplier : 1f);

    private void Move(Vector3 direction)
    {
        if (locomotion != null && definition.aimClip != null)
            locomotion.IsAiming = direction.sqrMagnitude < 0.05f || shotTarget != null;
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
        EndOrbit();
        if (weaponAim != null)
            weaponAim.HoldForward = false;
        target = null;
        shotTarget = null;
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
        if (weaponAim != null)
            weaponAim.HoldForward = true;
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
