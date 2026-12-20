using UnityEngine;

public sealed class CameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private Vector3 offset = new Vector3(0.65f, 1.35f, -3.4f);
    [SerializeField] private Vector3 rotation = new Vector3(12f, 0f, 0f);
    [SerializeField] private LayerMask obstructionLayers;
    [SerializeField, Min(0.01f)] private float collisionRadius = 0.22f;
    [SerializeField, Min(0.01f)] private float smoothTime = 0.15f;

    private Vector3 velocity;
    private Vector3 followPosition;
    private Vector3 viewPosition;
    private float shakeUntil;
    private float shakeDuration;
    private float shakeStrength;

    private void Awake()
    {
        if (TryGetComponent<Camera>(out _) && !TryGetComponent<HitFeedback>(out _))
            gameObject.AddComponent<HitFeedback>();
    }

    private void OnEnable()
    {
        transform.rotation = Quaternion.Euler(rotation);
        if (target != null)
            transform.position = target.position + offset;
        followPosition = transform.position;
        viewPosition = followPosition;
        shakeUntil = 0f;
        velocity = Vector3.zero;
    }

    private void LateUpdate()
    {
        if (target != null)
        {
            followPosition = Vector3.SmoothDamp(followPosition, target.position + offset, ref velocity, smoothTime);
            Vector3 anchor = target.position + Vector3.up * 0.55f;
            Vector3 arm = followPosition - anchor;
            viewPosition = followPosition;
            if (Physics.SphereCast(anchor, collisionRadius, arm.normalized, out RaycastHit wall,
                    arm.magnitude, obstructionLayers, QueryTriggerInteraction.Ignore))
                viewPosition = anchor + arm.normalized * Mathf.Max(0f, wall.distance - 0.05f);
        }
        else
        {
            viewPosition = followPosition;
        }

        float remaining = shakeUntil - Time.time;
        Vector2 shake = remaining > 0f && Time.timeScale > 0f
            ? new Vector2(Mathf.Sin(Time.time * 87f), Mathf.Sin(Time.time * 113f))
                * (shakeStrength * remaining / shakeDuration)
            : Vector2.zero;
        transform.position = viewPosition + transform.right * shake.x + transform.up * shake.y;
    }

    public static Ray AimRay(Camera camera, Vector2 pointer)
    {
        Ray ray = camera.ScreenPointToRay(pointer);
        if (camera.TryGetComponent(out CameraFollow follow) && follow.isActiveAndEnabled)
            ray.origin += follow.viewPosition - camera.transform.position;
        return ray;
    }

    public void Shake(float strength, float duration)
    {
        if (!isActiveAndEnabled || strength <= 0f || duration <= 0f)
            return;

        float remainingStrength = shakeUntil > Time.time
            ? shakeStrength * (shakeUntil - Time.time) / shakeDuration : 0f;
        if (strength < remainingStrength)
            return;

        shakeStrength = strength;
        shakeDuration = duration;
        shakeUntil = Time.time + duration;
    }
}
