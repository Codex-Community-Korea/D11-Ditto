using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(CharacterController), typeof(Health))]
public sealed class EnemyController : MonoBehaviour
{
    private enum AttackType { Melee, Ranged, Slam }

    [SerializeField] private AttackType attackType;
    [SerializeField, Min(0f)] private float moveSpeed = 3.5f;
    [SerializeField, Min(0f)] private float attackDamage = 8f;
    [SerializeField, Min(0.01f)] private float attackInterval = 1f;
    [SerializeField, Min(0.01f)] private float attackRange = 1.5f;
    [SerializeField, Min(0f)] private float retreatDistance = 6f;
    [SerializeField, Min(0.01f)] private float projectileSpeed = 15f;
    [SerializeField, Min(0.01f)] private float slamWindup = 0.7f;
    [SerializeField] private Material effectMaterial;
    [SerializeField] private Color warningColor = new(1f, 0.18f, 0.08f);
    [SerializeField] private GameObject skeletonPrefab;
    [SerializeField] private Renderer[] placeholderRenderers;
    [SerializeField] private Vector3 skeletonOffset;
    [SerializeField, Min(0.01f)] private float skeletonScale = 1f;
    [SerializeField] private Color rangedTint = new(1f, 0.22f, 0.22f);
    [SerializeField] private AnimationClip walkClip;
    [SerializeField] private AnimationClip attackClip;
    [SerializeField, Range(0f, 1f)] private float throwRelease = 0.5f;

    private readonly List<Health> slamTargets = new();
    private CharacterController motor;
    private Health health;
    private LineRenderer warning;
    private float verticalSpeed;
    private float nextAttack;
    private float slamAt;
    private float clearWarningAt;
    private Animator skeletonAnimator;
    private AnimatorOverrideController skeletonAnimations;
    private string idleClipName;
    private AnimationClip currentClip;
    private Transform throwHand;
    private Health throwTarget;
    private float throwAt;
    private float animationEndsAt;
    private Health currentTarget;
    private float nextTargetSearch;
    private static GameObject defaultSkeletonPrefab;
    private static readonly int SkeletonState = Animator.StringToHash("Base Layer.anim");

    private void Awake()
    {
        motor = GetComponent<CharacterController>();
        health = GetComponent<Health>();
#if UNITY_EDITOR
        AssignSkeletonDefaults();
#endif
        if (skeletonPrefab == null)
        {
            if (defaultSkeletonPrefab == null)
                defaultSkeletonPrefab = Resources.Load<GameObject>("EnemySkeleton");
            skeletonPrefab = defaultSkeletonPrefab;
        }
        if (skeletonPrefab != null)
        {
            CreateSkeleton();
            MovementAudio.Attach(gameObject, DungeonAudio.SkeletonRattle, playerFootsteps: false);
        }
    }

#if UNITY_EDITOR
    [ContextMenu("Assign Sazen Skeleton")]
    private void SaveSkeletonDefaults()
    {
        UnityEditor.Undo.RecordObject(this, "Assign Sazen Skeleton");
        AssignSkeletonDefaults();
        UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(this);
    }

    private void AssignSkeletonDefaults()
    {
        if (skeletonPrefab == null)
            skeletonPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/SazenGames/Skeleton/Prefabs/Skeleton_110.prefab");
        if (walkClip == null)
            walkClip = LoadSkeletonClip("walk_forward");
        if (attackClip == null)
            attackClip = LoadSkeletonClip(attackType == AttackType.Ranged ? "throw_projectiles" : "slash01");
    }

    private static AnimationClip LoadSkeletonClip(string assetName)
    {
        foreach (Object asset in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(
            $"Assets/SazenGames/Skeleton/Art/Animations/Skeleton_{assetName}.fbx"))
        {
            if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                return clip;
        }
        return null;
    }
#endif

