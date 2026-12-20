using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public sealed class GameManager : MonoBehaviour
{
    public enum RunState { Playing, Paused, AugmentSelection, Won, Lost, Roster, Title, Opening }

    [SerializeField] private Health player;
    [SerializeField] private CommandController commands;
    [SerializeField, Min(0.01f)] private float titleFadeDuration = 0.75f;

    private static GameManager current;
    private static bool skipTitleOnRestart;
    private Texture2D titleImage;
    private GUIStyle titlePrompt;
    private bool titleFading;
    private float titleFadeStartedAt;
    private OpeningCutscene opening;
    internal static bool HidesGameplayHud => current != null
        && (current.State == RunState.AugmentSelection || current.State == RunState.Roster
            || current.State == RunState.Title || current.State == RunState.Opening);
    public RunState State { get; private set; }

    private void Awake()
    {
        if (!skipTitleOnRestart)
            titleImage = Resources.Load<Texture2D>("DungeonTitleScreen");
        skipTitleOnRestart = false;
        SetState(titleImage != null ? RunState.Title : RunState.Playing);
    }

    private void OnEnable()
    {
        current = this;
        player.Died += Lose;
    }

    private void OnDisable()
    {
        if (current == this)
            current = null;
        player.Died -= Lose;
        Time.timeScale = 1f;
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (State == RunState.Title)
        {
            if (titleFading && Time.unscaledTime - titleFadeStartedAt >= titleFadeDuration)
            {
                if (opening != null && opening.IsPrepared)
                {
                    opening.Begin();
                    SetState(RunState.Opening);
                }
                else
                    SetState(RunState.Playing);
            }
            else if (!titleFading && keyboard != null && keyboard.anyKey.wasPressedThisFrame)
            {
                titleFading = true;
                titleFadeStartedAt = Time.unscaledTime;
                if (opening != null)
                    opening.Prepare();
            }
            return;
        }
        if (State == RunState.Opening)
        {
            if (opening == null || !opening.Advance())
                SetState(RunState.Playing);
            return;
        }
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

    internal void SetOpening(OpeningCutscene cutscene)
    {
        opening = cutscene;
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
        if (State == RunState.Opening)
        {
            if (opening != null)
                opening.DrawFade();
            return;
        }

        if (State == RunState.Title)
        {
            DrawTitle();
            return;
        }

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
            skipTitleOnRestart = true;
            Time.timeScale = 1f;
            SceneManager.LoadScene(gameObject.scene.buildIndex);
        }
    }

    private void DrawTitle()
    {
        float opacity = titleFading
            ? 1f - Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - titleFadeStartedAt) / titleFadeDuration)
            : 1f;
        Rect screen = new(0f, 0f, Screen.width, Screen.height);
        float scale = Mathf.Min(screen.width / titleImage.width, screen.height / titleImage.height);
        Vector2 size = new(titleImage.width * scale, titleImage.height * scale);
        Rect artwork = new(screen.center - size * 0.5f, size);
        Color previous = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, opacity);
        GUI.DrawTexture(screen, Texture2D.blackTexture);
        GUI.DrawTexture(artwork, titleImage);

        titlePrompt ??= new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold
        };
        titlePrompt.normal.textColor = Color.white;
        titlePrompt.fontSize = Mathf.Clamp(Mathf.RoundToInt(size.y * 0.028f), 14, 30);
        Rect prompt = new(artwork.x, artwork.yMax - size.y * 0.12f, size.x, size.y * 0.08f);
        GUI.Label(prompt, "PRESS ANY KEY TO START", titlePrompt);
        GUI.color = previous;
    }
}
