using UnityEngine;

public sealed class Projectile : MonoBehaviour
{
    private Health source;
    private float damage;
    private float speed;
    private float remainingDistance;
    private bool canDamagePrison;
    private Team team;

    public static void Spawn(Health owner, Vector3 origin, Vector3 direction, Material material,
        float damage, float speed, float range, bool canDamagePrison = false)
    {
        GameObject shot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        shot.name = "Projectile";
        Collider visualCollider = shot.GetComponent<Collider>();
        visualCollider.enabled = false;
        Destroy(visualCollider);
        if (material != null)
            shot.GetComponent<Renderer>().sharedMaterial = material;

        shot.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(direction));
        shot.transform.localScale = Vector3.one * 0.2f;

        Projectile projectile = shot.AddComponent<Projectile>();
        projectile.source = owner;
        projectile.team = owner.Team;
        projectile.damage = damage;
        projectile.speed = speed;
        projectile.remainingDistance = range;
        projectile.canDamagePrison = canDamagePrison;
    }

    private void Update()
    {
        float distance = Mathf.Min(remainingDistance, speed * Time.deltaTime);
        if (distance <= 0f)
            return;

        RaycastHit[] hits = Physics.RaycastAll(transform.position, transform.forward, distance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
        float closestDistance = float.PositiveInfinity;
        Health target = null;
        foreach (RaycastHit hit in hits)
        {
            if (hit.distance >= closestDistance)
                continue;

            Health candidate = hit.collider.GetComponentInParent<Health>();
            if (candidate != null)
            {
                if (candidate == source || !candidate.CanBeHitBy(team, canDamagePrison))
                    continue;
            }
            else if (hit.collider.isTrigger)
            {
                continue;
            }

            closestDistance = hit.distance;
            target = candidate;
        }

        if (closestDistance < float.PositiveInfinity)
        {
            if (target != null)
                target.TryDamage(damage, team, canDamagePrison);
            Destroy(gameObject);
            return;
        }

        transform.position += transform.forward * distance;
        remainingDistance -= distance;
        if (remainingDistance <= 0f)
            Destroy(gameObject);
    }
}
