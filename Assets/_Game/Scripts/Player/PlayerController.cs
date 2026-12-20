using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(Health))]
[DefaultExecutionOrder(-10)]
public sealed class PlayerController : MonoBehaviour
{
    [SerializeField] private Camera gameplayCamera;
    [SerializeField] private InputActionAsset inputActions;
    [SerializeField] private LayerMask groundLayers;
    [SerializeField] private LayerMask aimObstructionLayers;
    [SerializeField] private GameObject visualPrefab;
    [SerializeField] private GameObject rightHand;
    [SerializeField] private AnimationClip idleClip;
    [SerializeField] private AnimationClip runClip;
    [SerializeField] private AnimationClip swingClip;
    [SerializeField, Min(0f)] private float moveSpeed = 6f;
    [SerializeField, Min(0.01f)] private float rollDistance = 5f;
    [SerializeField, Min(0.01f)] private float rollDuration = 0.2f;
    [SerializeField, Min(0f)] private float rollCooldown = 3f;

    private CharacterController characterController;
    private InputAction movement;
    private bool enabledMovement;
    private float verticalSpeed;
    private float rollRemaining;
    private float nextRoll;
    private float spinAngle;
    private Vector3 rollDirection;
    private Vector3 visualFeet;
    private PlayerCombat combat;
    private Health health;
    private CameraFollow cameraFollow;
    private CharacterLocomotion locomotion;
    private Transform playerVisual;
    private SkinnedMeshRenderer[] bodyRenderers;
    private MaterialPropertyBlock[] originalBodyColors;

    public Vector3 MoveDirection { get; private set; }
    [SerializeField, Min(1f)] private float maxHealthScale = 1.5f;

    internal float MaxHealthScale => maxHealthScale;
    public float MaxHealth => health.MaxHealth;
    public float CurrentHealth => health.CurrentHealth;
    internal Camera GameplayCamera => gameplayCamera;
    internal bool IsRolling { get; private set; }
    internal Transform CreateOpeningVisual(Transform parent)
        => OpeningCutscene.CreateActor(visualPrefab, idleClip, rightHand, null, parent);
    internal (float Remaining, float Duration) RollTimer =>
        (Mathf.Max(nextRoll - Time.time, rollRemaining), Mathf.Max(rollDuration, rollCooldown * (combat != null ? combat.CooldownMultiplier : 1f)));
    internal void PlaySwing(float duration) => locomotion?.PlaySwing(duration);
    internal void ReduceRollCooldown(float multiplier) =>
        nextRoll = AugmentManager.ScaleRemainingCooldown(nextRoll, multiplier);
    internal void SetSpinAngle(float angle)
    {
        spinAngle = angle;
        if (rollRemaining <= 0f && playerVisual != null)
            playerVisual.localRotation = Quaternion.Euler(0f, spinAngle, 0f);
    }

    internal void SetFrenzyTint(bool active)
    {
        if (bodyRenderers == null)
            return;

        for (int i = 0; i < bodyRenderers.Length; i++)
        {
            if (!active)
            {
                bodyRenderers[i].SetPropertyBlock(originalBodyColors[i]);
                continue;
            }

            bodyRenderers[i].GetPropertyBlock(originalBodyColors[i]);
            var tint = new MaterialPropertyBlock();
            bodyRenderers[i].GetPropertyBlock(tint);
            tint.SetColor("_BaseColor", new Color(1f, 0.18f, 0.13f));
            tint.SetColor("_Color", new Color(1f, 0.18f, 0.13f));
            bodyRenderers[i].SetPropertyBlock(tint);
        }
    }

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        health = GetComponent<Health>();
        MovementAudio.Attach(gameObject, DungeonAudio.Footsteps, playerFootsteps: true);
        combat = GetComponent<PlayerCombat>();
        if (visualPrefab != null)
        {
            GameObject visual = Instantiate(visualPrefab, transform, false);
            foreach (Collider collider in visual.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            visualFeet = characterController.center + Vector3.down * (characterController.height * 0.5f);
            visual.transform.SetLocalPositionAndRotation(visualFeet, Quaternion.identity);
            playerVisual = visual.transform;
            bodyRenderers = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            originalBodyColors = new MaterialPropertyBlock[bodyRenderers.Length];
            for (int i = 0; i < bodyRenderers.Length; i++)
                originalBodyColors[i] = new MaterialPropertyBlock();
            CharacterEquipment.Attach(visual, rightHand);
            locomotion = CharacterLocomotion.Attach(visual, idleClip, runClip, swingClip);
            if (TryGetComponent(out Renderer body))
                body.enabled = false;
        }
        if (gameplayCamera == null)
            gameplayCamera = Camera.main;
        if (gameplayCamera != null)
            gameplayCamera.TryGetComponent(out cameraFollow);
    }

