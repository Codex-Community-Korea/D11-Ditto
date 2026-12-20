using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-6)]
public sealed class PartyManager : MonoBehaviour
{
    public const int Capacity = 8;
    private const float CardWidth = 130f;
    private const float CardHeight = 66f;
    private const float CardGap = 8f;

    [SerializeField] private Health playerHealth;
    [SerializeField] private Camera gameplayCamera;
    [SerializeField] private Material allyMaterial;
    [SerializeField] private AnimationClip mediumIdleClip;
    [SerializeField] private AnimationClip mediumRunClip;
    [SerializeField] private AnimationClip largeIdleClip;
    [SerializeField] private AnimationClip largeRunClip;
    [SerializeField, Min(0f)] private float formationRadius = 2.5f;
    [SerializeField, Min(0f)] private float leashRadius = 12f;
    [SerializeField, Min(0f)] private float rescueRadius = 2f;
    [SerializeField, Min(0.01f)] private float rescueDuration = 2f;
    [SerializeField, Min(0.01f)] private float chargeRadius = 7f;
    [SerializeField, Min(0.01f)] private float defendRadius = 5f;
    [SerializeField, Range(0f, 1f)] private float defendDamageMultiplier = 0.7f;

    private readonly List<AllyController> members = new(Capacity);
    private readonly HashSet<AllyDefinition> recruited = new();

    public Transform Player => playerHealth.transform;
    public Health PlayerHealth => playerHealth;
    public float FormationRadius => formationRadius;
    public float LeashRadius => leashRadius;
    public float RescueRadius => rescueRadius;
    public float RescueDuration => rescueDuration;
    public IReadOnlyList<AllyController> Members => members;
    public AllyController Selected { get; private set; }
    public AllyController CommandTarget { get; private set; }
    public SquadCommand CurrentCommand { get; private set; }
    public Vector3 CommandPosition { get; private set; }
    public float ChargeRadius => chargeRadius;
    public float DefendRadius => defendRadius;
    public float DefendDamageMultiplier => defendDamageMultiplier;
    internal int NavigationVersion { get; private set; }

    internal void RefreshNavigation()
    {
        NavigationVersion++;
    }

    internal AnimationClip GetIdleClip(GameObject visual)
        => visual.name == "Barbarian_Large" ? largeIdleClip : mediumIdleClip;

    internal bool HasRecruited(AllyDefinition ally) => recruited.Contains(ally);

    internal void RemoveMember(AllyController ally)
    {
        if (ally == null || !members.Remove(ally))
            return;

        if (Selected == ally)
            Selected = null;
        if (CommandTarget == ally)
            CommandTarget = null;
        ally.gameObject.SetActive(false);
        Destroy(ally.gameObject);
        RefreshSelection();
    }

