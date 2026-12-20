using System.Collections.Generic;
using UnityEngine;

public sealed class AllyRosterCards : MonoBehaviour
{
    private const int PreviewLayer = 30;
    private static readonly Color LockedBackground = new(0.75f, 0.75f, 0.75f);
    private static readonly Color OpenBackground = new(0.17f, 0.22f, 0.28f);
    private IReadOnlyList<AllyDefinition> roster;
    private HashSet<AllyDefinition> encountered;
    private readonly RenderTexture[] pictures = new RenderTexture[PartyManager.Capacity];
    private readonly bool[] revealed = new bool[PartyManager.Capacity];
    private GameManager game;
    private PartyManager party;
    private Camera previewCamera;
    private Material silhouette;
    private float openedAt;
    private bool wasOpen;

    public void Initialize(GameManager owner, PartyManager squad, IReadOnlyList<AllyDefinition> cards,
        HashSet<AllyDefinition> discovered, Material material)
    {
        game = owner;
        party = squad;
        roster = cards;
        encountered = discovered;
        if (material != null)
        {
            silhouette = new Material(material.shader);
            silhouette.SetColor("_BaseColor", Color.black);
            silhouette.SetColor("_Color", Color.black);
            silhouette.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            silhouette.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        }
    }

    private void LateUpdate()
    {
        bool open = game != null && game.State == GameManager.RunState.Roster;
        if (open && !wasOpen)
        {
            openedAt = Time.unscaledTime;
            for (int i = 0; i < Mathf.Min(roster.Count, pictures.Length); i++)
            {
                bool showFace = encountered.Contains(roster[i]);
                if (pictures[i] == null || revealed[i] != showFace)
                    RenderCard(i, showFace);
            }
        }
        wasOpen = open;
    }

    private void RenderCard(int index, bool showFace)
    {
        AllyDefinition ally = roster[index];
        if (ally.visualPrefab == null)
            return;

        if (previewCamera == null)
        {
            previewCamera = new GameObject("Ally Portrait Camera").AddComponent<Camera>();
            previewCamera.transform.SetParent(transform, false);
            previewCamera.enabled = false;
            previewCamera.cullingMask = 1 << PreviewLayer;
            previewCamera.clearFlags = CameraClearFlags.SolidColor;
            previewCamera.orthographic = true;
            previewCamera.farClipPlane = 20f;
            previewCamera.allowHDR = false;
        }

        GameObject model = Instantiate(ally.visualPrefab, new Vector3(0f, -120f, 0f),
            Quaternion.Euler(0f, 160f, 0f), transform);
        AnimationClip idle = party.GetIdleClip(ally.visualPrefab);
        if (idle != null)
        {
            Vector3 position = model.transform.position;
            Quaternion rotation = model.transform.rotation;
            idle.SampleAnimation(model, 0.15f);
            model.transform.SetPositionAndRotation(position, rotation);
        }
        CharacterEquipment.Attach(model, ally.rightHand, ally.leftHand);
        foreach (Transform part in model.GetComponentsInChildren<Transform>(true))
            part.gameObject.layer = PreviewLayer;

        Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers)
            {
                bounds.Encapsulate(renderer.bounds);
                if (!showFace && silhouette != null)
                {
                    Material[] materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                        materials[i] = silhouette;
                    renderer.sharedMaterials = materials;
                }
            }

            Quaternion angle = Quaternion.Euler(8f, 0f, 0f);
            previewCamera.transform.SetPositionAndRotation(bounds.center - angle * Vector3.forward * 6f, angle);
            previewCamera.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y + bounds.extents.z * 0.15f) * 1.15f;
            previewCamera.backgroundColor = showFace ? OpenBackground : LockedBackground;
            pictures[index] ??= new RenderTexture(192, 192, 24);
            previewCamera.targetTexture = pictures[index];
            previewCamera.Render();
            previewCamera.targetTexture = null;
            revealed[index] = showFace;
        }

        model.SetActive(false);
        Destroy(model);
    }

    private void OnGUI()
    {
        if (game == null || game.State != GameManager.RunState.Roster)
            return;

        Paint(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.04f, 0.05f, 0.07f, 0.97f));
        const float gap = 10f;
        float width = Mathf.Min(190f, (Screen.width - gap * 5f) / 4f);
        float height = Mathf.Min(210f, (Screen.height - 92f) / 2f);
        float left = (Screen.width - (width * 4f + gap * 3f)) * 0.5f;
        float top = (Screen.height - (height * 2f + gap)) * 0.5f;
        GUI.Label(new Rect(left, top - 35f, width * 4f, 28f), "COMPANIONS    /    TAB or ESC to close");
        for (int i = 0; i < pictures.Length; i++)
        {
            Rect face = new(left + (i % 4) * (width + gap), top + (i / 4) * (height + gap), width, height);
            bool unlocked = i < roster.Count && encountered.Contains(roster[i]);
            float flip = unlocked ? Mathf.Clamp01((Time.unscaledTime - openedAt) * 4f) : 1f;
            Rect card = face;
            card.width *= Mathf.Max(0.04f, Mathf.Abs(Mathf.Cos(flip * Mathf.PI)));
            card.x = face.center.x - card.width * 0.5f;
            bool visible = unlocked && flip >= 0.5f;
            Paint(card, visible ? new Color(0.12f, 0.17f, 0.22f) : new Color(0.26f, 0.26f, 0.26f));
            if (pictures[i] != null && card.width > 8f && (!unlocked || visible))
                GUI.DrawTexture(new Rect(card.x + 4f, card.y + 4f, card.width - 8f, height - 64f),
                    pictures[i], ScaleMode.ScaleToFit);
            if (!visible)
                continue;

            AllyDefinition ally = roster[i];
            if (card.width <= 18f)
                continue;
            GUI.Label(new Rect(card.x + 9f, card.yMax - 58f, card.width - 18f, 22f), ally.displayName);
            GUI.Label(new Rect(card.x + 9f, card.yMax - 36f, card.width - 18f, 34f),
                ally.description, new GUIStyle(GUI.skin.label) { wordWrap = true });
        }
    }

    private static void Paint(Rect rect, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private void OnDestroy()
    {
        foreach (RenderTexture picture in pictures)
        {
            if (picture != null)
                Destroy(picture);
        }
        if (silhouette != null)
            Destroy(silhouette);
    }
}
