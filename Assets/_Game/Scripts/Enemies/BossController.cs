using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(CharacterController), typeof(Health))]
public sealed class BossController : MonoBehaviour
{
    [SerializeField, Min(0f)] private float moveSpeed = 2.1f;
    [SerializeField, Min(0.01f)] private float radius = 3.5f;
    [SerializeField, Min(0.01f)] private float swordReach = 5.2f;
    [SerializeField, Min(0f)] private float recovery = 2f;
    [SerializeField, Min(0.01f)] private float swordWindup = 1f;
    [SerializeField, Min(0f)] private float swordDamage = 30f;
    [SerializeField, Min(0f)] private float boneDamage = 12f;
    [SerializeField, Min(0.01f)] private float boneSpeed = 11f;
    [SerializeField, Min(0.01f)] private float boneRange = 20f;
    [SerializeField, Min(0f)] private float impactShake = 0.2f;

    private readonly List<Health> affected = new();
    private CharacterController motor;
    private Health health;
    private Health player;
    private Material effectMaterial;
    private CameraFollow cameraFollow;
    private LayerMask groundLayers;
    private float verticalSpeed;
    private bool windingUp;
    private bool swingStarted;
    private float swingEndsAt;
    private float attackAt;
    private float readyAt;
    private Vector3 impactCenter;
    private EnemyController skeleton;

    public void Initialize(Health playerHealth, Material material, LayerMask ground, EnemyController model)
    {
        player = playerHealth;
        effectMaterial = material;
        groundLayers = ground;
        skeleton = model;
        if (playerHealth.TryGetComponent(out PlayerController controller) && controller.GameplayCamera != null)
            cameraFollow = controller.GameplayCamera.GetComponent<CameraFollow>();
    }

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
    }

    private void OnDied(Health source)
    {
        gameObject.SetActive(false);
    }

    private void Update()
    {
        if (Time.deltaTime <= 0f || !health.IsAlive || player == null || !player.IsAlive)
            return;

        if (swingEndsAt > 0f && Time.time >= swingEndsAt)
        {
            swingEndsAt = 0f;
            skeleton.EndBossSlash();
        }
        if (windingUp)
        {
            if (!swingStarted && skeleton != null && attackAt - Time.time <= 0.3f)
            {
                swingStarted = true;
                swingEndsAt = Time.time + skeleton.PlayBossSlash(Mathf.Max(0.08f, attackAt - Time.time));
            }
            if (Time.time >= attackAt)
                Impact();
            return;
        }

        if (Time.time < readyAt)
            return;

        Health forcedTarget = health.TauntTarget;
        Health nearest = forcedTarget;
        float nearestDistance = forcedTarget != null
            ? HorizontalOffset(forcedTarget.transform.position, transform.position).sqrMagnitude : float.PositiveInfinity;
        if (forcedTarget == null)
        {
            foreach (Health candidate in Health.ActiveTargets)
            {
                if (!candidate.CanBeHitBy(health.Team, false))
                    continue;

                float distance = HorizontalOffset(candidate.transform.position, transform.position).sqrMagnitude;
                if (distance < nearestDistance)
                {
                    nearest = candidate;
                    nearestDistance = distance;
                }
            }
        }

        if (nearest == null)
            return;

        Vector3 direction = HorizontalOffset(nearest.transform.position, transform.position).normalized;
        if (direction.sqrMagnitude > 0f)
            transform.rotation = Quaternion.LookRotation(direction);

        if (nearestDistance <= swordReach * swordReach)
        {
            WindUp(transform.position + transform.forward * (swordReach - radius), swordWindup);
            return;
        }

        if (motor.isGrounded && verticalSpeed < 0f)
            verticalSpeed = 0f;
        verticalSpeed += Physics.gravity.y * Time.deltaTime;
        motor.Move((direction * moveSpeed + Vector3.up * verticalSpeed) * Time.deltaTime);
    }

    private void WindUp(Vector3 position, float duration)
    {
        impactCenter = Physics.Raycast(position, Vector3.down, out RaycastHit hit, 8f, groundLayers,
            QueryTriggerInteraction.Ignore) ? hit.point : position;
        attackAt = Time.time + duration;
        windingUp = true;
        swingStarted = false;
        AreaIndicator.Show(impactCenter, radius, duration, effectMaterial, new Color(1f, 0.24f, 0.12f));
    }

    private void Impact()
    {
        windingUp = false;
        readyAt = Time.time + recovery;
        FireBones();
        CombatPresentation.Play(CombatPresentation.Cue.BossSword, impactCenter, 0.65f);
        CombatPresentation.Play(CombatPresentation.Cue.BossBones, transform.position, 0.48f);
        AreaIndicator.Show(impactCenter, radius, 0.25f, effectMaterial, new Color(1f, 0.55f, 0.18f), 0.35f);
        if (cameraFollow != null)
            cameraFollow.Shake(impactShake, 0.24f);

        affected.Clear();
        foreach (Health candidate in Health.ActiveTargets)
        {
            if (candidate.CanBeHitBy(health.Team, false)
                && HorizontalOffset(candidate.transform.position, impactCenter).sqrMagnitude <= radius * radius)
                affected.Add(candidate);
        }
        foreach (Health target in affected)
            target.TryDamage(swordDamage, health, health.Team);
    }

    private void FireBones()
    {
        Vector3 origin = transform.position;
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit ground, 8f, groundLayers,
                QueryTriggerInteraction.Ignore))
            origin = ground.point + Vector3.up * 0.92f;
        else
            origin -= Vector3.up * 0.35f;

        const int count = 10;
        for (int i = 0; i < count; i++)
        {
            Vector3 direction = Quaternion.AngleAxis(i * (360f / count), Vector3.up) * transform.forward;
            Projectile.Spawn(health, origin, direction, effectMaterial, boneDamage, boneSpeed, boneRange,
                bone: true, width: 0.14f);
        }
    }

    private static Vector3 HorizontalOffset(Vector3 first, Vector3 second)
    {
        Vector3 offset = first - second;
        offset.y = 0f;
        return offset;
    }
}
