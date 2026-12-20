using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public sealed class GameManager : MonoBehaviour
{
    public enum RunState { Playing, Paused, AugmentSelection, Won, Lost, Roster }

    [SerializeField] private Health player;
    [SerializeField] private CommandController commands;

    public RunState State { get; private set; }

    private void Awake()
    {
        SetState(RunState.Playing);
    }

    private void OnEnable()
    {
        player.Died += Lose;
    }

    private void OnDisable()
    {
        player.Died -= Lose;
        Time.timeScale = 1f;
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (keyboard.tabKey.wasPressedThisFrame)
        {
            if (State == RunState.Roster)
                SetState(RunState.Playing);
            else if (State == RunState.Playing && (commands == null || !commands.BlocksCombatInput))
                SetState(RunState.Roster);
            return;
        }

        if (!keyboard.escapeKey.wasPressedThisFrame)
            return;

        if (State == RunState.Roster)
        {
            SetState(RunState.Playing);
            return;
        }

        if (State == RunState.Paused)
            SetState(RunState.Playing);
        else if (State == RunState.Playing && (commands == null || !commands.BlocksCombatInput))
            SetState(RunState.Paused);
    }

    public bool BeginAugmentSelection()
    {
        if (State != RunState.Playing)
            return false;

        SetState(RunState.AugmentSelection);
        return true;
    }

    public void EndAugmentSelection()
    {
        if (State == RunState.AugmentSelection)
            SetState(RunState.Playing);
    }

    public void Win()
    {
        if (State == RunState.Playing && player.IsAlive)
            SetState(RunState.Won);
    }

    private void Lose(Health source)
    {
        if (State != RunState.Won)
            SetState(RunState.Lost);
    }

    private void SetState(RunState state)
    {
        State = state;
        Time.timeScale = state == RunState.Playing ? 1f : 0f;
    }

    private void OnGUI()
    {
        if (State == RunState.Playing || State == RunState.AugmentSelection || State == RunState.Roster)
            return;

        Rect panel = new((Screen.width - 260f) * 0.5f, (Screen.height - 138f) * 0.5f, 260f, 138f);
        string title = State == RunState.Won ? "DUNGEON ESCAPED"
            : State == RunState.Lost ? "RUN FAILED" : "PAUSED";
        GUI.Box(panel, title);
        if (State == RunState.Paused && GUI.Button(new Rect(panel.x + 25f, panel.y + 37f, 210f, 32f), "Resume"))
            SetState(RunState.Playing);
        if (GUI.Button(new Rect(panel.x + 25f, panel.y + 86f, 210f, 32f), "Restart"))
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(gameObject.scene.buildIndex);
        }
    }
}
