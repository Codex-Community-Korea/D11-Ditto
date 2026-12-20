using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public sealed class GameManager : MonoBehaviour
{
    public enum RunState { Playing, Paused, AugmentSelection, Won, Lost, Roster, Title, Opening }

    [SerializeField] private Health player;
    [SerializeField] private CommandController commands;
    [SerializeField, Min(0.01f)] private float titleFadeDuration = 0.75f;

    private const float LogoFade = 0.45f;
    private const float LogoHold = 1f;
    private const float LogoSpan = LogoHold + LogoFade * 2f;
    private const float LogoGap = 0.15f;
    private const float TableauStart = LogoSpan * 2f + LogoGap;
    private const float TableauFade = 0.55f;
    private static GameManager current;
    private static bool skipTitleOnRestart;
    private Texture2D teamLogo;
    private Texture2D dungeonLogo;
    private GUIStyle titlePrompt;
    private float titleStartedAt = -1f;
    private bool tableauPrepared;
    private bool titleFading;
    private float titleFadeStartedAt;
    private OpeningCutscene opening;
    internal static bool HidesGameplayHud => current != null
        && (current.State == RunState.AugmentSelection || current.State == RunState.Roster
            || current.State == RunState.Title || current.State == RunState.Opening);
    public RunState State { get; private set; }

    private void Awake()
    {
        bool showTitle = !skipTitleOnRestart;
        skipTitleOnRestart = false;
        if (showTitle)
        {
            teamLogo = Resources.Load<Texture2D>("TeamDittoLogo");
            dungeonLogo = Resources.Load<Texture2D>("DungeonAssembleLogo");
        }
        SetState(showTitle ? RunState.Title : RunState.Playing);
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
            UpdateTitle(keyboard);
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

    private void UpdateTitle(Keyboard keyboard)
    {
        float now = Time.unscaledTime;
        if (titleStartedAt < 0f)
            titleStartedAt = now;
        float elapsed = now - titleStartedAt;
        if (!tableauPrepared && elapsed >= TableauStart - LogoFade)
        {
            tableauPrepared = true;
            if (opening != null)
                opening.Prepare();
        }
        if (opening != null && opening.IsPrepared)
            opening.UpdateTitleTableau(Mathf.Max(0f, elapsed - TableauStart));

        if (titleFading && now - titleFadeStartedAt >= titleFadeDuration)
        {
            if (opening != null && opening.IsPrepared)
            {
                opening.Begin();
                SetState(RunState.Opening);
            }
            else
                SetState(RunState.Playing);
            return;
        }
        if (!titleFading && elapsed >= TableauStart + TableauFade && keyboard != null && keyboard.anyKey.wasPressedThisFrame)
        {
            titleFading = true;
            titleFadeStartedAt = now;
        }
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
        Rect screen = new(0f, 0f, Screen.width, Screen.height);
        float elapsed = titleStartedAt < 0f ? 0f : Time.unscaledTime - titleStartedAt;
        Color previous = GUI.color;
        if (elapsed < TableauStart)
        {
            GUI.color = Color.white;
            GUI.DrawTexture(screen, Texture2D.blackTexture);
            DrawLogo(screen, teamLogo, elapsed);
            DrawLogo(screen, dungeonLogo, elapsed - LogoSpan - LogoGap);
        }
        else
        {
            float reveal = Mathf.SmoothStep(0f, 1f, (elapsed - TableauStart) / TableauFade);
            float cover = titleFading
                ? Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - titleFadeStartedAt) / titleFadeDuration)
                : 1f - reveal;
            float backgroundOpacity = opening != null && opening.IsPrepared ? cover : 1f;
            GUI.color = new Color(1f, 1f, 1f, backgroundOpacity);
            GUI.DrawTexture(screen, Texture2D.blackTexture);

            titlePrompt ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold
            };
            titlePrompt.fontSize = Mathf.Clamp(Mathf.RoundToInt(screen.height * 0.029f), 14, 32);
            GUI.color = new Color(1f, 1f, 1f, reveal * (1f - cover));
            Rect prompt = new(0f, screen.height * 0.86f, screen.width, screen.height * 0.085f);
            titlePrompt.normal.textColor = Color.black;
            GUI.Label(new Rect(prompt.x + 1f, prompt.y + 2f, prompt.width, prompt.height), "PRESS ANY KEY TO START", titlePrompt);
            titlePrompt.normal.textColor = Color.white;
            GUI.Label(prompt, "PRESS ANY KEY TO START", titlePrompt);
        }
        GUI.color = previous;
    }

    private static void DrawLogo(Rect screen, Texture2D logo, float elapsed)
    {
        if (logo == null || elapsed <= 0f || elapsed >= LogoSpan)
            return;

        float opacity = Mathf.SmoothStep(0f, 1f, Mathf.Min(elapsed, LogoSpan - elapsed) / LogoFade);
        GUI.color = new Color(1f, 1f, 1f, opacity);
        GUI.DrawTexture(screen, logo, ScaleMode.ScaleToFit);
    }
}
