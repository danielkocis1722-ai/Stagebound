using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(CarController), typeof(RespawnManager))]
public class PauseMenu : MonoBehaviour
{
    public string mainMenuScene = "MainMenu";

    public static bool IsPaused { get; private set; }

    private CarController car;
    private RespawnManager respawn;
    private RaceFlowPresentation flow;
    private RaceHUD hud;
    private GameObject canvasRoot, menu;
    private AudioSettingsPanel settings;
    private StageResultsPanel results;
    private bool loadingMenu;
    public bool ShowingResults => results != null && results.gameObject.activeSelf;
    private Button resumeButton;
    private TMP_Text notice;
    private bool paused, carWasEnabled, hudWasEnabled, hudWasEditing;
    private bool cursorWasVisible;
    private CursorLockMode previousCursorLock;
    private float previousTimeScale;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ResetPauseState();
    }

    public static void ResetPauseState()
    {
        IsPaused = false;
        Time.timeScale = 1f;
    }

    private void Awake()
    {
        car = GetComponent<CarController>();
        respawn = GetComponent<RespawnManager>();
        flow = GetComponent<RaceFlowPresentation>();
        if (flow == null) flow = gameObject.AddComponent<RaceFlowPresentation>();
    }

    private void Update()
    {
        if (ShowingResults || loadingMenu) return;
        // Settings owns Back/Cancel while open, including its modal.
        if (paused && settings != null && settings.gameObject.activeInHierarchy) return;
        var keyboard = Keyboard.current;
        var pad = Gamepad.current;
        if ((keyboard != null && keyboard.escapeKey.wasPressedThisFrame) || (pad != null && pad.startButton.wasPressedThisFrame) ||
            (car.WheelInput != null && car.WheelInput.PausePressed))
        {
            if (paused)
                Resume();
            else
                Pause();
        }
    }

    public void Pause()
    {
        if (paused)
            return;
        if (canvasRoot == null)
            BuildMenu();
        previousTimeScale = Time.timeScale;
        previousCursorLock = Cursor.lockState;
        cursorWasVisible = Cursor.visible;
        carWasEnabled = car.enabled;
        hud = FindAnyObjectByType<RaceHUD>();
        hudWasEnabled = hud != null && hud.enabled;
        // The HUD owns the cursor while editing. Restore its edit state on resume.
        hudWasEditing = hudWasEnabled && cursorWasVisible && previousCursorLock == CursorLockMode.None;
        paused = IsPaused = true;
        car.enabled = false;
        if (hudWasEnabled)
            hud.enabled = false;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        canvasRoot.SetActive(true);
        ShowMainPanel();
    }

    public void Resume()
    {
        if (!paused || ShowingResults)
            return;
        paused = IsPaused = false;
        if (canvasRoot != null)
            canvasRoot.SetActive(false);
        Time.timeScale = previousTimeScale;
        if (car != null)
            car.enabled = carWasEnabled;
        if (hud != null && hudWasEnabled)
        {
            hud.enabled = true;
            hud.SetHUDEditMode(hudWasEditing);
        }

        Cursor.lockState = previousCursorLock;
        Cursor.visible = cursorWasVisible;
    }

    public void RestartStage()
    {
        if (loadingMenu) return;
        respawn.RestartStage();
        if (results != null) results.gameObject.SetActive(false);
        Resume();
    }

    public void ShowSettings()
    {
        if (ShowingResults) return;
        menu.SetActive(false);
        settings.Show();
    }

    private void ShowMainPanel()
    {
        settings.gameObject.SetActive(false);
        menu.SetActive(true);
        notice.text = "";
        StageboundMenuUI.Select(resumeButton);
    }

    public static void ShowStageResults(RaceTimer race)
    {
        // The existing player/pause owner also owns the finish freeze.
        foreach (var pause in FindObjectsByType<PauseMenu>())
            if (pause.gameObject.scene == race.gameObject.scene)
            {
                pause.ShowResults(race);
                return;
            }
        Debug.LogError("Stage results require the stage's player PauseMenu.", race);
    }

    public void ShowResults(RaceTimer race)
    {
        if (race == null || race.LastResult == null || ShowingResults) return;
        flow.Finish();
        Pause();
        menu.SetActive(false);
        settings.gameObject.SetActive(false);
        if (results == null)
            results = StageResultsPanel.Create(menu.transform.parent, RestartStage, () => LoadMainMenu(true), QuitToMainMenu);
        respawn.raceTimer = race;
        var rig = car.GetComponent<VehicleRigLoader>();
        results.Show(race.stageDefinition, rig != null ? rig.CurrentDefinition?.displayName : null, race.LastResult, race);
    }

    public void QuitToMainMenu() => LoadMainMenu(false);

    private void LoadMainMenu(bool stageSelect)
    {
        if (loadingMenu) return;
        if (string.IsNullOrWhiteSpace(mainMenuScene) || !Application.CanStreamedLevelBeLoaded(mainMenuScene))
        {
            const string message = "Main Menu scene is unavailable in the build configuration.";
            if (ShowingResults) results.ShowError(message);
            else if (notice != null) notice.text = message;
            return;
        }

        loadingMenu = true;
        // Keep the car disabled until it is unloaded. Do not Resume into another driving frame.
        if (results != null) results.gameObject.SetActive(false);
        if (canvasRoot != null) canvasRoot.SetActive(false);
        paused = false;
        ResetPauseState();
        StageboundAudioSettings.Save();
        MainMenu.OpenStageSelectOnNextLoad = stageSelect;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        StageboundPresentation.LoadScene(mainMenuScene);
    }

    private void BuildMenu()
    {
        StageboundMenuUI.EnsureEventSystem(false);

        canvasRoot = new GameObject("Stagebound Pause Menu", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = canvasRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        var shade = Panel(canvasRoot.transform, "Pause shade", Vector2.zero);
        shade.anchorMin = Vector2.zero;
        shade.anchorMax = Vector2.one;
        shade.offsetMin = shade.offsetMax = Vector2.zero;
        shade.GetComponent<Image>().color = new Color(0, 0, 0, .5f);
        menu = Panel(shade, "Pause", new Vector2(480, 430)).gameObject;
        Label(menu.transform, "PAUSED", 30, 160);
        resumeButton = MenuButton(menu.transform, "Resume", 90, Resume);
        MenuButton(menu.transform, "Restart Stage", 25, RestartStage);
        MenuButton(menu.transform, "Settings", -40, ShowSettings);
        MenuButton(menu.transform, "Main Menu", -105, QuitToMainMenu);
        notice = Label(menu.transform, "", 16, -178);
        settings = AudioSettingsPanel.Create(shade, ShowMainPanel);
        canvasRoot.SetActive(false);
    }

    private static RectTransform Panel(Transform parent, string name, Vector2 size)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rect = (RectTransform)obj.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.sizeDelta = size;
        obj.GetComponent<Image>().color = new Color32(10, 18, 29, 245);
        return rect;
    }

    private static TMP_Text Label(Transform parent, string value, float fontSize, float y)
    {
        var obj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        var text = obj.GetComponent<TextMeshProUGUI>();
        text.rectTransform.SetParent(parent, false);
        text.rectTransform.anchorMin = text.rectTransform.anchorMax = new Vector2(.5f, .5f);
        text.rectTransform.anchoredPosition = new Vector2(0, y);
        text.rectTransform.sizeDelta = new Vector2(440, 50);
        text.text = value;
        text.fontSize = fontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    private static Button MenuButton(Transform parent, string title, float y, UnityEngine.Events.UnityAction action)
    {
        var rect = Panel(parent, title, new Vector2(390, 52));
        rect.anchoredPosition = new Vector2(0, y);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = rect.GetComponent<Image>();
        button.targetGraphic.color = Color.white;
        var colors = button.colors;
        colors.normalColor = new Color32(20, 35, 50, 255);
        colors.highlightedColor = colors.selectedColor = new Color32(54, 126, 107, 255);
        colors.pressedColor = new Color32(35, 90, 75, 255);
        button.colors = colors;
        Label(rect, title, 22, 0);
        button.onClick.AddListener(action);
        button.onClick.AddListener(() => StageboundPresentation.Sound(StageboundPresentation.Cue.Confirm));
        return button;
    }

    private void OnDisable()
    {
        if (results != null) results.gameObject.SetActive(false);
        Resume();
        if (flow != null) flow.Cancel();
    }

    private void OnDestroy()
    {
        if (canvasRoot != null)
            Destroy(canvasRoot);
    }
}