    public bool TryRecruit(AllyDefinition definition, Vector3 position)
    {
        if (members.Count >= Capacity || definition == null || playerHealth == null)
            return false;

        GameObject member = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        member.SetActive(false);
        member.name = definition.displayName;
        member.transform.position = position;
        Collider meshCollider = member.GetComponent<Collider>();
        meshCollider.enabled = false;
        Destroy(meshCollider);
        if (allyMaterial != null)
            member.GetComponent<Renderer>().sharedMaterial = allyMaterial;
        Transform weapon = null;
        if (definition.visualPrefab != null)
        {
            GameObject visual = Instantiate(definition.visualPrefab, member.transform, false);
            foreach (Collider collider in visual.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            visual.transform.SetLocalPositionAndRotation(Vector3.down, Quaternion.identity);
            weapon = CharacterEquipment.Attach(visual, definition.rightHand, definition.leftHand);
            bool usesLargeRig = definition.visualPrefab.name == "Barbarian_Large";
            CharacterLocomotion.Attach(visual, GetIdleClip(definition.visualPrefab),
                usesLargeRig ? largeRunClip : mediumRunClip, definition.attackClip, definition.aimClip);
            member.GetComponent<Renderer>().enabled = false;
        }

        AllyController ally = member.AddComponent<AllyController>();
        ally.Initialize(this, definition, members.Count, allyMaterial, weapon);
        members.Add(ally);
        recruited.Add(definition);
        member.SetActive(true);
        ally.ApplyCommand(CurrentCommand, CommandPosition);
        IgnorePartyCollisions(ally);
        RefreshSelection();
        return true;
    }

    public bool SetCommand(SquadCommand command, Vector3 position)
    {
        if (command != SquadCommand.Charge && command != SquadCommand.Defend && command != SquadCommand.Return)
            return false;
        if (CommandTarget != null)
        {
            if (!CommandTarget.Health.IsAlive)
                return false;

            CommandTarget.ApplyCommand(command, position);
            return true;
        }

        if (Selected == null || !Selected.Health.IsAlive)
            return false;

        CommandPosition = position;
        CurrentCommand = command == SquadCommand.Return ? SquadCommand.Follow : command;
        foreach (AllyController member in members)
            member.ApplyCommand(command, position);
        return true;
    }

    public void IgnorePartyCollisions(AllyController ally)
    {
        foreach (AllyController member in members)
        {
            if (member != ally && member.Motor.enabled)
                Physics.IgnoreCollision(ally.Motor, member.Motor);
        }
    }

    public void RegroupAt(Vector3 position, Quaternion orientation)
    {
        CurrentCommand = SquadCommand.Follow;
        CommandPosition = position;
        int wallLayers = LayerMask.GetMask("Wall");
        for (int index = 0; index < members.Count; index++)
        {
            AllyController member = members[index];
            Vector3 offset = new(index % 2 == 0 ? -1.25f : 1.25f, 0f, 0.45f + index / 2 * 1.2f);
            member.Motor.enabled = false;
            Vector3 regroup = position + orientation * offset;
            if (CharacterWallClearance.Overlaps(member.Motor, regroup, wallLayers))
                regroup = position + orientation * Vector3.Project(offset, Vector3.forward);
            if (CharacterWallClearance.Overlaps(member.Motor, regroup, wallLayers))
                regroup = position;
            member.transform.position = regroup;
            member.Motor.enabled = member.Health.IsAlive;
            member.ApplyCommand(SquadCommand.Follow, position);
        }

        foreach (AllyController member in members)
        {
            if (member.Motor.enabled)
                IgnorePartyCollisions(member);
        }
    }

    public void RefreshSelection()
    {
        if (Selected != null && Selected.Health.IsAlive)
            return;

        Selected = members.Find(member => member.Health.IsAlive);
    }

    public bool IsPointerOverHud(Vector2 screenPosition)
    {
        Vector2 pointer = new(screenPosition.x, Screen.height - screenPosition.y);
        for (int index = 0; index < members.Count; index++)
        {
            if (CardRect(index).Contains(pointer))
                return true;
        }
        return false;
    }

    private void Update()
    {
        if (Time.timeScale == 0f)
            return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.digit0Key.wasPressedThisFrame || keyboard.numpad0Key.wasPressedThisFrame)
                CommandTarget = null;
            if (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame)
                SelectCommandTarget(0);
            if (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame)
                SelectCommandTarget(1);
            if (keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame)
                SelectCommandTarget(2);
            if (keyboard.digit4Key.wasPressedThisFrame || keyboard.numpad4Key.wasPressedThisFrame)
                SelectCommandTarget(3);
            if (keyboard.digit5Key.wasPressedThisFrame || keyboard.numpad5Key.wasPressedThisFrame)
                SelectCommandTarget(4);
            if (keyboard.digit6Key.wasPressedThisFrame || keyboard.numpad6Key.wasPressedThisFrame)
                SelectCommandTarget(5);
            if (keyboard.digit7Key.wasPressedThisFrame || keyboard.numpad7Key.wasPressedThisFrame)
                SelectCommandTarget(6);
            if (keyboard.digit8Key.wasPressedThisFrame || keyboard.numpad8Key.wasPressedThisFrame)
                SelectCommandTarget(7);
        }

