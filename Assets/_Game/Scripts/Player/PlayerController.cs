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
    [SerializeField, Min(0f)] private float moveSpeed = 6f;
    [SerializeField] private bool showControls = true;

    private CharacterController characterController;
    private InputAction movement;
    private bool enabledMovement;
    private float verticalSpeed;
    private float dashRemaining;
    private float dashSpeed;
    private Vector3 dashDirection;
    private Health health;

    public Vector3 MoveDirection { get; private set; }
    public float MaxHealth => health.MaxHealth;
    public float CurrentHealth => health.CurrentHealth;
    internal Camera GameplayCamera => gameplayCamera;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        health = GetComponent<Health>();
        if (visualPrefab != null)
        {
            GameObject visual = Instantiate(visualPrefab, transform, false);
            Vector3 feet = characterController.center + Vector3.down * (characterController.height * 0.5f);
            visual.transform.SetLocalPositionAndRotation(feet, Quaternion.identity);
            CharacterEquipment.Attach(visual, rightHand);
            CharacterLocomotion.Attach(visual, idleClip, runClip);
            if (TryGetComponent(out Renderer body))
                body.enabled = false;
        }
        if (gameplayCamera == null || !health.IsAlive || Time.timeScale == 0f)
            gameplayCamera = Camera.main;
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
    }

    private void Update()
    {
        if (gameplayCamera == null || Time.timeScale == 0f)
            return;

        Vector2 input = movement != null ? movement.ReadValue<Vector2>() : Vector2.zero;
        Vector3 right = Vector3.ProjectOnPlane(gameplayCamera.transform.right, Vector3.up).normalized;
        Vector3 forward = Vector3.Cross(right, Vector3.up);
        MoveDirection = Vector3.ClampMagnitude(right * input.x + forward * input.y, 1f);

        if (characterController.isGrounded && verticalSpeed < 0f)
            verticalSpeed = 0f;

        verticalSpeed += Physics.gravity.y * Time.deltaTime;
        float dashTime = Mathf.Min(dashRemaining, Time.deltaTime);
        dashRemaining -= dashTime;
        Vector3 displacement = dashDirection * (dashSpeed * dashTime)
            + MoveDirection * (moveSpeed * (Time.deltaTime - dashTime))
            + Vector3.up * (verticalSpeed * Time.deltaTime);
        characterController.Move(displacement);

        if (Mouse.current == null)
            return;

        Ray ray = CameraFollow.AimRay(gameplayCamera, Mouse.current.position.ReadValue());
        int aimLayers = groundLayers.value | aimObstructionLayers.value;
        Vector3 aim = Physics.Raycast(ray, out RaycastHit hit, gameplayCamera.farClipPlane, aimLayers,
            QueryTriggerInteraction.Ignore) ? hit.point - transform.position : ray.direction;
        aim.y = 0f;
        if (aim.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(aim);
    }

    public bool TryDash(float distance, float duration)
    {
        if (!health.IsAlive || dashRemaining > 0f || distance <= 0f || duration <= 0f)
            return false;

        dashDirection = MoveDirection.sqrMagnitude > 0.001f ? MoveDirection.normalized : transform.forward;
        dashSpeed = distance / duration;
        dashRemaining = duration;
        health.GrantInvulnerability(duration);
        return true;
    }

    private void OnGUI()
    {
        if (showControls)
            GUI.Label(new Rect(16f, 16f, 560f, 24f), "WASD Move   LMB Fire   RMB Select ally   F Hold + drag   Space Borrowed skill");
    }
}
