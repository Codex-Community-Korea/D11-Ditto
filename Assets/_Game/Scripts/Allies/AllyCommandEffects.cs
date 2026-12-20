using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public static class AllyCommandEffects
{
    public static IEnumerator Arrive(SquadCommand command, AllyDefinition.Role role, Health source, Material material)
    {
        Vector3 center = source.transform.position;
        List<Health> targets = new();
        if (command == SquadCommand.Charge)
        {
            switch (role)
            {
                case AllyDefinition.Role.Sword:
                    Strike(targets, source, center, 3f, 25f);
                    ShowArea(center, 3f, 0.3f, material, new Color(1f, 0.58f, 0.27f));
                    break;
                case AllyDefinition.Role.Archer:
                    CollectEnemies(targets, source, center, 7f);
                    targets.Sort((a, b) => (a.transform.position - center).sqrMagnitude
                        .CompareTo((b.transform.position - center).sqrMagnitude));
                    if (targets.Count > 0)
                    {
                        Health target = targets[0];
                        for (int shot = 0; shot < 3 && source.IsAlive && target.IsAlive; shot++)
                        {
                            Vector3 direction = target.transform.position - source.transform.position;
                            if (direction.sqrMagnitude > 0.001f)
                                Projectile.Spawn(source, source.transform.position, direction, material, 10f, 22f, 10f);
                            if (shot < 2)
                                yield return new WaitForSeconds(0.1f);
                        }
                    }
                    break;
                case AllyDefinition.Role.Mage:
                    Strike(targets, source, center, 3f, 30f);
                    ShowArea(center, 3f, 0.4f, material, new Color(0.8f, 0.48f, 1f));
                    break;
                case AllyDefinition.Role.Guardian:
                    Strike(targets, source, center, 3f, 18f, true);
                    ShowArea(center, 3f, 0.35f, material, new Color(1f, 0.8f, 0.3f));
                    break;
            }
        }
        else
        {
            switch (role)
            {
                case AllyDefinition.Role.Sword:
                    Strike(targets, source, center, 2.5f, 20f);
                    ShowArea(center, 2.5f, 0.3f, material, new Color(0.25f, 0.85f, 1f));
                    break;
                case AllyDefinition.Role.Archer:
                    Strike(targets, source, center, 6f, 20f);
                    ShowArea(center, 6f, 0.35f, material, new Color(0.4f, 1f, 0.63f));
                    break;
                case AllyDefinition.Role.Mage:
                    ShowArea(center, 5f, 3f, material, new Color(0.8f, 0.48f, 1f));
                    for (int tick = 0; tick < 3; tick++)
                    {
                        yield return new WaitForSeconds(1f);
                        Strike(targets, source, center, 5f, 8f);
                    }
                    break;
                case AllyDefinition.Role.Guardian:
                    ShowArea(center, 5f, 0.6f, material, new Color(1f, 0.8f, 0.3f));
                    foreach (Health candidate in Health.ActiveTargets)
                    {
                        if (candidate.Team == source.Team && Within(candidate, center, 5f))
                            candidate.GrantShield(20f, 4f);
                    }
                    break;
            }
        }
    }

    private static void ShowArea(Vector3 center, float radius, float duration, Material material, Color color)
    {
        if (material == null)
            return;

        if (Physics.Raycast(center, Vector3.down, out RaycastHit hit, 3f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            center.y = hit.point.y;

        GameObject effect = new("Ally Command Effect");
        effect.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        LineRenderer ring = effect.AddComponent<LineRenderer>();
        ring.sharedMaterial = material;
        ring.loop = true;
        ring.alignment = LineAlignment.TransformZ;
        ring.widthMultiplier = 0.12f;
        ring.positionCount = 40;
        MaterialPropertyBlock properties = new();
        properties.SetColor("_BaseColor", color);
        ring.SetPropertyBlock(properties);
        for (int index = 0; index < ring.positionCount; index++)
        {
            float angle = index * Mathf.PI * 2f / ring.positionCount;
            ring.SetPosition(index, center + new Vector3(Mathf.Cos(angle) * radius, 0.065f, Mathf.Sin(angle) * radius));
        }
        Object.Destroy(effect, duration);
    }

    private static void Strike(List<Health> targets, Health source, Vector3 center, float radius,
        float damage, bool knockback = false)
    {
        CollectEnemies(targets, source, center, radius);
        foreach (Health target in targets)
        {
            if (target.TryDamage(damage, source.Team) && knockback && target.IsAlive
                && target.TryGetComponent(out CharacterController motor) && motor.enabled)
            {
                Vector3 direction = target.transform.position - center;
                direction.y = 0f;
                motor.Move(direction.normalized * 1.25f);
            }
        }
    }

    private static void CollectEnemies(List<Health> targets, Health source, Vector3 center, float radius)
    {
        targets.Clear();
        foreach (Health candidate in Health.ActiveTargets)
        {
            if (candidate.CanBeHitBy(source.Team, false) && Within(candidate, center, radius))
                targets.Add(candidate);
        }
    }

    private static bool Within(Health candidate, Vector3 center, float radius)
    {
        Vector3 offset = candidate.transform.position - center;
        offset.y = 0f;
        return offset.sqrMagnitude <= radius * radius;
    }
}
