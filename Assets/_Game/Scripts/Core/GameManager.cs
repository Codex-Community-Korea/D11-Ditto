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
    private Texture2D clearArtwork;
    private Texture2D failedArtwork;
    private GUIStyle titlePrompt;
    private float titleElapsed;
    private bool titleFrameDrawn;
    private Camera titleCamera;
    private int titleCameraMask;
    private CameraClearFlags titleCameraClearFlags;
    private Color titleCameraBackground;
    private bool tableauPrepared;
    private bool titleFading;
    private float titleFadeStartedAt;
    private OpeningCutscene opening;
    private float resultStartedAt;
    internal static bool HidesGameplayHud => current != null
        && (current.State == RunState.AugmentSelection || current.State == RunState.Roster
            || current.State == RunState.Title || current.State == RunState.Opening
            || current.State == RunState.Won || current.State == RunState.Lost);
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
        RestoreTitleCamera();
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
        if (State == RunState.Won || State == RunState.Lost)
        {
            float elapsed = Time.unscaledTime - resultStartedAt;
            if (State == RunState.Won && opening != null)
                opening.UpdateVictory(elapsed);
            if (elapsed >= 1.2f && keyboard != null && keyboard.enterKey.wasPressedThisFrame)
                Restart();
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
        if (!tableauPrepared && titleCamera == null && player.TryGetComponent(out PlayerController controller))
        {
            titleCamera = controller.GameplayCamera;
            if (titleCamera != null)
            {
                titleCameraMask = titleCamera.cullingMask;
                titleCameraClearFlags = titleCamera.clearFlags;
                titleCameraBackground = titleCamera.backgroundColor;
                titleCamera.cullingMask = 0;
                titleCamera.clearFlags = CameraClearFlags.SolidColor;
                titleCamera.backgroundColor = Color.black;
            }
        }
        if (titleFrameDrawn)
        {
            titleElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.075f);
            titleFrameDrawn = false;
        }
        if (!tableauPrepared && titleElapsed >= TableauStart)
        {
            tableauPrepared = true;
            RestoreTitleCamera();
            if (opening != null)
                opening.Prepare();
        }
        if (opening != null && opening.IsPrepared)
            opening.UpdateTitleTableau(Mathf.Max(0f, titleElapsed - TableauStart));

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
        if (!titleFading && titleElapsed >= TableauStart + TableauFade && keyboard != null && keyboard.anyKey.wasPressedThisFrame)
        {
            titleFading = true;
            titleFadeStartedAt = now;
        }
    }

    private void RestoreTitleCamera()
    {
        if (titleCamera == null)
            return;

        titleCamera.cullingMask = titleCameraMask;
        titleCamera.clearFlags = titleCameraClearFlags;
        titleCamera.backgroundColor = titleCameraBackground;
        titleCamera = null;
    }

    internal void SetOpening(OpeningCutscene cutscene)
    {
        opening = cutscene;
    }

#if UNITY_EDITOR
    internal void StartBossRecording()
    {
        RestoreTitleCamera();
        SetState(RunState.Playing);
    }
#endif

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
        {
            SetState(RunState.Won);
            resultStartedAt = Time.unscaledTime;
            clearArtwork = Resources.Load<Texture2D>("DungeonClear");
            if (opening != null)
                opening.PrepareVictory();
        }
    }

    private void Lose(Health source)
    {
        if (State == RunState.Won || State == RunState.Lost)
            return;

        SetState(RunState.Lost);
        resultStartedAt = Time.unscaledTime;
        failedArtwork = Resources.Load<Texture2D>("DungeonFailed");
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
        if (State == RunState.Won || State == RunState.Lost)
        {
            DrawResult();
            return;
        }

        if (State == RunState.Playing || State == RunState.AugmentSelection || State == RunState.Roster)
            return;

        Rect panel = new((Screen.width - 260f) * 0.5f, (Screen.height - 138f) * 0.5f, 260f, 138f);
        GUI.Box(panel, "PAUSED");
        if (State == RunState.Paused && GUI.Button(new Rect(panel.x + 25f, panel.y + 37f, 210f, 32f), "Resume"))
            SetState(RunState.Playing);
        if (GUI.Button(new Rect(panel.x + 25f, panel.y + 86f, 210f, 32f), "Restart"))
            Restart();
    }

    private void Restart()
    {
        skipTitleOnRestart = true;
        Time.timeScale = 1f;
        SceneManager.LoadScene(gameObject.scene.buildIndex);
    }

    private void DrawResult()
    {
        if (Event.current.type != EventType.Repaint)
            return;

        const float fadeDuration = 0.78f;
        float elapsed = Time.unscaledTime - resultStartedAt;
        float transition = Mathf.SmoothStep(0f, 1f, elapsed / fadeDuration);
        bool won = State == RunState.Won;
        bool dancing = won && opening != null && opening.IsPrepared;
        Rect screen = new(0f, 0f, Screen.width, Screen.height);
        Color previous = GUI.color;
        int previousDepth = GUI.depth;
        GUI.depth = -100;
        float cover = dancing ? 1f - transition : won ? 1f : transition;
        GUI.color = new Color(0f, 0f, 0f, cover);
        GUI.DrawTexture(screen, Texture2D.whiteTexture);

        Texture2D artwork = won ? clearArtwork : failedArtwork;
        float logoStart = won ? 0.22f : fadeDuration;
        if (artwork != null && elapsed >= logoStart)
        {
            float opacity = Mathf.SmoothStep(0f, 1f, (elapsed - logoStart) / 0.5f);
            GUI.color = new Color(1f, 1f, 1f, opacity);
            Rect bounds = dancing
                ? new Rect(screen.width * 0.60f, screen.height * 0.27f, screen.width * 0.37f, screen.height * 0.45f)
                : new Rect(screen.width * 0.19f, screen.height * 0.27f, screen.width * 0.62f, screen.height * 0.46f);
            GUI.DrawTexture(bounds, artwork, ScaleMode.ScaleToFit, true);
        }
        GUI.color = previous;
        GUI.depth = previousDepth;
    }

    private void DrawTitle()
    {
        if (Event.current.type != EventType.Repaint)
            return;

        Rect screen = new(0f, 0f, Screen.width, Screen.height);
        float elapsed = titleElapsed;
        Color previous = GUI.color;
        int previousDepth = GUI.depth;
        GUI.depth = -100;
        if (elapsed < TableauStart)
        {
            GUI.color = Color.black;
            GUI.DrawTexture(screen, Texture2D.whiteTexture, ScaleMode.StretchToFill, false);
            DrawLogo(screen, teamLogo, elapsed, 1f);
            DrawLogo(screen, dungeonLogo, elapsed - LogoSpan - LogoGap, 0.70f);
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
        GUI.depth = previousDepth;
        titleFrameDrawn = true;
    }

    private static void DrawLogo(Rect screen, Texture2D logo, float elapsed, float scale)
    {
        if (logo == null || elapsed <= 0f || elapsed >= LogoSpan)
            return;

        float opacity = Mathf.SmoothStep(0f, 1f, Mathf.Min(elapsed, LogoSpan - elapsed) / LogoFade);
        GUI.color = new Color(1f, 1f, 1f, opacity);
        Vector2 size = screen.size * scale;
        GUI.DrawTexture(new Rect(screen.center - size * 0.5f, size), logo, ScaleMode.ScaleToFit);
    }
}
