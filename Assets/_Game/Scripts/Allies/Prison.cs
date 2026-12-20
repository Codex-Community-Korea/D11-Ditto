using UnityEngine;

[RequireComponent(typeof(Health))]
public sealed class Prison : MonoBehaviour
{
    [SerializeField] private AllyDefinition ally = new();

    private bool opened;
    private Vector3? releasePosition;
    private Transform captiveVisual;
    private float doorWidth;
    private Vector3 hinge;
    private float openedAt;
    private float openAngle;
    private const float OpenDuration = 0.35f;

    public AllyDefinition Ally => ally;

    public void ConfigureCaptive(AllyDefinition definition, Vector3 position, Transform visual, float width)
    {
        ally = definition;
        releasePosition = position;
        captiveVisual = visual;
        doorWidth = width;
    }

    private void Awake()
    {
        if (TryGetComponent(out Renderer body))
        {
            MaterialPropertyBlock properties = new();
            body.GetPropertyBlock(properties);
            properties.SetColor("_BaseColor", ally.color * 0.6f);
            properties.SetColor("_Color", ally.color * 0.6f);
            body.SetPropertyBlock(properties);
        }
    }

    internal bool CanOpenFrom(Vector3 playerPosition, float range)
    {
        Vector3 local = transform.InverseTransformPoint(playerPosition);
        float sideDistance = Mathf.Max(0f, Mathf.Abs(local.x) - doorWidth * 0.5f);
        return !opened && local.z <= 0f && local.z * local.z + sideDistance * sideDistance <= range * range;
    }

    internal bool TryOpen(PartyManager party)
    {
        if (opened || party == null || !party.TryRecruit(ally, releasePosition ?? transform.position))
            return false;

        opened = true;
        DungeonAudio.PlayGate(transform.position);
        openedAt = Time.time;
        hinge = transform.TransformPoint(Vector3.left * (doorWidth * 0.5f));
        if (captiveVisual != null)
            captiveVisual.gameObject.SetActive(false);
        foreach (Collider blocker in GetComponentsInChildren<Collider>())
            blocker.enabled = false;
        GetComponent<Health>().enabled = false;
        return true;
    }

    private void Update()
    {
        if (!opened || openAngle <= -90f)
            return;

        float angle = Mathf.SmoothStep(0f, -90f, (Time.time - openedAt) / OpenDuration);
        transform.RotateAround(hinge, Vector3.up, angle - openAngle);
        openAngle = angle;
    }
}
