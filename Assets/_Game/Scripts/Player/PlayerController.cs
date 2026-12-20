using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public sealed class PlayerController : MonoBehaviour
{
    [SerializeField] private Camera gameplayCamera;
    [SerializeField] private InputActionAsset inputActions;
    [SerializeField] private LayerMask groundLayers;
    [SerializeField, Min(0f)] private float moveSpeed = 6f;
    [SerializeField, Min(1f)] private float maxHealth = 100f;
    [SerializeField] private bool showControls = true;

    private CharacterController characterController;
    private InputAction movement;
    private bool enabledMovement;
    private float verticalSpeed;

    public float MaxHealth => maxHealth;
    public float CurrentHealth { get; private set; }

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        CurrentHealth = maxHealth;
        if (gameplayCamera == null)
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
        if (gameplayCamera == null)
            return;

        Vector2 input = movement != null ? movement.ReadValue<Vector2>() : Vector2.zero;
        Vector3 right = Vector3.ProjectOnPlane(gameplayCamera.transform.right, Vector3.up).normalized;
        Vector3 forward = Vector3.Cross(right, Vector3.up);
        Vector3 direction = Vector3.ClampMagnitude(right * input.x + forward * input.y, 1f);

        if (characterController.isGrounded && verticalSpeed < 0f)
            verticalSpeed = 0f;

        verticalSpeed += Physics.gravity.y * Time.deltaTime;
        Vector3 velocity = direction * moveSpeed + Vector3.up * verticalSpeed;
        characterController.Move(velocity * Time.deltaTime);

        if (Mouse.current == null)
            return;

        Ray ray = gameplayCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
        if (Physics.Raycast(ray, out RaycastHit hit, gameplayCamera.farClipPlane, groundLayers,
                QueryTriggerInteraction.Ignore))
        {
            Vector3 aim = Vector3.ProjectOnPlane(hit.point - transform.position, Vector3.up);
            if (aim.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(aim);
        }
    }

    private void OnGUI()
    {
        if (showControls)
            GUI.Label(new Rect(16f, 16f, 360f, 24f), "WASD: Move    Mouse: Aim");
    }
}
