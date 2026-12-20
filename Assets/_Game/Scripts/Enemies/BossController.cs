using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(CharacterController), typeof(Health))]
public sealed class BossController : MonoBehaviour
{
    [SerializeField, Min(0f)] private float moveSpeed = 2.1f;
    [SerializeField, Min(0.01f)] private float radius = 4f;
    [SerializeField, Min(0f)] private float recovery = 2f;
    [SerializeField, Min(0.01f)] private float slamWindup = 1f;
    [SerializeField, Min(0f)] private float slamDamage = 25f;
    [SerializeField, Min(0.01f)] private float strikeWindup = 1.2f;
    [SerializeField, Min(0f)] private float strikeDamage = 30f;
    [SerializeField, Min(0f)] private float impactShake = 0.2f;

    private readonly List<Health> affected = new();
    private CharacterController motor;
    private Health health;
    private Health player;
    private Material effectMaterial;
    private CameraFollow cameraFollow;
    private LayerMask groundLayers;
    private float verticalSpeed;
    private bool strikeAtPlayer;
    private bool windingUp;
    private float attackAt;
    private float readyAt;
    private Vector3 impactCenter;

    public void Initialize(Health playerHealth, Material material, LayerMask ground)
    {
        player = playerHealth;
        effectMaterial = material;
        groundLayers = ground;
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

        if (windingUp)
        {
            if (Time.time >= attackAt)
                Impact();
            return;
        }

        if (Time.time < readyAt)
            return;

        Health forcedTarget = health.TauntTarget;
        if (strikeAtPlayer)
        {
            WindUp((forcedTarget != null ? forcedTarget : player).transform.position, strikeWindup);
            return;
        }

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

        if (nearestDistance <= radius * radius)
        {
            WindUp(transform.position, slamWindup);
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
        AreaIndicator.Show(impactCenter, radius, duration, effectMaterial, new Color(1f, 0.24f, 0.12f));
    }

    private void Impact()
    {
        windingUp = false;
        readyAt = Time.time + recovery;
        float damage = strikeAtPlayer ? strikeDamage : slamDamage;
        strikeAtPlayer = !strikeAtPlayer;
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
            target.TryDamage(damage, health.Team);
    }

    private static Vector3 HorizontalOffset(Vector3 first, Vector3 second)
    {
        Vector3 offset = first - second;
        offset.y = 0f;
        return offset;
    }
}