    private void OnEnable()
    {
        movement = inputActions != null ? inputActions.FindAction("Player/Move") : null;
        enabledMovement = movement != null && !movement.enabled;
        if (enabledMovement)
            movement.Enable();
    }

    private void OnDisable()
    {
        if (enabledMovement)
            movement.Disable();
        rollRemaining = 0f;
        if (playerVisual != null)
            UpdateRollPose();
    }

    private void Update()
    {
        IsRolling = false;
        if (gameplayCamera == null || Time.timeScale == 0f || !health.IsAlive)
            return;

        Vector2 input = movement != null ? movement.ReadValue<Vector2>() : Vector2.zero;
        Vector3 right = Vector3.ProjectOnPlane(gameplayCamera.transform.right, Vector3.up).normalized;
        Vector3 forward = Vector3.Cross(right, Vector3.up);
        MoveDirection = Vector3.ClampMagnitude(right * input.x + forward * input.y, 1f);

        if (characterController.isGrounded && verticalSpeed < 0f)
            verticalSpeed = 0f;

        verticalSpeed += Physics.gravity.y * Time.deltaTime;
        Keyboard keyboard = Keyboard.current;
        if (rollRemaining <= 0f && Time.time >= nextRoll && keyboard != null
            && keyboard.spaceKey.wasPressedThisFrame && !keyboard.gKey.isPressed
            && (combat == null || combat.Commands == null || !combat.Commands.BlocksCombatInput))
        {
            rollDirection = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            rollRemaining = rollDuration;
            nextRoll = Time.time + rollCooldown * (combat != null ? combat.CooldownMultiplier : 1f);
            health.GrantInvulnerability(rollDuration);
            CombatPresentation.Play(CombatPresentation.Cue.Roll, transform.position, 0.22f);
        }
        if (rollRemaining > 0f)
        {
            IsRolling = true;
            float step = Mathf.Min(rollRemaining, Time.deltaTime);
            characterController.Move(rollDirection * (rollDistance * step / rollDuration)
                + Vector3.up * (verticalSpeed * Time.deltaTime));
            rollRemaining -= step;
            if (playerVisual != null)
                UpdateRollPose();
            return;
        }
        characterController.Move((MoveDirection * moveSpeed + Vector3.up * verticalSpeed) * Time.deltaTime);

        if (Mouse.current == null || (cameraFollow != null && cameraFollow.IsOrbiting))
            return;

        Ray ray = CameraFollow.AimRay(gameplayCamera, Mouse.current.position.ReadValue());
        int aimLayers = groundLayers.value | aimObstructionLayers.value;
        Vector3 aim = Physics.Raycast(ray, out RaycastHit hit, gameplayCamera.farClipPlane, aimLayers,
            QueryTriggerInteraction.Ignore) ? hit.point - transform.position : ray.direction;
        aim.y = 0f;
        if (aim.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(aim);
    }

    private void UpdateRollPose()
    {
        if (rollRemaining <= 0f)
        {
            playerVisual.SetLocalPositionAndRotation(visualFeet, Quaternion.Euler(0f, spinAngle, 0f));
            return;
        }

        float progress = 1f - rollRemaining / rollDuration;
        Quaternion rotation = Quaternion.Euler(360f * progress, 0f, 0f);
        Vector3 pivotOffset = Vector3.up * (characterController.height * 0.28f);
        playerVisual.SetLocalPositionAndRotation(visualFeet + pivotOffset - rotation * pivotOffset, rotation);
    }

}
