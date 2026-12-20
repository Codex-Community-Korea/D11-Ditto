using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Camera))]
public sealed class HitFeedback : MonoBehaviour
{
    private sealed class Flash
    {
        public Renderer body;
        public Health target;
        public MaterialPropertyBlock original;
        public float until;
    }

    private struct Popup
    {
        public Vector3 position;
        public string text;
        public Color color;
        public float start;
    }

    [SerializeField, Min(0f)] private float flashDuration = 0.08f;
    [SerializeField, Min(0.01f)] private float popupDuration = 0.65f;
    [SerializeField, Min(0f)] private float popupRise = 0.9f;
    [SerializeField] private Material breakMaterial;
    [SerializeField] private AudioClip prisonBreakSound;

    private readonly List<Popup> popups = new();
    private readonly List<Flash> flashes = new();
    private Camera gameplayCamera;
    private GUIStyle popupStyle;
    private GUIStyle shadowStyle;

    private void Awake()
    {
        gameplayCamera = GetComponent<Camera>();
    }

    private void OnEnable()
    {
        Health.Damaged += OnDamage;
    }

    private void OnDisable()
    {
        Health.Damaged -= OnDamage;
        foreach (Flash flash in flashes)
            Restore(flash);
        flashes.Clear();
        popups.Clear();
    }

    private void Update()
    {
        float now = Time.time;
        for (int index = flashes.Count - 1; index >= 0; index--)
        {
            Flash flash = flashes[index];
            if (now < flash.until)
                continue;

            Restore(flash);
            flashes.RemoveAt(index);
        }

        popups.RemoveAll(popup => now - popup.start >= popupDuration);
    }

    private void OnDamage(Health target, float damage)
    {
        float now = Time.time;
        bool prison = target.Team == Team.Prison;
        bool broken = prison && !target.IsAlive;
        Color color = target.Team == Team.Allies ? new Color(1f, 0.45f, 0.42f)
            : prison ? new Color(1f, 0.82f, 0.42f) : Color.white;
        popups.Add(new Popup
        {
            position = target.transform.position + Vector3.up * 1.15f,
            text = broken ? $"{damage:0.#}  CAGE BROKEN" : damage.ToString("0.#"),
            color = color,
            start = now
        });

        Renderer body = target.GetComponentInChildren<Renderer>();
        if (broken)
        {
            Vector3 ground = body != null
                ? new Vector3(body.bounds.center.x, body.bounds.min.y + 0.02f, body.bounds.center.z)
                : target.transform.position;
            Material material = breakMaterial != null ? breakMaterial : body != null ? body.sharedMaterial : null;
            AreaIndicator.Show(ground, 1.15f, 0.25f, material, color, 0.22f);
            AreaIndicator.Show(ground, 1.75f, 0.38f, material, color, 0.09f);
            if (prisonBreakSound != null)
                AudioSource.PlayClipAtPoint(prisonBreakSound, ground);
        }
        else if (target.IsAlive && body != null && flashDuration > 0f)
        {
            Flash flash = flashes.Find(entry => entry.body == body);
            if (flash != null)
            {
                flash.until = now + flashDuration;
                return;
            }

            MaterialPropertyBlock original = new();
            MaterialPropertyBlock highlighted = new();
            body.GetPropertyBlock(original);
            body.GetPropertyBlock(highlighted);
            Color flashColor = new(1f, 0.88f, 0.77f);
            highlighted.SetColor("_BaseColor", flashColor);
            highlighted.SetColor("_Color", flashColor);
            body.SetPropertyBlock(highlighted);
            flashes.Add(new Flash { body = body, target = target, original = original, until = now + flashDuration });
        }
    }

    private static void Restore(Flash flash)
    {
        if (flash.body != null && flash.target != null
            && (flash.target.IsAlive || flash.target.Team != Team.Allies))
            flash.body.SetPropertyBlock(flash.original);
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || (popups.Count == 0 && Health.ActiveTargets.Count == 0))
            return;

        popupStyle ??= new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 15,
            fontStyle = FontStyle.Bold
        };
        shadowStyle ??= new GUIStyle(popupStyle);

        foreach (Health target in Health.ActiveTargets)
        {
            if (target.Team == Team.Prison && target.IsAlive)
                DrawWorldText(target.transform.position + Vector3.up * 1.45f,
                    $"CAGE  {target.CurrentHealth:0}/{target.MaxHealth:0}", new Color(1f, 0.82f, 0.42f));
        }

        foreach (Popup popup in popups)
        {
            float progress = Mathf.Clamp01((Time.time - popup.start) / popupDuration);
            Color color = popup.color;
            color.a = 1f - progress * progress;
            DrawWorldText(popup.position + Vector3.up * (progress * popupRise), popup.text, color);
        }
    }

    private void DrawWorldText(Vector3 position, string label, Color color)
    {
        Vector3 point = gameplayCamera.WorldToScreenPoint(position);
        if (point.z <= 0f || point.x < 0f || point.x > Screen.width || point.y < 0f || point.y > Screen.height)
            return;

        Rect bounds = new(point.x - 95f, Screen.height - point.y - 11f, 190f, 22f);
        Rect shadow = bounds;
        shadow.position += new Vector2(1f, 1f);
        shadowStyle.normal.textColor = new Color(0f, 0f, 0f, color.a);
        popupStyle.normal.textColor = color;
        GUI.Label(shadow, label, shadowStyle);
        GUI.Label(bounds, label, popupStyle);
    }
}
