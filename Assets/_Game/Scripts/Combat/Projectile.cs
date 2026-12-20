using System.Collections.Generic;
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
    private CombatVfx flightVfx;
    private bool keepVfxAfterFlight;
    private float width;
    private float impactRadius;
    private Material impactMaterial;
    private HashSet<Health> pierced;

    public static CombatVfx Spawn(Health owner, Vector3 origin, Vector3 direction, Material material,
        float damage, float speed, float range, bool canDamagePrison = false, bool bone = false,
        GameObject visual = null, float width = 0f, bool pierce = false,
        GameObject flightModel = null, bool followFlightVisual = false, bool keepVfxAfterFlight = true,
        Material bladeCore = null, float visualPitch = 0f, float impactRadius = 0f, float visualScale = 1f)
    {
        GameObject shot = new(bone ? "Bone Projectile" : "Projectile");
        shot.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(direction));

        Projectile projectile = shot.AddComponent<Projectile>();
        if (bone)
            projectile.boneVisual = CreateBoneVisual(shot.transform, material);
        else
        {
            if (visual != null)
                projectile.flightVfx = CombatVfx.Play(visual, origin,
                    shot.transform.rotation * Quaternion.AngleAxis(visualPitch, Vector3.right), shot.transform,
                    localParticles: followFlightVisual || visualPitch != 0f, scale: visualScale);
            if (flightModel != null)
                AddFlightModel(shot.transform, flightModel);
            else if (bladeCore != null)
                AddBladeCore(shot, bladeCore, width, visualScale);
            else if (visual == null || followFlightVisual)
                CreateVisualPiece(shot.transform, Vector3.zero, pierce ? new Vector3(1.1f, 0.15f, 0.3f)
                    : Vector3.one * (0.2f * visualScale), material);
        }

        projectile.source = owner;
        projectile.team = owner.Team;
        projectile.damage = damage;
        projectile.speed = speed;
        projectile.remainingDistance = range;
        projectile.canDamagePrison = canDamagePrison;
        projectile.width = width;
        projectile.impactRadius = impactRadius;
        projectile.impactMaterial = material;
        projectile.keepVfxAfterFlight = keepVfxAfterFlight;
        if (pierce)
            projectile.pierced = new HashSet<Health>();
        return projectile.flightVfx;
    }

    private static void AddBladeCore(GameObject shot, Material material, float radius, float scale)
    {
        var line = shot.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = false;
        line.generateLightingData = true;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.02f), new Keyframe(0.5f, 0.2f),
            new Keyframe(1f, 0.02f));
        line.widthMultiplier = scale;
        line.positionCount = 11;
        for (int i = 0; i < line.positionCount; i++)
        {
            float side = i * 0.2f - 1f;
            float arc = 1f - side * side;
            line.SetPosition(i, new Vector3(side * Mathf.Max(0.65f, radius), 0.08f + side * 0.2f, arc * 0.34f) * scale);
        }
    }

    private static void AddFlightModel(Transform parent, GameObject prefab)
    {
        GameObject model = Instantiate(prefab, parent, false);
        model.transform.localPosition = Vector3.zero;
        if (model.TryGetComponent(out MeshFilter mesh) && mesh.sharedMesh != null)
        {
            Vector3 size = mesh.sharedMesh.bounds.size;
            Vector3 longAxis = size.x > size.y && size.x > size.z ? Vector3.right
                : size.y > size.z ? Vector3.up : Vector3.forward;
            model.transform.localRotation = Quaternion.FromToRotation(longAxis, Vector3.forward);
        }
        foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;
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

        RaycastHit[] hits = width > 0f
            ? Physics.SphereCastAll(transform.position, width, transform.forward, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide)
            : Physics.RaycastAll(transform.position, transform.forward, distance,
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
                if (candidate == source || (candidate.Team != Team.Prison && !candidate.CanBeHitBy(team, canDamagePrison)))
                    continue;
                if (pierced != null && candidate.Team == Team.Enemies)
                    continue;
            }
            else if (hit.collider.isTrigger)
            {
                continue;
            }

            closestDistance = hit.distance;
            target = candidate;
        }

        if (pierced != null)
        {
            foreach (RaycastHit hit in hits)
            {
                if (hit.distance >= closestDistance)
                    continue;
                Health enemy = hit.collider.GetComponentInParent<Health>();
                if (enemy != null && enemy.Team == Team.Enemies && enemy != source
                    && enemy.CanBeHitBy(team, canDamagePrison) && pierced.Add(enemy))
                    enemy.TryDamage(damage, source, team);
            }
        }

        if (closestDistance < float.PositiveInfinity)
        {
            transform.position += transform.forward * closestDistance;
            if (impactRadius > 0f)
                Explode(transform.position - transform.forward * 0.03f, target);
            else if (target != null)
                target.TryDamage(damage, source, team, canDamagePrison);
            FinishFlight();
            return;
        }

        transform.position += transform.forward * distance;
        if (boneVisual != null)
            boneVisual.Rotate(Vector3.forward, 900f * Time.deltaTime);
        remainingDistance -= distance;
        if (remainingDistance <= 0f)
        {
            if (impactRadius > 0f)
                Explode(transform.position, null);
            FinishFlight();
        }
    }

    private void Explode(Vector3 center, Health directTarget)
    {
        var targets = new List<Health>();
        int walls = LayerMask.GetMask("Wall");
        foreach (Health candidate in Health.ActiveTargets)
        {
            if (!candidate.CanBeHitBy(team, false))
                continue;

            Vector3 offset = candidate.transform.position - center;
            offset.y = 0f;
            if (candidate == directTarget || (offset.sqrMagnitude <= impactRadius * impactRadius
                && !Physics.Linecast(center, candidate.transform.position, walls, QueryTriggerInteraction.Ignore)))
                targets.Add(candidate);
        }
        foreach (Health candidate in targets)
            candidate.TryDamage(damage, source, team);

        if (Physics.Raycast(center + Vector3.up, Vector3.down, out RaycastHit floor, 5f,
                LayerMask.GetMask("Ground"), QueryTriggerInteraction.Ignore))
            center.y = floor.point.y;
        AreaIndicator.Show(center, impactRadius, 0.25f, impactMaterial, new Color(0.8f, 0.48f, 1f));
    }

    private void FinishFlight()
    {
        if (keepVfxAfterFlight && flightVfx != null)
            flightVfx.transform.SetParent(null, true);
        gameObject.SetActive(false);
        Destroy(gameObject);
    }
}
