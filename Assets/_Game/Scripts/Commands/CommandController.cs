using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-5)]
public sealed class CommandController : MonoBehaviour
{
    private static readonly int WheelHoverProperty = Shader.PropertyToID("_Hover");

    [SerializeField] private PartyManager party;
    [SerializeField] private Camera gameplayCamera;
    [SerializeField] private LayerMask groundLayers;
    [SerializeField] private LayerMask wallLayers;
    [SerializeField] private Material markerMaterial;
    [SerializeField] private AudioClip commandSound;
    [SerializeField, Min(1f)] private float deadZone = 45f;
    [SerializeField, Min(0f)] private float cooldown = 3f;
    [SerializeField, Min(0f)] private float wallClearance = 1.15f;

    private Vector2 pressPosition;
    private Vector3 groundPosition;
    private bool validGround;
    private float readyAt;
    private SquadCommand hovered;
    private float hoverAmount;
    private Texture2D wheelArtwork;
    private Material wheelMaterial;
    private string markerLabel;
    private Vector3 markerPosition;
    private float markerUntil;
    private LineRenderer marker;

    public bool IsOpen { get; private set; }
    public bool BlocksCombatInput { get; private set; }
    public event Action<AllyController> BorrowRequested;
    public event Action<SquadCommand, Vector3> CommandSucceeded;

    private void Awake()
    {
        wheelArtwork = Resources.Load<Texture2D>("CommandWheel");
        Shader shader = Resources.Load<Shader>("CommandWheelHover");
        if (shader != null && shader.isSupported)
            wheelMaterial = new Material(shader);
    }

    private void OnDestroy()
    {
        if (wheelMaterial != null)
            Destroy(wheelMaterial);
    }

