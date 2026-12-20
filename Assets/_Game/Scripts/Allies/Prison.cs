using UnityEngine;

[RequireComponent(typeof(Health))]
public sealed class Prison : MonoBehaviour
{
    [SerializeField] private PartyManager party;
    [SerializeField] private AllyDefinition ally = new();

    private Health health;
    private bool broken;
    private Vector3? releasePosition;

    public AllyDefinition Ally => ally;

    public void SetReleasePosition(Vector3 position)
    {
        releasePosition = position;
    }

    private void Awake()
    {
        health = GetComponent<Health>();
        if (TryGetComponent(out Renderer body))
        {
            MaterialPropertyBlock properties = new();
            body.GetPropertyBlock(properties);
            properties.SetColor("_BaseColor", ally.color * 0.6f);
            properties.SetColor("_Color", ally.color * 0.6f);
            body.SetPropertyBlock(properties);
        }
    }

    private void OnEnable()
    {
        health.Died += ReleaseAlly;
    }

    private void OnDisable()
    {
        health.Died -= ReleaseAlly;
    }

    private void ReleaseAlly(Health source)
    {
        if (broken)
            return;

        broken = true;
        gameObject.SetActive(false);
        if (party != null)
            party.TryRecruit(ally, releasePosition ?? transform.position);
    }
}