    private void CreateSkeleton()
    {
        GameObject model = Instantiate(skeletonPrefab, transform, false);
        model.transform.localPosition = motor.center - Vector3.up * (motor.height * 0.5f) + skeletonOffset;
        model.transform.localScale *= skeletonScale;
        if (TryGetComponent(out MeshRenderer cylinder))
            cylinder.enabled = false;
        if (placeholderRenderers != null)
        {
            foreach (Renderer placeholder in placeholderRenderers)
                if (placeholder != null)
                    placeholder.enabled = false;
        }

        skeletonAnimator = model.GetComponentInChildren<Animator>();
        if (skeletonAnimator != null && skeletonAnimator.runtimeAnimatorController != null
            && skeletonAnimator.runtimeAnimatorController.animationClips.Length > 0)
        {
            skeletonAnimator.applyRootMotion = false;
            RuntimeAnimatorController controller = skeletonAnimator.runtimeAnimatorController;
            skeletonAnimations = new AnimatorOverrideController(controller);
            idleClipName = controller.animationClips[0].name;
            skeletonAnimator.runtimeAnimatorController = skeletonAnimations;
        }

        if (attackType != AttackType.Ranged)
            return;

        foreach (Transform part in model.GetComponentsInChildren<Transform>(true))
        {
            if (part.name == "Falchion_01")
                part.gameObject.SetActive(false);
            else if (part.name == "hand.r")
                throwHand = part;
        }

        MaterialPropertyBlock tint = new();
        foreach (SkinnedMeshRenderer body in model.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            body.GetPropertyBlock(tint);
            tint.SetColor("_BaseColor", rangedTint);
            tint.SetColor("_Color", rangedTint);
            body.SetPropertyBlock(tint);
        }
    }

    private void PlaySkeletonClip(AnimationClip clip)
    {
        if (skeletonAnimations == null || currentClip == clip)
            return;

        currentClip = clip;
        skeletonAnimations[idleClipName] = clip;
        skeletonAnimator.Play(SkeletonState, 0, 0f);
    }

    internal void EnlargeBossModel(float scale) => skeletonScale *= scale;

    internal float PlayBossSlash(float timeToImpact)
    {
        AnimationClip clip = CombatPresentation.BossSlash;
        if (skeletonAnimations == null || clip == null)
            return 0f;

        float speed = Mathf.Max(0.1f, clip.length * 0.43f / timeToImpact);
        currentClip = null;
        skeletonAnimator.speed = speed;
        PlaySkeletonClip(clip);
        return clip.length / speed;
    }

    internal void EndBossSlash()
    {
        if (skeletonAnimator != null)
            skeletonAnimator.speed = 1f;
        PlaySkeletonClip(null);
    }

    private void OnDestroy()
    {
        if (skeletonAnimations != null)
            Destroy(skeletonAnimations);
    }

    private void OnEnable()
    {
        health.Died += OnDied;
    }

    private void OnDisable()
    {
        health.Died -= OnDied;
        slamAt = 0f;
        clearWarningAt = 0f;
        throwTarget = null;
        currentTarget = null;
        nextTargetSearch = 0f;
        animationEndsAt = 0f;
        PlaySkeletonClip(null);
        if (warning != null)
            warning.enabled = false;
    }

    private void OnDied(Health defeated)
    {
        gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!health.IsAlive || Time.deltaTime <= 0f)
            return;

        if (clearWarningAt > 0f && Time.time >= clearWarningAt)
        {
            warning.enabled = false;
            clearWarningAt = 0f;
        }

        if (slamAt > 0f)
        {
            if (Time.time >= slamAt)
                FinishSlam();
            return;
        }

        if (throwTarget != null && Time.time >= throwAt)
        {
            FireBone(health.TauntTarget ?? throwTarget);
            throwTarget = null;
        }

        if (Time.time >= nextTargetSearch || (currentTarget != null && !currentTarget.CanBeHitBy(health.Team, false)))
        {
            currentTarget = FindTarget();
            nextTargetSearch = Time.time + Random.Range(0.16f, 0.24f);
        }
        Health target = health.TauntTarget ?? currentTarget;
        if (target == null)
        {
            Move(Vector3.zero);
            return;
        }

        Vector3 offset = target.transform.position - transform.position;
        offset.y = 0f;
        float distance = offset.magnitude;
        Vector3 direction = offset.normalized;
        if (distance > 0.001f)
            transform.rotation = Quaternion.LookRotation(direction);

        if (Time.time < animationEndsAt && attackType == AttackType.Ranged)
            Move(Vector3.zero);
        else if (distance > attackRange)
            Move(direction);
        else if (attackType == AttackType.Ranged && distance < retreatDistance)
            Move(-direction);
        else
            Move(Vector3.zero);

