using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class MainMenu : MonoBehaviour
{
    // One-shot navigation intent; never persists across application sessions.
    public static bool OpenStageSelectOnNextLoad { get; set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetNavigation() => OpenStageSelectOnNextLoad = false;

    // References
    [Tooltip("Optional future mixer with MasterVolume/MusicVolume/SFXVolume exposed in dB.")]
    public AudioMixer audioMixer;
    public VehicleCatalog vehicleCatalog;
    public StageCatalog stageCatalog;

    // Runtime UI state
    private GameObject menu;
    private AudioSettingsPanel settings;
    private Button play, settingsButton;
    private CarSelectPanel cars;
    private StageSelectPanel maps;
    private VehiclePreview showroom;
    private VehicleDefinition displayed;
    private TMPro.TMP_Text modelName, spec;
    private AudioSource music;
    private float envelope;
    private bool leaving;

    private void Update()
    {
        if (music == null) return;
        envelope = Mathf.MoveTowards(envelope, leaving ? 0f : 1f, Time.unscaledDeltaTime / (leaving ? .16f : .85f));
        music.volume = .45f * StageboundAudioSettings.Master * StageboundAudioSettings.Music * envelope;
    }

    private void StartMusic()
    {
        var clip = Resources.Load<AudioClip>("NightSwitchback");
        if (clip == null) return;
        music = gameObject.AddComponent<AudioSource>();
        music.playOnAwake = false;
        music.ignoreListenerVolume = true;
        music.spatialBlend = 0f;
        music.volume = 0f;
        music.loop = true;
        music.clip = clip;
        music.Play();
    }

    private void ShowCar()
    {
        var car = VehicleSelection.Resolve(vehicleCatalog);
        if (car == null || displayed == car || !showroom.Show(car)) return;
        displayed = car;
        modelName.text = car.displayName.ToUpperInvariant();
        spec.text = $"{car.drivetrainLabel}     /     {car.config.chassis.mass:0} KG     /     {car.config.engine.maxEngineTorque:0} NM";
    }

    static Button HomeButton(Transform parent, string title, float y, UnityEngine.Events.UnityAction action)
    {
        var button = StageboundMenuUI.Button(parent, title, new Vector2(0, -y), new Vector2(375, 74), action);
        var colors = button.colors;
        colors.normalColor = Color.clear;
        colors.selectedColor = colors.highlightedColor = new Color32(24, 79, 80, 175);
        button.colors = colors;
        var label = button.GetComponentInChildren<TMPro.TMP_Text>();
        label.fontStyle = TMPro.FontStyles.Bold | TMPro.FontStyles.Italic;
        label.fontSize = 34;
        label.alignment = TMPro.TextAlignmentOptions.MidlineLeft;
        label.rectTransform.anchoredPosition = new Vector2(10, -4);
        return button;
    }

    // Menu creation
    private void Start()
    {
        PauseMenu.ResetPauseState();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (audioMixer != null)
            StageboundAudioSettings.UseMixer(audioMixer);
        if (Camera.main == null)
        {
            var cameraObject = new GameObject("Menu Camera", typeof(Camera), typeof(AudioListener));
            cameraObject.transform.SetParent(transform, false);
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(6, 11, 18, 255);
            camera.cullingMask = 0;
        }

        StartMusic();
        var canvas = StageboundMenuUI.Canvas(transform, "Stagebound Main Menu");
        var shade = StageboundMenuUI.Panel(canvas.transform, "Background", new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, new Color32(6, 11, 18, 255));
        shade.anchorMin = Vector2.zero;
        shade.anchorMax = Vector2.one;
        shade.offsetMin = shade.offsetMax = Vector2.zero;
        var home = StageboundMenuUI.Panel(shade, "Menu", new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, Color.clear);
        home.anchorMin = Vector2.zero;
        home.anchorMax = Vector2.one;
        menu = home.gameObject;
        var image = new GameObject("Garage", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        image.rectTransform.SetParent(home, false);
        image.rectTransform.anchorMin = Vector2.zero;
        image.rectTransform.anchorMax = Vector2.one;
        image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
        image.raycastTarget = false;
        showroom = image.gameObject.AddComponent<VehiclePreview>();
        showroom.image = image;
        showroom.heroView = true;

        // Keep the controls over the shaded edge, independent of the camera aspect.
        var left = StageboundMenuUI.Panel(home, "Navigation", new Vector2(0, .5f), new Vector2(105, 45),
            new Vector2(480, 548), Color.clear);
        var title = StageboundMenuUI.Text(left, "STAGEBOUND", 75, Vector2.zero, new Vector2(665, 100), Color.white);
        title.fontStyle = TMPro.FontStyles.Bold | TMPro.FontStyles.Italic;
        title.characterSpacing = -3f;
        StageboundMenuUI.Panel(left, "Accent", Vector2.up, new Vector2(5, -112), new Vector2(57, 4), StageboundMenuUI.Mint);
        var series = StageboundMenuUI.Text(left, "TIME ATTACK", 20, new Vector2(79, -101), new Vector2(360, 40), StageboundMenuUI.Mint);
        series.characterSpacing = 6f;
        play = HomeButton(left, "PLAY", 230, Play);
        settingsButton = HomeButton(left, "SETTINGS", 320, ShowSettings);
        HomeButton(left, "QUIT", 410, Quit);

        var caption = StageboundMenuUI.Panel(home, "Vehicle info", Vector2.right, new Vector2(-94, 65), new Vector2(760, 104), Color.clear);
        modelName = StageboundMenuUI.Text(caption, "", 42, Vector2.zero, new Vector2(759, 62), Color.white);
        modelName.fontStyle = TMPro.FontStyles.Bold | TMPro.FontStyles.Italic;
        modelName.alignment = TMPro.TextAlignmentOptions.TopRight;
        spec = StageboundMenuUI.Text(caption, "", 19, new Vector2(0, -65), new Vector2(760, 38), StageboundMenuUI.Mint);
        spec.alignment = TMPro.TextAlignmentOptions.TopRight;
        ShowCar();
        settings = AudioSettingsPanel.Create(shade, ShowMenu);
        cars = CarSelectPanel.Create(shade, vehicleCatalog, ShowCarMenu, ChooseCar);
        maps = StageSelectPanel.Create(shade, stageCatalog, ShowPlayMenu, StartStage);
        StageboundMenuUI.Select(play);
        bool openStages = OpenStageSelectOnNextLoad;
        OpenStageSelectOnNextLoad = false;
        if (openStages)
        {
            menu.SetActive(false);
            var selected = VehicleSelection.Resolve(vehicleCatalog);
            if (selected != null) maps.Show(selected);
            else cars.Show();
        }
    }

    // Selection and navigation
    public void Play()
    {
        ShowCarSelect();
    }

    public void ShowCarSelect()
    {
        StageboundPresentation.Switch(() =>
        {
        menu.SetActive(false);
        maps.gameObject.SetActive(false);
        cars.Show();
        });
    }

    private void ShowCarMenu()
    {
        StageboundPresentation.Switch(() => {
        menu.SetActive(true);
        ShowCar();
        StageboundMenuUI.Select(play);
        });
    }

    private void ChooseCar(VehicleDefinition vehicle)
    {
        if (!VehicleSelection.Save(vehicleCatalog, vehicle))
            return;
        StageboundPresentation.Switch(() => { cars.gameObject.SetActive(false); maps.Show(vehicle); });
    }

    private void ShowPlayMenu()
    {
        ShowCarSelect();
    }

    private void StartStage(StageDefinition stage)
    {
        if (leaving || StageboundPresentation.IsTransitioning) return;
        if (stage == null || !stage.IsPlayable)
        {
            maps.ShowError("MAP UNAVAILABLE");
            return;
        }

        if (VehicleSelection.Resolve(vehicleCatalog) == null)
        {
            maps.ShowError("CHOOSE A PLAYABLE CAR FIRST");
            return;
        }

        PlayerPrefs.SetString(StageCatalog.SelectedStageKey, stage.stageId);
        PlayerPrefs.Save();
        StageboundAudioSettings.Save();
        PauseMenu.ResetPauseState();
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        leaving = true;
        RaceTimer.PendingStage = stage;
        StageboundPresentation.LoadScene(stage.scenePath);
    }

    public void ShowSettings()
    {
        StageboundPresentation.Switch(() => {
        menu.SetActive(false);
        settings.Show();
        });
    }

    private void ShowMenu()
    {
        StageboundPresentation.Switch(() => {
        menu.SetActive(true);
        StageboundMenuUI.Select(settingsButton);
        });
    }

    public void Quit()
    {
        StageboundAudioSettings.Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
