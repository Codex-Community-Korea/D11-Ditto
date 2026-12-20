using UnityEngine;

public sealed class PlayerSkillBar : MonoBehaviour
{
    private static readonly string[] Keys = { "Q", "E", "R", "Space", "Shift", "LMB" };
    private static readonly float[] SlotOffsets = { -222f, -150f, -78f, 0f, 78f, 150f };
    private static readonly int CooldownProperty = Shader.PropertyToID("_Cooldown");
    private static float UiScale => Mathf.Min(1f, Screen.width / 540f);
    internal static float ReservedHeight => 104f * UiScale;

    private PlayerCombat combat;
    private PlayerController player;
    private BorrowedSkillController borrowed;
    private Texture2D artwork;
    private Material cooldownMaterial;
    private GUIStyle keyStyle;
    private GUIStyle timerStyle;

    private void Awake()
    {
        combat = GetComponent<PlayerCombat>();
        player = GetComponent<PlayerController>();
        borrowed = GetComponent<BorrowedSkillController>();
        artwork = Resources.Load<Texture2D>("SkillBarArt");
        Shader shader = Resources.Load<Shader>("SkillBarCooldown");
        if (shader != null && shader.isSupported)
            cooldownMaterial = new Material(shader);
    }

    private void OnGUI()
    {
        if (GameManager.HidesGameplayHud || Event.current.type != EventType.Repaint || artwork == null)
            return;

        float scale = UiScale;
        float center = Screen.width * 0.5f;
        float bottom = Screen.height - 18f * scale;
        keyStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        timerStyle ??= new GUIStyle(keyStyle);
        keyStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(13f * scale));
        timerStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(21f * scale));

        for (int i = 0; i < SlotOffsets.Length; i++)
        {
            bool locked = i == 4 && (borrowed == null || borrowed.Source == null || !borrowed.Source.Health.IsAlive);
            var (remaining, duration) = i switch
            {
                0 => combat.SpinTimer,
                1 => combat.BladeTimer,
                2 => combat.FrenzyTimer,
                3 => player.RollTimer,
                4 => borrowed != null ? borrowed.SkillTimer : default,
                _ => combat.AttackTimer
            };
            float size = (i == 3 ? 85f : 64f) * scale;
            float x = center + SlotOffsets[i] * scale;
            Rect icon = new(x - size * 0.5f, bottom - size, size, size);
            float fraction = Mathf.Clamp01(remaining / Mathf.Max(0.001f, duration));
            DrawIcon(icon, i, fraction, locked || remaining > 0f);

            if (remaining > 0f && !locked)
            {
                string countdown = remaining >= 1f
                    ? Mathf.CeilToInt(remaining).ToString()
                    : (Mathf.Ceil(remaining * 10f) / 10f).ToString("0.0");
                DrawOutlinedLabel(icon, countdown, timerStyle, Color.white);
            }

            Rect key = new(icon.x, bottom - 2f * scale, icon.width, 16f * scale);
            DrawOutlinedLabel(key, Keys[i], keyStyle, new Color(0.97f, 0.87f, 0.7f));
        }
    }

    private static void DrawOutlinedLabel(Rect rect, string label, GUIStyle style, Color color)
    {
        Rect shadow = rect;
        shadow.position += Vector2.one;
        style.normal.textColor = Color.black;
        GUI.Label(shadow, label, style);
        style.normal.textColor = color;
        GUI.Label(rect, label, style);
    }

    private void DrawIcon(Rect icon, int index, float fraction, bool dimmed)
    {
        Rect uv = new(index / 6f, 0.5f, 1f / 6f, 0.5f);
        if (dimmed && cooldownMaterial != null)
        {
            cooldownMaterial.SetVector(CooldownProperty, new Vector4(index, fraction, 0f, 0f));
            Graphics.DrawTexture(icon, artwork, uv, 0, 0, 0, 0, Color.white, cooldownMaterial);
        }
        else
        {
            Color previous = GUI.color;
            if (dimmed)
                GUI.color *= new Color(0.55f, 0.55f, 0.55f);
            GUI.DrawTextureWithTexCoords(icon, artwork, uv, true);
            GUI.color = previous;
        }
    }

    private void OnDestroy()
    {
        if (cooldownMaterial != null)
            Destroy(cooldownMaterial);
    }
}
