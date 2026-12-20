using UnityEngine;

public sealed class CameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private Vector3 offset = new Vector3(0f, 16f, -12f);
    [SerializeField] private Vector3 rotation = new Vector3(53.13f, 0f, 0f);
    [SerializeField, Min(0.01f)] private float smoothTime = 0.15f;

    private Vector3 velocity;

    private void OnEnable()
    {
        transform.rotation = Quaternion.Euler(rotation);
        if (target != null)
            transform.position = target.position + offset;
        velocity = Vector3.zero;
    }

    private void LateUpdate()
    {
        if (target != null)
            transform.position = Vector3.SmoothDamp(transform.position, target.position + offset,
                ref velocity, smoothTime);
    }
}
