using UnityEngine;

[RequireComponent(typeof(Health))]
public sealed class PlayerHealthBar : MonoBehaviour
{
    [SerializeField, Min(0f)] private float trailDelay = 0.15f;
    [SerializeField, Min(0.01f)] private float trailSpeed = 0.85f;

    private Health health;
    private GUIStyle numberStyle;
    private float currentFill;
    private float trailFill;
    private float trailMovesAt;

    private void Awake()
    {
        health = GetComponent<Health>();
    }

    private void Start()
    {
        currentFill = trailFill = ReadFill();
    }

    private void LateUpdate()
    {
        float fill = ReadFill();
        if (fill < currentFill)
            trailMovesAt = Time.unscaledTime + trailDelay;
        else if (fill > currentFill)
            trailFill = fill;

        currentFill = fill;
        if (Time.unscaledTime >= trailMovesAt)
            trailFill = Mathf.MoveTowards(trailFill, currentFill, trailSpeed * Time.unscaledDeltaTime);
    }

    private float ReadFill() => Mathf.Clamp01(health.CurrentHealth / health.MaxHealth);

    private void OnGUI()
    {
        if (GameManager.HidesGameplayHud || Event.current.type != EventType.Repaint)
            return;

        float width = Mathf.Min(Screen.width * 0.48f, 760f);
        float scale = Mathf.Clamp(Screen.height / 720f, 0.75f, 1.3f);
        Rect frame = new((Screen.width - width) * 0.5f, 5f * scale, width, 28f * scale);
        Paint(new Rect(frame.x, frame.y + 2f * scale, frame.width, frame.height), new Color(0f, 0f, 0f, 0.6f));
        Paint(frame, new Color(0.29f, 0.25f, 0.21f));
        Paint(Inset(frame, scale), new Color(0.56f, 0.50f, 0.41f));
        Paint(Inset(frame, 3f * scale), new Color(0.18f, 0.15f, 0.15f));

        Rect track = Inset(frame, 5f * scale);
        Paint(track, new Color(0.105f, 0.085f, 0.105f));
        Paint(new Rect(track.x, track.y, track.width * trailFill, track.height), new Color(1f, 0.97f, 0.92f));
        Rect red = new(track.x, track.y, track.width * currentFill, track.height);
        Paint(red, new Color(0.65f, 0.045f, 0.085f));
        Paint(new Rect(red.x, red.y, red.width, red.height * 0.38f), new Color(0.82f, 0.075f, 0.12f));
        Paint(new Rect(red.x, red.yMax - 2f * scale, red.width, 2f * scale), new Color(0.39f, 0.025f, 0.05f));

        numberStyle ??= new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold
        };
        numberStyle.fontSize = Mathf.RoundToInt(12f * scale);
        string number = $"{health.CurrentHealth:0} / {health.MaxHealth:0}";
        numberStyle.normal.textColor = Color.black;
        GUI.Label(new Rect(frame.x + 1f, frame.y + 1f, frame.width, frame.height), number, numberStyle);
        numberStyle.normal.textColor = new Color(1f, 0.94f, 0.82f);
        GUI.Label(frame, number, numberStyle);
    }

    private static Rect Inset(Rect rect, float amount) =>
        new(rect.x + amount, rect.y + amount, rect.width - amount * 2f, rect.height - amount * 2f);

    private static void Paint(Rect area, Color color)
    {
        if (area.width <= 0f)
            return;

        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = previous;
    }
}
