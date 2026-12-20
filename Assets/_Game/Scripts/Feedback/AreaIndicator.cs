using UnityEngine;

public static class AreaIndicator
{
    public static void Show(Vector3 center, float radius, float duration, Material material,
        Color color, float width = 0.12f, Transform follow = null)
    {
        if (material == null)
            return;

        GameObject effect = new("Area Indicator");
        effect.transform.SetPositionAndRotation(center + Vector3.up * 0.065f, Quaternion.Euler(90f, 0f, 0f));
        if (follow != null)
            effect.transform.SetParent(follow, true);

        LineRenderer ring = effect.AddComponent<LineRenderer>();
        ring.useWorldSpace = false;
        ring.sharedMaterial = material;
        ring.loop = true;
        ring.alignment = LineAlignment.TransformZ;
        ring.widthMultiplier = width;
        ring.positionCount = 40;
        MaterialPropertyBlock properties = new();
        properties.SetColor("_BaseColor", color);
        properties.SetColor("_Color", color);
        ring.SetPropertyBlock(properties);
        for (int index = 0; index < ring.positionCount; index++)
        {
            float angle = index * Mathf.PI * 2f / ring.positionCount;
            ring.SetPosition(index, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius);
        }

        Object.Destroy(effect, duration);
    }
}
