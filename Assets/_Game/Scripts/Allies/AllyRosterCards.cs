using System.Collections.Generic;
using System.Text;
using UnityEngine;

public sealed class AllyRosterCards : MonoBehaviour
{
    private const int PreviewLayer = 30;
    private const float UnrollDuration = 0.45f;
    private static readonly Rect ScrollUv = new(0.04f, 0.25f, 0.92f, 0.45f);
    private IReadOnlyList<AllyDefinition> roster;
    private readonly RenderTexture[] pictures = new RenderTexture[PartyManager.Capacity];
    private readonly float[] revealStartedAt = new float[PartyManager.Capacity];
    private readonly GUIContent[] descriptions = new GUIContent[PartyManager.Capacity];
    private readonly string[] names = new string[PartyManager.Capacity];
    private GameManager game;
    private PartyManager party;
    private Camera previewCamera;
    private Texture2D parchment;
    private Texture2D sealedScroll;
    private Font cardFont;
    private GUIStyle cardLabel;
    private GUIStyle cardDescription;
    private bool wasOpen;

    public void Initialize(GameManager owner, PartyManager squad, IReadOnlyList<AllyDefinition> cards)
    {
        game = owner;
        party = squad;
        roster = cards;
        parchment = Resources.Load<Texture2D>("AllyRosterParchment");
        sealedScroll = Resources.Load<Texture2D>("AllyRosterScroll");
        for (int i = 0; i < revealStartedAt.Length; i++)
        {
            revealStartedAt[i] = -1f;
            if (i < roster.Count)
            {
                var (name, description) = GetCardText(roster[i]);
                names[i] = name;
                descriptions[i] = new GUIContent(description);
            }
        }
    }

    private void LateUpdate()
    {
        bool open = game != null && game.State == GameManager.RunState.Roster;
        if (open && !wasOpen)
        {
            for (int i = 0; i < Mathf.Min(roster.Count, pictures.Length); i++)
            {
                if (revealStartedAt[i] >= 0f || !party.HasRecruited(roster[i]))
                    continue;

                RenderCard(i);
                revealStartedAt[i] = Time.unscaledTime;
            }
        }
        wasOpen = open;
    }

    private void RenderCard(int index)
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
                bounds.Encapsulate(renderer.bounds);

