using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-5)]
public sealed class CommandController : MonoBehaviour
{
    private static readonly SquadCommand[] Directions =
        { SquadCommand.Charge, SquadCommand.Borrow, SquadCommand.Return, SquadCommand.Defend };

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
    private float feedbackUntil;
    private string feedback;
    private SquadCommand hovered;
    private string markerLabel;
    private Vector3 markerPosition;
    private float markerUntil;
    private LineRenderer marker;

    public bool IsOpen { get; private set; }
    public bool BlocksCombatInput { get; private set; }
    public event Action<AllyController> BorrowRequested;
    public event Action<SquadCommand, Vector3> CommandSucceeded;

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
        if (!IsOpen && keyboard.fKey.wasPressedThisFrame && !party.IsPointerOverHud(pointer)
            && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
        {
            IsOpen = true;
            BlocksCombatInput = true;
            pressPosition = pointer;
            validGround = TryReadGround(pointer, out groundPosition);
        }

        if (!IsOpen)
            return;

        hovered = ReadDirection(pointer - pressPosition);
        if (keyboard.escapeKey.wasPressedThisFrame)
            IsOpen = false;
        else if (keyboard.fKey.wasReleasedThisFrame || !keyboard.fKey.isPressed)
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
            return delta.x > 0f ? SquadCommand.Borrow : SquadCommand.Defend;
        return delta.y > 0f ? SquadCommand.Charge : SquadCommand.Return;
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
        string blocked = GetBlockReason(command);
        if (blocked != null)
        {
            feedback = blocked;
            feedbackUntil = Time.time + 1.2f;
            return;
        }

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

        feedback = null;
        readyAt = Time.time + cooldown;
        ShowMarker(command, location);
        if (commandSound != null)
            AudioSource.PlayClipAtPoint(commandSound, location);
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
        string cooldownText = Time.time < readyAt ? $"{readyAt - Time.time:0.0}s" : "Ready";
        string status = Time.time < feedbackUntil && feedback != null ? $"    {feedback}" : "";
        AllyController target = party.CommandTarget;
        string recipient = target != null ? $"{target.RescueNumber} {target.DisplayName}" : "Squad";
        GUI.Label(new Rect(16f, 64f, 560f, 24f), $"F {recipient} · {cooldownText}{status}    1–{PartyManager.Capacity} Ally    0 Squad");

        if (marker != null && marker.enabled)
        {
            Vector3 label = gameplayCamera.WorldToScreenPoint(markerPosition + Vector3.up * 0.1f);
            if (label.z > 0f)
                GUI.Label(new Rect(label.x - 34f, Screen.height - label.y - 12f, 100f, 24f), markerLabel);
        }
        if (!IsOpen)
            return;

        float x = Screen.width >= 340f ? Mathf.Clamp(pressPosition.x, 170f, Screen.width - 170f) : Screen.width * 0.5f;
        float screenY = Screen.height - pressPosition.y;
        float y = Screen.height >= 190f ? Mathf.Clamp(screenY, 95f, Screen.height - 95f) : Screen.height * 0.5f;
        for (int index = 0; index < Directions.Length; index++)
        {
            Vector2 offset = index switch
            {
                0 => new Vector2(0f, -60f),
                1 => new Vector2(110f, 0f),
                2 => new Vector2(0f, 60f),
                _ => new Vector2(-110f, 0f)
            };
            DrawCommand(Directions[index], new Rect(x + offset.x - 52f, y + offset.y - 21f, 104f, 42f));
        }
        string center = hovered == SquadCommand.Follow ? "Drag to select" : "Release F";
        GUI.Box(new Rect(x - 51f, y - 16f, 102f, 32f), center);
    }

    private void DrawCommand(SquadCommand command, Rect bounds)
    {
        string blocked = GetBlockReason(command);
        string icon = command switch
        {
            SquadCommand.Charge => "↑",
            SquadCommand.Borrow => "→",
            SquadCommand.Return => "↓",
            _ => "←"
        };
        Color previous = GUI.color;
        GUI.color = hovered == command ? CommandColor(command) : blocked == null ? Color.white : Color.gray;
        GUI.Box(bounds, $"{icon} {command}\n{(blocked ?? " ")}");
        GUI.color = previous;
    }

    private static Color CommandColor(SquadCommand command)
    {
        return command switch
        {
            SquadCommand.Charge => new Color(1f, 0.58f, 0.27f),
            SquadCommand.Borrow => new Color(0.81f, 0.54f, 1f),
            SquadCommand.Return => new Color(0.52f, 1f, 0.68f),
            _ => new Color(0.36f, 0.83f, 1f)
        };
    }
}