        Mouse mouse = Mouse.current;
        CameraFollow orbitCamera = gameplayCamera != null ? gameplayCamera.GetComponent<CameraFollow>() : null;
        if (mouse == null || (orbitCamera != null ? !orbitCamera.SelectClicked : !mouse.rightButton.wasPressedThisFrame))
            return;

        Vector2 screenPosition = mouse.position.ReadValue();
        Vector2 pointer = new(screenPosition.x, Screen.height - screenPosition.y);
        for (int index = 0; index < members.Count; index++)
        {
            if (CardRect(index).Contains(pointer))
            {
                if (members[index].Health.IsAlive)
                    Selected = members[index];
                return;
            }
        }

        if (gameplayCamera == null)
            return;

        Ray ray = gameplayCamera.ScreenPointToRay(screenPosition);
        if (Physics.Raycast(ray, out RaycastHit hit, gameplayCamera.farClipPlane, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore)
            && hit.collider.TryGetComponent(out AllyController ally) && ally.Health.IsAlive)
            Selected = ally;
    }

    private void SelectCommandTarget(int index)
    {
        if (index >= members.Count)
            return;

        CommandTarget = members[index];
        if (CommandTarget.Health.IsAlive)
            Selected = CommandTarget;
    }

    private void OnGUI()
    {
        if (GameManager.HidesGameplayHud)
            return;

        for (int index = 0; index < members.Count; index++)
        {
            AllyController ally = members[index];
            Rect card = CardRect(index);
            Color accent = ally.Health.IsAlive ? ally.Color : new Color(1f, 0.46f, 0.38f);
            Fill(card, ally == CommandTarget ? Color.white
                : ally == Selected ? accent : new Color(0.21f, 0.36f, 0.43f));
            Fill(new Rect(card.x + 1f, card.y + 1f, card.width - 2f, card.height - 2f),
                new Color(0.03f, 0.09f, 0.13f, 0.95f));
            Fill(new Rect(card.x + 7f, card.y + 8f, 6f, 23f), accent);
            GUI.Label(new Rect(card.x + 19f, card.y + 3f, card.width - 19f, 22f),
                $"{ally.RescueNumber} {ally.DisplayName}");
            string status = ally.Health.IsAlive
                ? $"{ally.Health.CurrentHealth:0}/{ally.Health.MaxHealth:0} HP"
                : ally.RescueProgress > 0f ? $"REVIVE {ally.RescueProgress:P0}" : "DOWNED";
            GUI.Label(new Rect(card.x + 19f, card.y + 21f, 108f, 20f), status);
            GUI.Label(new Rect(card.x + 7f, card.y + 37f, card.width - 14f, 20f), ally.CurrentCommand.ToString());
            float progress = ally.Health.IsAlive ? ally.Health.CurrentHealth / ally.Health.MaxHealth : ally.RescueProgress;
            Fill(new Rect(card.x + 7f, card.y + 57f, Mathf.Max(0f, card.width - 14f) * progress, 3f), accent);
            DrawWorldStatus(ally);
        }
    }

    private void DrawWorldStatus(AllyController ally)
    {
        if (gameplayCamera == null || (ally != Selected && ally != CommandTarget && ally.Health.IsAlive))
            return;

        Vector3 pin = gameplayCamera.WorldToScreenPoint(ally.transform.position + Vector3.up * 1.3f);
        if (pin.z <= 0f)
            return;

        string status = ally.Health.IsAlive ? "▼" : "DOWN";
        GUI.Label(new Rect(pin.x - 16f, Screen.height - pin.y - 14f, 48f, 20f), status);
    }

    private Rect CardRect(int index)
    {
        float width = Mathf.Min(CardWidth, (Screen.width - (Capacity + 1) * CardGap) / Capacity);
        float skillBarHeight = playerHealth != null && playerHealth.TryGetComponent(out PlayerSkillBar skillBar)
            && skillBar.isActiveAndEnabled ? PlayerSkillBar.ReservedHeight : 0f;
        return new Rect(CardGap + index * (width + CardGap), Screen.height - CardHeight - CardGap - skillBarHeight,
            width, CardHeight);
    }

    private static void Fill(Rect area, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = previous;
    }
}