            Quaternion angle = Quaternion.Euler(8f, 0f, 0f);
            previewCamera.transform.SetPositionAndRotation(bounds.center - angle * Vector3.forward * 6f, angle);
            previewCamera.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y + bounds.extents.z * 0.15f) * 1.15f;
            previewCamera.backgroundColor = Color.clear;
            pictures[index] = new RenderTexture(192, 192, 24, RenderTextureFormat.ARGB32);
            previewCamera.targetTexture = pictures[index];
            previewCamera.Render();
            previewCamera.targetTexture = null;
        }

        model.SetActive(false);
        Destroy(model);
    }

    private void OnGUI()
    {
        if (game == null || game.State != GameManager.RunState.Roster)
            return;

        Paint(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.04f, 0.05f, 0.07f, 0.72f));
        const float gap = 12f;
        const float cardAspect = 1.35f;
        int columns = Screen.width < 760f ? 2 : 4;
        int rows = pictures.Length / columns;
        float width = Mathf.Min(280f, (Screen.width * 0.92f - gap * (columns - 1)) / columns,
            (Screen.height * 0.9f - gap * (rows - 1)) / rows * cardAspect);
        if (width <= 0f)
            return;

        float height = width / cardAspect;
        float gridWidth = width * columns + gap * (columns - 1);
        float left = (Screen.width - gridWidth) * 0.5f;
        float top = (Screen.height - (height * rows + gap * (rows - 1))) * 0.5f;

        if (cardLabel == null)
        {
            var sample = new StringBuilder();
            for (int i = 0; i < names.Length && descriptions[i] != null; i++)
                sample.Append(names[i]).Append(descriptions[i].text);
            cardFont = KoreanUiFont.Create(sample.ToString());
            cardLabel = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Normal,
                padding = new RectOffset()
            };
            if (cardFont != null)
                cardLabel.font = cardFont;
            cardLabel.normal.textColor = new Color(0.24f, 0.12f, 0.06f);
            cardDescription = new GUIStyle(cardLabel)
            {
                alignment = TextAnchor.UpperCenter,
                wordWrap = true
            };
        }
        cardLabel.fontSize = Mathf.Clamp(Mathf.RoundToInt(width * 0.065f), 10, 17);
        int descriptionFontSize = Mathf.Clamp(Mathf.RoundToInt(width * 0.057f), 9, 15);

        for (int i = 0; i < pictures.Length; i++)
        {
            Rect card = new(left + (i % columns) * (width + gap), top + (i / columns) * (height + gap), width, height);
            if (revealStartedAt[i] < 0f)
            {
                DrawSealedScroll(card.center, height, 1f);
                continue;
            }

            float progress = Mathf.Clamp01((Time.unscaledTime - revealStartedAt[i]) / UnrollDuration);
            float spread = Mathf.SmoothStep(0f, 1f, progress);
            if (parchment != null && spread > 0f)
            {
                float paperWidth = width * spread;
                GUI.DrawTexture(new Rect(card.center.x - paperWidth * 0.5f, card.y, paperWidth, height),
                    parchment, ScaleMode.StretchToFill, true);
            }

            if (progress < 1f)
            {
                Vector2 edge = card.center + Vector2.right * (width * 0.38f * spread);
                DrawSealedScroll(edge, height, 1f - spread);
            }

            if (progress <= 0.6f)
                continue;

            Color previous = GUI.color;
            GUI.color = new Color(previous.r, previous.g, previous.b, previous.a * Mathf.InverseLerp(0.6f, 1f, progress));
            if (pictures[i] != null)
                GUI.DrawTexture(new Rect(card.x + width * 0.08f, card.y + height * 0.05f,
                    width * 0.84f, height * 0.39f), pictures[i], ScaleMode.ScaleToFit, true);

            GUI.Label(new Rect(card.x + width * 0.10f, card.y + height * 0.44f, width * 0.80f, height * 0.13f),
                names[i], cardLabel);
            Rect description = new(card.x + width * 0.10f, card.y + height * 0.58f, width * 0.80f, height * 0.34f);
            cardDescription.fontSize = descriptionFontSize;
            while (cardDescription.fontSize > 8 && cardDescription.CalcHeight(descriptions[i], description.width) > description.height)
                cardDescription.fontSize--;
            GUI.Label(description, descriptions[i], cardDescription);
            GUI.color = previous;
        }
    }

    private static (string Name, string Description) GetCardText(AllyDefinition ally)
    {
        return ally.displayName switch
        {
            "Barbarian_Large" => ("아버지", "체력이 매우 높다. 한 번에 적 하나를 느리지만 강하게 공격한다."),
            "Knight" => ("기사", "명령 지점에 도착하면 주변 적을 1초간 도발하고, 자신은 1초간 무적이 된다."),
            "Druid" => ("숲의 정령", "적에게 약한 광역 피해를 주고, 실제로 입힌 피해만큼 플레이어를 회복시킨다."),
            "Engineer" => ("엔지니어", "공학 기술을 응집한 총을 쓴다. 발사 속도는 보통이지만 한 발 한 발이 강하다."),
            "Rogue" => ("암살자", "카드를 사용하는 암살자이다. 주변에 카드를 소환해 적들을 섬멸한다."),
            "Rogue_Hooded" => ("로빈후드", "석궁을 사용하는 영웅이다. 한 발의 데미지는 약하나 여러발을 연사한다는 장점이 있다."),
            "Ranger" => ("명사수", "적을 관통하는 화살을 빠르게 쏜다."),
            "Mage" => ("마법사", "전방 45° 부채꼴로 마력탄 세 발을 쏜다. 각 마력탄이 터지며 광역 피해를 준다."),
            _ => (ally.displayName, ally.description)
        };
    }

    private void DrawSealedScroll(Vector2 center, float height, float opacity)
    {
        if (sealedScroll == null)
            return;

        float length = height * 0.93f;
        float thickness = length * sealedScroll.height * ScrollUv.height / (sealedScroll.width * ScrollUv.width);
        Rect scroll = new(center.x - length * 0.5f, center.y - thickness * 0.5f, length, thickness);
        Matrix4x4 previousMatrix = GUI.matrix;
        Color previousColor = GUI.color;
        GUIUtility.RotateAroundPivot(90f, center);
        GUI.color = new Color(previousColor.r, previousColor.g, previousColor.b, previousColor.a * opacity);
        GUI.DrawTextureWithTexCoords(scroll, sealedScroll, ScrollUv, true);
        GUI.color = previousColor;
        GUI.matrix = previousMatrix;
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
        if (cardFont != null)
            Destroy(cardFont);

        foreach (RenderTexture picture in pictures)
        {
            if (picture != null)
                Destroy(picture);
        }
    }
}
