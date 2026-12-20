using UnityEngine;

public sealed class Projectile : MonoBehaviour
{
    private Health source;
    private float damage;
    private float speed;
    private float remainingDistance;
    private bool canDamagePrison;
    private Team team;
    private Transform boneVisual;

    public static void Spawn(Health owner, Vector3 origin, Vector3 direction, Material material,
        float damage, float speed, float range, bool canDamagePrison = false, bool bone = false)
    {
        GameObject shot = new(bone ? "Bone Projectile" : "Projectile");
        shot.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(direction));

        Projectile projectile = shot.AddComponent<Projectile>();
        if (bone)
            projectile.boneVisual = CreateBoneVisual(shot.transform, material);
        else
            CreateVisualPiece(shot.transform, Vector3.zero, Vector3.one * 0.2f, material);

        projectile.source = owner;
        projectile.team = owner.Team;
        projectile.damage = damage;
        projectile.speed = speed;
        projectile.remainingDistance = range;
        projectile.canDamagePrison = canDamagePrison;
    }

    private static Transform CreateBoneVisual(Transform parent, Material material)
    {
        Transform visual = new GameObject("Bone").transform;
        visual.SetParent(parent, false);
        MaterialPropertyBlock tint = new();
        Color ivory = new(1f, 0.91f, 0.74f);
        tint.SetColor("_BaseColor", ivory);
        tint.SetColor("_Color", ivory);

        CreateVisualPiece(visual, Vector3.zero, new Vector3(0.46f, 0.10f, 0.10f), material, tint);
        for (int end = -1; end <= 1; end += 2)
        {
            Vector3 center = Vector3.right * (0.19f * end);
            Vector3 size = Vector3.one * 0.15f;
            CreateVisualPiece(visual, center + Vector3.up * 0.052f, size, material, tint);
            CreateVisualPiece(visual, center - Vector3.up * 0.052f, size, material, tint);
        }
        return visual;
    }

    private static void CreateVisualPiece(Transform parent, Vector3 position, Vector3 scale, Material material,
        MaterialPropertyBlock tint = null)
    {
        GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        piece.transform.SetParent(parent, false);
        piece.transform.localPosition = position;
        piece.transform.localScale = scale;
        Collider visualCollider = piece.GetComponent<Collider>();
        visualCollider.enabled = false;
        Destroy(visualCollider);
        Renderer renderer = piece.GetComponent<Renderer>();
        if (material != null)
            renderer.sharedMaterial = material;
        if (tint != null)
            renderer.SetPropertyBlock(tint);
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
        if (boneVisual != null)
            boneVisual.Rotate(Vector3.forward, 900f * Time.deltaTime);
        remainingDistance -= distance;
        if (remainingDistance <= 0f)
            Destroy(gameObject);
    }
}
