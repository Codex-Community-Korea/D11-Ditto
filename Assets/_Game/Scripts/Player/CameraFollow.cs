using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

[DefaultExecutionOrder(-20)]
public sealed class CameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private Vector3 offset = new Vector3(0f, 7.3f, -9.5f);
    [SerializeField] private Vector3 rotation = new Vector3(35f, 0f, 0f);
    [SerializeField] private LayerMask obstructionLayers;
    [SerializeField, Range(0.05f, 0.95f)] private float wallOpacity = 0.28f;
    [SerializeField, Min(0f)] private float orbitHoldTime = 0.18f;
    [SerializeField, Min(0f)] private float orbitSensitivity = 0.25f;
    [SerializeField, Min(0.01f)] private float smoothTime = 0.15f;

    private Vector3 velocity;
    private Vector3 followPosition;
    private Vector3 viewPosition;
    private float shakeUntil;
    private float shakeDuration;
    private float shakeStrength;
    private float yaw;
    private float pressedAt;
    private bool trackingRightButton;
    private CursorLockMode previousCursorLock;
    private bool previousCursorVisible;
    private readonly RaycastHit[] wallHits = new RaycastHit[32];
    private readonly HashSet<Renderer> obscuring = new();
    private readonly Dictionary<Renderer, Material[]> faded = new();
    private readonly Dictionary<Material, Material> transparentMaterials = new();
    private readonly List<Renderer> restored = new();

    public bool IsOrbiting { get; private set; }
    public bool SelectClicked { get; private set; }

    private void Awake()
    {
        if (TryGetComponent<Camera>(out _) && !TryGetComponent<HitFeedback>(out _))
            gameObject.AddComponent<HitFeedback>();
    }

    private void OnEnable() => SnapToTarget();

    internal void SnapToTarget()
    {
        yaw = 0f;
        transform.rotation = Quaternion.Euler(rotation);
        if (target != null)
            transform.position = target.position + offset;
        followPosition = target != null ? target.position : transform.position - offset;
        viewPosition = transform.position;
        shakeUntil = 0f;
        velocity = Vector3.zero;
    }

    private void Update()
    {
        SelectClicked = false;
        Mouse mouse = Mouse.current;
        if (mouse == null || Time.timeScale == 0f || !Application.isFocused)
        {
            StopOrbit();
            return;
        }

        if (mouse.rightButton.wasPressedThisFrame)
        {
            trackingRightButton = true;
            pressedAt = Time.unscaledTime;
        }

        if (mouse.rightButton.wasReleasedThisFrame)
        {
            SelectClicked = trackingRightButton && !IsOrbiting && Time.unscaledTime - pressedAt < orbitHoldTime;
            StopOrbit();
            return;
        }

        if (!trackingRightButton || !mouse.rightButton.isPressed)
            return;

        if (!IsOrbiting && Time.unscaledTime - pressedAt >= orbitHoldTime)
        {
            IsOrbiting = true;
            previousCursorLock = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            return;
        }

        if (IsOrbiting)
            yaw = Mathf.Repeat(yaw + mouse.delta.ReadValue().x * orbitSensitivity, 360f);
    }

    private void StopOrbit()
    {
        trackingRightButton = false;
        if (!IsOrbiting)
            return;
        IsOrbiting = false;
        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;
    }

    private void LateUpdate()
    {
        if (target != null)
            followPosition = Vector3.SmoothDamp(followPosition, target.position, ref velocity, smoothTime);

        Quaternion orbit = Quaternion.Euler(0f, yaw, 0f);
        viewPosition = followPosition + orbit * offset;
        transform.rotation = orbit * Quaternion.Euler(rotation);

        float remaining = shakeUntil - Time.time;
        Vector2 shake = remaining > 0f && Time.timeScale > 0f
            ? new Vector2(Mathf.Sin(Time.time * 87f), Mathf.Sin(Time.time * 113f))
                * (shakeStrength * remaining / shakeDuration)
            : Vector2.zero;
        transform.position = viewPosition + transform.right * shake.x + transform.up * shake.y;
        UpdateWallVisibility();
    }

    private void UpdateWallVisibility()
    {
        obscuring.Clear();
        if (target != null)
        {
            FindOccluders(target.position + Vector3.up * 0.65f);
            FindOccluders(target.position - Vector3.up * 0.55f);
        }

        restored.Clear();
        foreach (var entry in faded)
        {
            if (entry.Key != null && obscuring.Contains(entry.Key))
                continue;
            if (entry.Key != null)
                entry.Key.sharedMaterials = entry.Value;
            restored.Add(entry.Key);
        }
        foreach (Renderer renderer in restored)
            faded.Remove(renderer);

        foreach (Renderer renderer in obscuring)
        {
            if (faded.ContainsKey(renderer))
                continue;

            Material[] originals = renderer.sharedMaterials;
            Material[] replacements = new Material[originals.Length];
            for (int i = 0; i < originals.Length; i++)
                replacements[i] = GetTransparentMaterial(originals[i]);
            faded.Add(renderer, originals);
            renderer.sharedMaterials = replacements;
        }
    }

    private void FindOccluders(Vector3 point)
    {
        Vector3 ray = viewPosition - point;
        int count = Physics.RaycastNonAlloc(point, ray.normalized, wallHits, ray.magnitude,
            obstructionLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider wall = wallHits[i].collider;
            if (wall.TryGetComponent<Health>(out _))
                continue;

            foreach (Renderer renderer in wall.GetComponentsInChildren<Renderer>())
            {
                if (renderer.enabled)
                    obscuring.Add(renderer);
            }
        }
    }

    private Material GetTransparentMaterial(Material original)
    {
        if (original == null || !original.HasProperty("_Surface") || !original.HasProperty("_BaseColor"))
            return original;
        if (transparentMaterials.TryGetValue(original, out Material material))
            return material;

        material = new Material(original);
        Color color = material.GetColor("_BaseColor");
        color.a *= wallOpacity;
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)RenderQueue.Transparent;
        transparentMaterials.Add(original, material);
        return material;
    }

    private void OnDisable()
    {
        StopOrbit();
        foreach (var entry in faded)
        {
            if (entry.Key != null)
                entry.Key.sharedMaterials = entry.Value;
        }
        faded.Clear();
        foreach (Material material in transparentMaterials.Values)
            Destroy(material);
        transparentMaterials.Clear();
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
