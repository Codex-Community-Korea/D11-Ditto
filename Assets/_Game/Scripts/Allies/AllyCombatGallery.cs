using UnityEngine;
using UnityEngine.InputSystem;

public sealed class AllyCombatGallery : MonoBehaviour
{
    [SerializeField] private PartyManager party;
    [SerializeField] private Health enemyTemplate;
    [SerializeField] private Prison[] allyTemplates;
    [SerializeField] private Vector3 allyStart = new(0f, 1f, -1.8f);
    [SerializeField] private Vector3 enemyPosition = new(0f, 1f, 3f);

    private Health enemy;
    private AllyController fighter;
    private int selected;

    private void Start()
    {
        if (party == null || enemyTemplate == null || allyTemplates == null || allyTemplates.Length == 0)
            return;

        enemy = Instantiate(enemyTemplate, enemyPosition, Quaternion.Euler(0f, 180f, 0f), transform);
        enemy.name = "Training Skeleton";
        if (enemy.TryGetComponent(out EnemyController ai))
            ai.enabled = false;
        enemy.EnableUnlimitedHealth();
        enemy.gameObject.SetActive(true);
        Select(0);
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (enemy == null || keyboard == null)
            return;

        if (keyboard.commaKey.wasPressedThisFrame || keyboard.leftArrowKey.wasPressedThisFrame)
            Select(selected - 1);
        else if (keyboard.periodKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame)
            Select(selected + 1);
    }

    private void Select(int index)
    {
        selected = (index + allyTemplates.Length) % allyTemplates.Length;
        party.RemoveMember(fighter);
        fighter = null;
        Prison template = allyTemplates[selected];
        if (template != null && party.TryRecruit(template.Ally, allyStart))
            fighter = party.Members[party.Members.Count - 1];
    }

    private void OnGUI()
    {
        if (enemy == null)
            return;

        Rect panel = new((Screen.width - 390f) * 0.5f, 14f, 390f, 93f);
        GUILayout.BeginArea(panel, GUI.skin.box);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("<", GUILayout.Width(42f)))
            Select(selected - 1);
        GUILayout.FlexibleSpace();
        GUILayout.Label($"{selected + 1}/{allyTemplates.Length}   {fighter?.DisplayName}");
        GUILayout.FlexibleSpace();
        if (GUILayout.Button(">", GUILayout.Width(42f)))
            Select(selected + 1);
        GUILayout.EndHorizontal();
        GUILayout.Label("Training Skeleton    HP ∞");
        GUILayout.BeginHorizontal();
        if (fighter != null && GUILayout.Button("Charge"))
            fighter.ApplyCommand(SquadCommand.Charge, enemyPosition - Vector3.forward * 1.75f);
        if (fighter != null && GUILayout.Button("Defend"))
            fighter.ApplyCommand(SquadCommand.Defend, allyStart);
        if (fighter != null && GUILayout.Button("Follow"))
            fighter.ApplyCommand(SquadCommand.Follow, allyStart);
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }
}
