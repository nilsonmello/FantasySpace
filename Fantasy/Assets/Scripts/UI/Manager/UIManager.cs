using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using System;
using System.Collections;

public class UIManager : Singleton<UIManager>
{
    [Header("Canvas")]
    public Canvas mainCanvas;
    public Canvas pauseCanvas;
    public Canvas configCanvas;

    [Header("Video Background")]
    public GameObject videoBackgroundCanvas;

    [Header("Panels")]
    public GameObject mainPanel;
    public GameObject playPanel;
    public GameObject creditsPanel;
    public GameObject confirmQuitPanel;

    [Header("First Selection")]
    public GameObject firstButtonMainMenu;
    public GameObject firstButtonOptions;
    public GameObject firstButtonCredits;
    public GameObject firstButtonQuit;

    [Header("End Screen")]
    public Canvas endScreenCanvas;
    public GameObject firstButtonEndScreen;

    [Header("Game Over")]
    public Canvas gameOverCanvas;
    public GameOverPanelController gameOverPanelController;
    
    public float gameOverFadeDuration = 0.25f;
    public bool isGameOver { get; private set; }

    [Header("Loading Screen")]
    public GameObject loadingScreen;
    public float loadingDuration = 2f;
    public int firstLevelBuildIndex = 1;
    public bool isLoadingNextScene { get; private set; }
    private LoadingScreenController loadingController;

    [Header("Controllers")]
    public PausePanelController pausePanelController;
    public ConfigPanelController configPanelController;

    [Header("Input")]
    public InputActionAsset inputActions;
    private InputAction pauseAction;
    public bool paused = false;

    [Header("Cutscene")]
    public CutsceneData introCutscene;
    public Action onCutsceneFinished;

    [Header("Skip Intro")]
    public GameObject skipIntroButton;
    private bool introPlaying;

    [Header("Music")]
    [SerializeField] private string menuMusic = "OST_Menu";
    [SerializeField] private string gameMusic = "OST_Background";

    [Header("Smart Input Tracking")]
    public bool isUsingMouse = false;
    public GameObject lastSelectedButton;
    private GameObject lastSelectedMainMenu;

    private bool introRunning;

    private bool openCreditsOnMenu;

    protected override void Awake()
    {
        base.Awake();

        ToggleCanvas(mainCanvas, true);
        ToggleCanvas(pauseCanvas, false);
        ToggleCanvas(gameOverCanvas, false);
        if (loadingScreen != null) loadingController = loadingScreen.GetComponent<LoadingScreenController>();
        HideLoading();
        TurOffPanels();

        if (skipIntroButton != null)
        {
            var skipButton = skipIntroButton.GetComponent<UnityEngine.UI.Button>();
            if (skipButton != null) skipButton.onClick.AddListener(SkipIntro);
            skipIntroButton.SetActive(false);
        }

        if (inputActions != null)
        {
            pauseAction = inputActions.FindAction("Pause");
        }

        UpdateVideoBackground();
    }

    void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;

