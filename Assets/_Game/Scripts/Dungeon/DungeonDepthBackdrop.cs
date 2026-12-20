using UnityEngine;

public sealed class DungeonDepthBackdrop : MonoBehaviour
{
    internal static readonly Color DepthTint = new(0.105f, 0.085f, 0.14f);
    private Material surface;

    internal static void Create(Transform parent, Vector3 position, Vector2 size, Color tint, float detail)
    {
        Shader shader = Resources.Load<Shader>("DungeonDepthBackdrop");
        if (shader == null || !shader.isSupported)
            return;

        GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Quad);
        plane.name = "Dungeon Depth";
        plane.transform.SetParent(parent, false);
        plane.transform.SetPositionAndRotation(position, Quaternion.Euler(90f, 0f, 0f));
        plane.transform.localScale = new Vector3(size.x, size.y, 1f);
        Collider collider = plane.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        Renderer renderer = plane.GetComponent<Renderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        var backdrop = plane.AddComponent<DungeonDepthBackdrop>();
        backdrop.surface = new Material(shader);
        backdrop.surface.SetColor("_Tint", tint);
        backdrop.surface.SetFloat("_Detail", detail);
        renderer.sharedMaterial = backdrop.surface;
    }

    private void OnDestroy()
    {
        if (surface != null)
            Destroy(surface);
    }
}