        if (distance <= attackRange && Time.time >= nextAttack && Time.time >= animationEndsAt)
            Attack(target);
    }

    private Health FindTarget()
    {
        Health nearest = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (Health candidate in Health.ActiveTargets)
        {
            if (!candidate.CanBeHitBy(health.Team, false))
                continue;

            float distance = (candidate.transform.position - transform.position).sqrMagnitude;
            if (distance < nearestDistance)
            {
                nearest = candidate;
                nearestDistance = distance;
            }
        }
        return nearest;
    }

    private void Move(Vector3 direction)
    {
        if (Time.time >= animationEndsAt)
            PlaySkeletonClip(direction.sqrMagnitude > 0f ? walkClip : null);

        if (motor.isGrounded && verticalSpeed < 0f)
            verticalSpeed = 0f;

        verticalSpeed += Physics.gravity.y * Time.deltaTime;
        motor.Move((direction * moveSpeed + Vector3.up * verticalSpeed) * Time.deltaTime);
    }

    private void Attack(Health target)
    {
        nextAttack = Time.time + attackInterval;
        if (skeletonAnimations != null && attackClip != null && attackType != AttackType.Slam)
        {
            PlaySkeletonClip(attackClip);
            animationEndsAt = Time.time + attackClip.length;
        }

        switch (attackType)
        {
            case AttackType.Melee:
                target.TryDamage(attackDamage, health.Team);
                break;
            case AttackType.Ranged:
                if (Time.time < animationEndsAt && throwRelease > 0f)
                {
                    throwAt = Time.time + attackClip.length * throwRelease;
                    throwTarget = target;
                }
                else
                    FireBone(target);
                break;
            case AttackType.Slam:
                slamAt = Time.time + slamWindup;
                ShowSlamWarning();
                break;
        }
    }

    private void FireBone(Health target)
    {
        if (!target.CanBeHitBy(health.Team, false))
            return;

        Vector3 origin = throwHand != null ? throwHand.position : transform.TransformPoint(motor.center);
        Vector3 aim = target.TryGetComponent(out CharacterController targetMotor)
            ? target.transform.TransformPoint(targetMotor.center)
            : target.transform.position;
        Vector3 direction = aim - origin;
        if (direction.sqrMagnitude > 0.0001f)
        {
            Projectile.Spawn(health, origin, direction, effectMaterial,
                attackDamage, projectileSpeed, attackRange, bone: true);
            CombatPresentation.Play(CombatPresentation.Cue.EnemySkill, origin, 0.24f);
        }
    }

    private void ShowSlamWarning()
    {
        if (warning == null)
        {
            GameObject ring = new("Slam Warning");
            ring.transform.SetParent(transform, false);
            warning = ring.AddComponent<LineRenderer>();
            warning.useWorldSpace = false;
            warning.loop = true;
            warning.alignment = LineAlignment.TransformZ;
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            warning.positionCount = 48;
            if (effectMaterial != null)
                warning.sharedMaterial = effectMaterial;
            MaterialPropertyBlock properties = new();
            properties.SetColor("_BaseColor", warningColor);
            warning.SetPropertyBlock(properties);
        }

        warning.transform.localPosition = motor.center + Vector3.down * (motor.height * 0.5f - 0.04f);
        warning.widthMultiplier = 0.08f;
        for (int index = 0; index < warning.positionCount; index++)
        {
            float angle = index * Mathf.PI * 2f / warning.positionCount;
            warning.SetPosition(index, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * attackRange);
        }
        warning.enabled = true;
    }

    private void FinishSlam()
    {
        CombatPresentation.Play(CombatPresentation.Cue.EnemySkill, transform.position, 0.34f);
        slamAt = 0f;
        warning.widthMultiplier = 0.28f;
        clearWarningAt = Time.time + 0.12f;
        slamTargets.Clear();
        foreach (Health candidate in Health.ActiveTargets)
        {
            if (!candidate.CanBeHitBy(health.Team, false))
                continue;

            Vector3 offset = candidate.transform.position - transform.position;
            offset.y = 0f;
            if (offset.sqrMagnitude <= attackRange * attackRange)
                slamTargets.Add(candidate);
        }
        foreach (Health target in slamTargets)
            target.TryDamage(attackDamage, health.Team);
    }
}