        if (pauseAction == null) return;
        pauseAction.Enable();
        pauseAction.performed += OnPausePerformed;
    }

    void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;

        if (pauseAction == null) return;
        pauseAction.performed -= OnPausePerformed;
        pauseAction.Disable();
    }

    void Update()
    {
        if (EventSystem.current == null) return;

        if (EventSystem.current.currentSelectedGameObject != null)
        {
            lastSelectedButton = EventSystem.current.currentSelectedGameObject;
        }

        if (Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 1f)
        {
            if (!isUsingMouse) isUsingMouse = true;
        }
        else if ((Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) || 
                 (Gamepad.current != null && (Gamepad.current.dpad.ReadValue() != Vector2.zero || Gamepad.current.leftStick.ReadValue().sqrMagnitude > 0.5f)))
        {
            if (isUsingMouse)
            {
                isUsingMouse = false;
                
                if (lastSelectedButton != null && lastSelectedButton.activeInHierarchy)
                {
                    EventSystem.current.SetSelectedGameObject(lastSelectedButton);
                }
            }
        }

        if (mainCanvas.gameObject.activeInHierarchy && !paused)
        {
            var cancelAction = inputActions.FindAction("UI/Cancel");
            if (cancelAction != null && cancelAction.WasPressedThisFrame())
            {
                if (creditsPanel.activeSelf || confirmQuitPanel.activeSelf) ReturnToMenu();
            }
        }
    }

    private void LateUpdate()
    {
        UpdateVideoBackground();
    }

    private void UpdateVideoBackground()
    {
        if (videoBackgroundCanvas == null) return;

        bool show = IsCanvasActive(mainCanvas)
                 || IsCanvasActive(pauseCanvas)
                 || IsCanvasActive(configCanvas)
                 || IsCanvasActive(gameOverCanvas)
                 || IsCanvasActive(endScreenCanvas);

        if (videoBackgroundCanvas.activeSelf != show)
            videoBackgroundCanvas.SetActive(show);
    }

    private static bool IsCanvasActive(Canvas canvas)
    {
        return canvas != null && canvas.gameObject.activeInHierarchy;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Time.timeScale = 1f;

        if (SceneManager.GetActiveScene().name == "MainMenu")
        {
            introRunning = false;
            SoundManager.Instance.PlayMusic(menuMusic);
            ToggleCanvas(mainCanvas, true);

            if (openCreditsOnMenu)
            {
                openCreditsOnMenu = false;
                ShowCreditsPanelImmediate();
            }
            else
            {
                ShowMainPanelImmediate();
            }
            return;
        }

        if (SceneManager.GetActiveScene().name == "Agradecimentos")
        {
            ShowEndScreen();
            return;
        }

        ToggleCanvas(mainCanvas, false);

        if (!introRunning)
            SoundManager.Instance.PlayMusic(gameMusic);
    }

    private void SetFocusToButton(GameObject targetButton)
    {
        if (EventSystem.current == null) return;
        
        EventSystem.current.SetSelectedGameObject(null);
        
        if (!isUsingMouse)
        {
            EventSystem.current.SetSelectedGameObject(targetButton);
        }
        
        lastSelectedButton = targetButton; 
    }

    private void OnPausePerformed(InputAction.CallbackContext ctx)
    {
        if (mainCanvas.gameObject.activeInHierarchy || isGameOver || isLoadingNextScene) return;
        SetPause(!paused);
    }

    private void SetPause(bool value)
    {
        bool wasPaused = paused;
        paused = value;
        Time.timeScale = paused ? 0 : 1;
        ToggleCanvas(pauseCanvas, paused);

        if (paused)
        {
            SoundManager.Instance.PauseAllSounds();
        }
        else
        {
            SoundManager.Instance.ResumeAllSounds();
        }

        if (inputActions != null)
        {
            var playerMap = inputActions.FindActionMap("Player");
            if (playerMap != null)
            {
                if (paused) playerMap.Disable();
                else playerMap.Enable();
            }
        }

        if (CutsceneVideoManager.Instance.IsPlaying)
        {
            if (paused) CutsceneVideoManager.Instance.PauseVideo();
            else CutsceneVideoManager.Instance.ResumeVideo();
        }

        if (paused && !wasPaused) pausePanelController.ShowMain();
        else if (!paused) configCanvas.gameObject.SetActive(false);
    }

    private void ResetPause()
    {
        isGameOver = false;
        ToggleCanvas(gameOverCanvas, false);
        SetPause(false);
    }

    public void Resume()
    {
        SetPause(false);
    }

    public void ToggleCanvas(Canvas canvas, bool active)
    {
        canvas.gameObject.SetActive(active);
    }

    public void StartGame()
    {
        if (isLoadingNextScene) return;
        isLoadingNextScene = true;

        bool hasIntro = introCutscene != null
                     && introCutscene.clips != null
                     && introCutscene.clips.Length > 0;

        if (!hasIntro)
        {
            PlayWithLoading(0, StartGameAfterLoading, hideMenu: true);
            return;
        }

        PlayIntroThenLoading();
    }

    private void PlayIntroThenLoading()
    {
        TransitionManager.Instance.PlayPanelTransitionAsync(
            onReady =>
            {
                lastSelectedMainMenu = null;
                ToggleCanvas(mainCanvas, false);

                SoundManager.Instance.StopAllSounds();
                CutsceneVideoManager.Instance.PlayImmediateAsync(introCutscene, onReady, OnIntroCutsceneFinished);

                introPlaying = true;
                ShowSkipButton();

                isLoadingNextScene = false;
            },
            CutsceneVideoManager.Instance.cutsceneTransitionDuration,
            3f
        );
    }

    private void OnIntroCutsceneFinished()
    {
        if (!introPlaying) return;
        introPlaying = false;
        HideSkipButton();

        isLoadingNextScene = true;

        float revealTime = CutsceneVideoManager.Instance.cutsceneTransitionDuration * 0.5f;
        BeginLoading(0, StartGameAfterLoading, false, revealTime);
    }

    public void SkipIntro()
    {
        if (!introPlaying || isLoadingNextScene || paused) return;

        introPlaying = false;
        isLoadingNextScene = true;
        HideSkipButton();

        float revealTime = TransitionManager.Instance.panelTransitionDuration * 0.5f;

        TransitionManager.Instance.PlayPanelTransition(() =>
        {
            CutsceneVideoManager.Instance.StopVideo();
            BeginLoading(0, StartGameAfterLoading, false, revealTime);
        });
    }

    private void ShowSkipButton()
    {
        if (skipIntroButton == null) return;

        skipIntroButton.SetActive(true);
        SetFocusToButton(skipIntroButton);
    }

    private void HideSkipButton()
    {
        if (skipIntroButton != null) skipIntroButton.SetActive(false);
    }

    private void StartGameAfterLoading()
    {
        TransitionManager.Instance.PlaySceneTransition(() =>
        {
            HideLoading();

            lastSelectedMainMenu = null;
            introRunning = false;
            ToggleCanvas(mainCanvas, false);

            SoundManager.Instance.StopAllSounds();

            SceneLoader.instance.LoadGame();

            isLoadingNextScene = false;
        });
    }

    public void ShowGameOver()
    {
        if (isGameOver) return;
        isGameOver = true;

        TransitionManager.Instance.PlayPanelTransition(() =>
        {
            Time.timeScale = 0f;
            SoundManager.Instance.PauseAllSounds();

            if (inputActions != null)
            {
                var playerMap = inputActions.FindActionMap("Player");
                if (playerMap != null) playerMap.Disable();
            }

            ToggleCanvas(gameOverCanvas, true);
            gameOverPanelController.Open();
        }, gameOverFadeDuration);
    }

    public void RestartLevel()
    {
        if (isLoadingNextScene) return;
        isLoadingNextScene = true;

        var levels = FindAnyObjectByType<LevelSpawnController>();
        int levelIndex = levels != null
            ? Mathf.Max(0, levels.CurrentLevelIndex)
            : Mathf.Max(0, SceneManager.GetActiveScene().buildIndex - firstLevelBuildIndex);

        float revealTime = TransitionManager.Instance.panelTransitionDuration * 0.5f;

        TransitionManager.Instance.PlayPanelTransition(() =>
        {
            ToggleCanvas(gameOverCanvas, false);
            BeginLoading(levelIndex, ReloadAfterLoading, false, revealTime);
        });
    }

    private void ReloadAfterLoading()
    {
        TransitionManager.Instance.PlaySceneTransition(() =>
        {
            HideLoading();

            if (CutsceneVideoManager.Instance.IsPlaying)
                CutsceneVideoManager.Instance.StopVideo();

            ResetPause();
            ToggleCanvas(mainCanvas, false);

            var levels = FindAnyObjectByType<LevelSpawnController>();
            if (levels != null)
            {
                SoundManager.Instance.StopAllSounds();
                SoundManager.Instance.PlayMusic(gameMusic);
                levels.ReloadLevel();
            }
            else
            {
                SceneLoader.instance.ReloadCurrent();
            }

            isLoadingNextScene = false;
        });
    }

    public void GoToNextSceneWithLoading()
    {
        if (isLoadingNextScene || isGameOver) return;
        isLoadingNextScene = true;

        var levels = FindAnyObjectByType<LevelSpawnController>();

        if (levels == null)
        {
            if (SceneManager.GetActiveScene().buildIndex + 1 >= SceneManager.sceneCountInBuildSettings)
            {
                EndGameToMenu();
                return;
            }

            int nextSceneLevelIndex = SceneManager.GetActiveScene().buildIndex + 1 - firstLevelBuildIndex;

            PlayWithLoading(nextSceneLevelIndex, () =>
            {
                TransitionManager.Instance.PlaySceneTransition(() =>
                {
                    HideLoading();

                    SoundManager.Instance.StopAllSounds();
                    SceneLoader.instance.LoadNext();

                    isLoadingNextScene = false;
                });
            });
            return;
        }

        if (!levels.HasNextLevel)
        {
            EndGameToMenu();
            return;
        }

        int nextLevelIndex = levels.CurrentLevelIndex + 1;

        PlayWithLoading(nextLevelIndex, () =>
        {
            TransitionManager.Instance.PlaySceneTransition(() =>
            {
                HideLoading();

                SoundManager.Instance.StopAllSounds();
                SoundManager.Instance.PlayMusic(gameMusic);
                levels.NextLevel();

                isLoadingNextScene = false;
            });
        });
    }

    private void EndGameToMenu()
    {
        TransitionManager.Instance.PlaySceneTransition(() =>
        {
            SoundManager.Instance.StopAllSounds();

            openCreditsOnMenu = true;
            SceneLoader.instance.LoadNext();

            isLoadingNextScene = false;
        });
    }

    private void PlayWithLoading(int levelIndex, Action afterLoading, bool hideMenu = false)
    {
        float revealTime = TransitionManager.Instance.panelTransitionDuration * 0.5f;

        TransitionManager.Instance.PlayPanelTransition(() =>
        {
            BeginLoading(levelIndex, afterLoading, hideMenu, revealTime);
        });
    }

    private void BeginLoading(int levelIndex, Action afterLoading, bool hideMenu, float revealTime)
    {
        if (hideMenu) ToggleCanvas(mainCanvas, false);

        ShowLoading(levelIndex);
        StartCoroutine(LoadingRoutine(afterLoading, revealTime));
    }

    private void ShowLoading(int levelIndex)
    {
        if (loadingController != null) loadingController.Show(levelIndex);
        else if (loadingScreen != null) loadingScreen.SetActive(true);
    }

    private IEnumerator LoadingRoutine(Action afterLoading, float revealTime)
    {
        yield return new WaitForSecondsRealtime(revealTime + loadingDuration);

        afterLoading?.Invoke();
    }

    private void HideLoading()
    {
        if (loadingController != null) loadingController.Hide();
        else if (loadingScreen != null) loadingScreen.SetActive(false);
    }

    public void ShowMainMenu()
    {
        TransitionManager.Instance.PlaySceneTransition(() =>
        {
            if (CutsceneVideoManager.Instance.IsPlaying)
            {
                CutsceneVideoManager.Instance.StopVideo();
            }

            introRunning = false;
            ResetPause();
            SceneLoader.instance.LoadMainMenu();
        });
    }

    public void ReturnToMenu()
    {
        TransitionManager.Instance.PlayPanelTransition(() =>
        {
            ResetPause();
            ToggleCanvas(mainCanvas, true);
            ShowMainPanelImmediate();
        });
    }

    public void ShowPanel(GameObject panel, bool active)
    {
        panel.SetActive(active);
    }

    public void ShowMainPanel()
    {
        TransitionManager.Instance.PlayPanelTransition(ShowMainPanelImmediate);
    }

    private void ShowMainPanelImmediate()
    {
        TurOffPanels();

        SetFocusToButton(lastSelectedMainMenu != null ? lastSelectedMainMenu : firstButtonMainMenu);
    }

    private void ShowCreditsPanelImmediate()
    {
        TurOffPanels();

        lastSelectedMainMenu = null;
        ShowPanel(mainPanel, false);
        ShowPanel(creditsPanel, true);
        SetFocusToButton(firstButtonCredits);
    }

    public void ShowPlayPanel()
    {
        if (mainPanel.activeSelf) lastSelectedMainMenu = EventSystem.current.currentSelectedGameObject;

        TransitionManager.Instance.PlayPanelTransition(() =>
        {
            ShowPanel(mainPanel, false);
            ShowPanel(playPanel, true);
        });
    }

    public void ShowConfigPanel()
    {
        if (mainPanel.activeSelf) lastSelectedMainMenu = EventSystem.current.currentSelectedGameObject;

        TransitionManager.Instance.PlayPanelTransition(() =>
        {
            ShowPanel(mainPanel, false);
            configPanelController.Open(() => ShowMainPanelImmediate());
            SetFocusToButton(firstButtonOptions);
        });
    }

    public void ShowCreditsPanel()
    {
        if (mainPanel.activeSelf) lastSelectedMainMenu = EventSystem.current.currentSelectedGameObject;

        TransitionManager.Instance.PlayPanelTransition(() =>
        {
            ShowPanel(mainPanel, false);
            ShowPanel(creditsPanel, true);
            SetFocusToButton(firstButtonCredits);
        });
    }

    public void ShowConfirmQuit()
    {
        if (mainPanel.activeSelf) lastSelectedMainMenu = EventSystem.current.currentSelectedGameObject;

        TransitionManager.Instance.PlayPanelTransition(() =>
        {
            ShowPanel(mainPanel, false);
            ShowPanel(confirmQuitPanel, true);
            SetFocusToButton(firstButtonQuit);
        });
    }

    public void QuitGame()
    {
        Application.Quit();
    }

    public void TurOffPanels()
    {
        ShowPanel(mainPanel, true);
        ShowPanel(playPanel, false);
        ShowPanel(creditsPanel, false);
        ShowPanel(confirmQuitPanel, false);
        ToggleCanvas(configCanvas, false);
        ToggleCanvas(endScreenCanvas, false);
    }

    public void ShowEndScreen()
    {
        Time.timeScale = 0f;

        ToggleCanvas(mainCanvas, true);
        ToggleCanvas(endScreenCanvas, true);

        SetFocusToButton(firstButtonEndScreen);
    }
}