    private void Update()
    {
        BlocksCombatInput = IsOpen;
        if (marker != null && marker.enabled && Time.time >= markerUntil)
            marker.enabled = false;

        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (keyboard == null || mouse == null || Time.timeScale == 0f || !party.PlayerHealth.IsAlive)
        {
            IsOpen = false;
            return;
        }

        Vector2 pointer = mouse.position.ReadValue();
        if (!IsOpen && keyboard.gKey.wasPressedThisFrame && !party.IsPointerOverHud(pointer)
            && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
        {
            IsOpen = true;
            BlocksCombatInput = true;
            pressPosition = pointer;
            hovered = SquadCommand.Follow;
            hoverAmount = 0f;
            validGround = TryReadGround(pointer, out groundPosition);
        }

        if (!IsOpen)
            return;

        SquadCommand direction = ReadDirection(pointer - pressPosition);
        if (direction != hovered)
        {
            hovered = direction;
            hoverAmount = 0f;
        }
        if (hovered != SquadCommand.Follow)
            hoverAmount = Mathf.MoveTowards(hoverAmount, 1f, Time.unscaledDeltaTime * 9f);

        if (keyboard.escapeKey.wasPressedThisFrame)
            IsOpen = false;
        else if (keyboard.gKey.wasReleasedThisFrame || !keyboard.gKey.isPressed)
        {
            IsOpen = false;
            if (hovered != SquadCommand.Follow)
                Execute(hovered);
        }
    }

    private bool TryReadGround(Vector2 pointer, out Vector3 position)
    {
        Ray ray = CameraFollow.AimRay(gameplayCamera, pointer);
        if (Physics.Raycast(ray, out RaycastHit hit, gameplayCamera.farClipPlane, groundLayers,
                QueryTriggerInteraction.Ignore)
            && !Physics.CheckSphere(hit.point + Vector3.up * 0.4f, wallClearance, wallLayers,
                QueryTriggerInteraction.Ignore)
            && !Physics.Raycast(ray, hit.distance, wallLayers, QueryTriggerInteraction.Ignore))
        {
            position = hit.point;
            return true;
        }

        position = default;
        return false;
    }

    private SquadCommand ReadDirection(Vector2 delta)
    {
        if (delta.sqrMagnitude < deadZone * deadZone)
            return SquadCommand.Follow;
        if (Mathf.Abs(delta.x) > Mathf.Abs(delta.y))
            return delta.x > 0f ? SquadCommand.Borrow : SquadCommand.Return;
        return delta.y > 0f ? SquadCommand.Charge : SquadCommand.Defend;
    }

    private string GetBlockReason(SquadCommand command)
    {
        if (Time.time < readyAt)
            return $"Cooldown {readyAt - Time.time:0.0}s";
        if (party.CommandTarget != null && !party.CommandTarget.Health.IsAlive)
            return "Ally downed";
        if (party.CommandTarget == null && party.Selected == null)
            return "No active allies";
        if (command == SquadCommand.Borrow && BorrowRequested == null)
            return "Borrow locked";
        if ((command == SquadCommand.Charge || command == SquadCommand.Defend) && !validGround)
            return "Invalid ground";
        return null;
    }

    private void Execute(SquadCommand command)
    {
        if (GetBlockReason(command) != null)
            return;

        Vector3 location = groundPosition;
        if (command == SquadCommand.Borrow)
        {
            AllyController target = party.CommandTarget != null ? party.CommandTarget : party.Selected;
            BorrowRequested?.Invoke(target);
            location = GroundBelow(target.transform.position);
        }
        else
        {
            if (!party.SetCommand(command, groundPosition))
                return;
            if (command == SquadCommand.Return)
                location = GroundBelow(party.Player.position);
        }

        readyAt = Time.time + cooldown;
        ShowMarker(command, location);
        if (commandSound != null)
            AudioSource.PlayClipAtPoint(commandSound, location);
        else
            CombatPresentation.Play(CombatPresentation.Cue.AllyCommand, party.Player.position, 0.32f);
        CommandSucceeded?.Invoke(command, location);
    }

    private Vector3 GroundBelow(Vector3 position)
    {
        return Physics.Raycast(position, Vector3.down, out RaycastHit hit, 5f, groundLayers,
            QueryTriggerInteraction.Ignore) ? hit.point : position;
    }

    private void ShowMarker(SquadCommand command, Vector3 location)
    {
        if (marker == null)
        {
            GameObject ring = new("Squad Command Marker");
            ring.transform.SetParent(transform, false);
            marker = ring.AddComponent<LineRenderer>();
            marker.loop = true;
            marker.positionCount = 48;
            marker.widthMultiplier = 0.075f;
            marker.alignment = LineAlignment.TransformZ;
            ring.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            if (markerMaterial != null)
                marker.sharedMaterial = markerMaterial;
        }

        markerLabel = party.CommandTarget != null ? $"{party.CommandTarget.RescueNumber} {command}" : command.ToString();
        markerPosition = location;
        markerUntil = command == SquadCommand.Defend ? float.PositiveInfinity : Time.time + 1.5f;
        float radius = command == SquadCommand.Defend ? party.DefendRadius : 0.65f;
        for (int index = 0; index < marker.positionCount; index++)
        {
            float angle = index * Mathf.PI * 2f / marker.positionCount;
            marker.SetPosition(index, location + new Vector3(Mathf.Cos(angle) * radius, 0.045f, Mathf.Sin(angle) * radius));
        }

        MaterialPropertyBlock properties = new();
        properties.SetColor("_BaseColor", CommandColor(command));
        properties.SetColor("_Color", CommandColor(command));
        marker.SetPropertyBlock(properties);
        marker.enabled = true;
    }

    private void OnGUI()
    {
        if (GameManager.HidesGameplayHud)
            return;

        if (marker != null && marker.enabled)
        {
            Vector3 label = gameplayCamera.WorldToScreenPoint(markerPosition + Vector3.up * 0.1f);
            if (label.z > 0f)
                GUI.Label(new Rect(label.x - 34f, Screen.height - label.y - 12f, 100f, 24f), markerLabel);
        }
        if (!IsOpen || Event.current.type != EventType.Repaint)
            return;

        float size = Mathf.Min(370f, Screen.height * 0.48f, Screen.width * 0.72f);
        float paddedSize = size * 1.22f;
        float edge = paddedSize * 0.5f;
        Vector2 point = new(Mathf.Clamp(pressPosition.x, edge, Screen.width - edge),
            Mathf.Clamp(Screen.height - pressPosition.y, edge, Screen.height - edge));
        if (wheelArtwork != null && wheelMaterial != null)
        {
            Vector2 direction = hovered switch
            {
                SquadCommand.Charge => Vector2.up,
                SquadCommand.Borrow => Vector2.right,
                SquadCommand.Return => Vector2.left,
                SquadCommand.Defend => Vector2.down,
                _ => Vector2.zero
            };
            float lift = Mathf.SmoothStep(0f, 1f, hoverAmount);
            wheelMaterial.SetVector(WheelHoverProperty, new Vector4(direction.x, direction.y, lift, 0f));
            Graphics.DrawTexture(new Rect(point.x - edge, point.y - edge, paddedSize, paddedSize),
                wheelArtwork, new Rect(0f, 0f, 1f, 1f), 0, 0, 0, 0, Color.white, wheelMaterial);
        }
        else if (wheelArtwork != null)
            GUI.DrawTexture(new Rect(point.x - size * 0.5f, point.y - size * 0.5f, size, size), wheelArtwork);
        else
            GUI.Box(new Rect(point.x - 105f, point.y - 34f, 210f, 68f),
                $"↑ Charge   → Borrow\n← Return   ↓ Defend\n{hovered}");

        if (hovered != SquadCommand.Follow)
        {
            string blocked = GetBlockReason(hovered);
            if (blocked != null)
                GUI.Box(new Rect(point.x - 85f, Mathf.Min(point.y + edge, Screen.height - 26f), 170f, 24f), blocked);
        }
    }

    private static Color CommandColor(SquadCommand command)
    {
        return command switch
        {
            SquadCommand.Charge => new Color(1f, 0.35f, 0.3f),
            SquadCommand.Borrow => new Color(0.81f, 0.54f, 1f),
            SquadCommand.Return => new Color(0.36f, 0.83f, 1f),
            _ => new Color(1f, 0.76f, 0.36f)
        };
    }
}
