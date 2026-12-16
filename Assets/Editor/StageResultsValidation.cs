using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Separate-process Play Mode checks. Uses unique records and no wheel/backend or vehicle physics.
[InitializeOnLoad]
public static class StageResultsValidation
{
    const string Pending = "Stagebound.ResultsValidation.Pending";
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    static IEnumerator routine;
    static double deadline;
    static int checks;
    static readonly List<string> keys = new List<string>();
    static readonly List<StageDefinition> definitions = new List<StageDefinition>();
    static StageResultsValidation() => EditorApplication.update += Tick;

    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    [MenuItem("Stagebound/Validate race flow (Play Mode)")]
    public static void RunInteractive()
    {
        if (EditorApplication.isPlaying) return;
        SessionState.SetBool("Stagebound.ResultsValidation.Interactive", true);
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    static void Tick()
    {
        if (!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling && File.Exists("Logs/RacePolish/run.request"))
        {
            File.Delete("Logs/RacePolish/run.request"); RunInteractive(); return;
        }
        if (SessionState.GetBool(Pending, false) && EditorApplication.isPlaying)
        {
            SessionState.SetBool(Pending, false);
            routine = Validate();
            deadline = EditorApplication.timeSinceStartup + 150;
        }
        if (routine == null) return;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Results validation timed out.");
            if (routine.MoveNext()) return;
            Complete(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            File.WriteAllText("Logs/Results/validation.txt", "FAIL: " + error);
            Complete(1);
        }
    }

    static void Complete(int exit)
    {
        routine = null;
        foreach (var key in keys) PlayerPrefs.DeleteKey(key);
        PlayerPrefs.Save();
        PauseMenu.ResetPauseState();
        MainMenu.OpenStageSelectOnNextLoad = false;
        foreach (var definition in definitions) if (definition != null) UnityEngine.Object.DestroyImmediate(definition);
        if (exit == 0)
        {
            string message = "PASS: " + checks + " results checks, actual MainMenu/Stage Select transitions, 16:9/16:10/720p renders. Synthetic finishes; no physical driving or wheel test.";
            Debug.Log(message);
            File.WriteAllText("Logs/Results/validation.txt", message);
        }
        if (SessionState.GetBool("Stagebound.ResultsValidation.Interactive", false))
        {
            SessionState.SetBool("Stagebound.ResultsValidation.Interactive", false);
            EditorApplication.ExitPlaymode();
        }
        else EditorApplication.Exit(exit);
    }

    static object Field(object obj, string name) => obj.GetType().GetField(name, Private).GetValue(obj);
    static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Private).SetValue(obj, value);
    static object Invoke(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Private).Invoke(obj, args);
    static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception(description);
        checks++;
        Debug.Log("PASS: " + description);
    }

    sealed class Fixture
    {
        public GameObject root;
        public RaceTimer race;
        public CarController car;
        public PauseMenu pause;
        public RaceHUD hud;
        public DriftScoreSystem score;
        public StageDefinition stage;
        public RespawnManager respawn;

        public Fixture(bool pointToPoint)
        {
            root = new GameObject("Results validation fixture");
            stage = ScriptableObject.CreateInstance<StageDefinition>();
            definitions.Add(stage);
            stage.stageId = "results-validation-" + Guid.NewGuid().ToString("N");
            stage.stageName = "Cherry Mountain";
            stage.stageType = pointToPoint ? StageDefinition.StageType.PointToPoint : StageDefinition.StageType.Circuit;
            stage.importLegacySceneBest = false;
            stage.scenePath = "Assets/Scenes/CherryMountain.unity";
            var timerObject = new GameObject("Timer"); timerObject.transform.SetParent(root.transform);
            race = timerObject.AddComponent<RaceTimer>(); race.enabled = false; race.stageDefinition = stage;
            foreach (var type in new[] { RaceTrigger.TriggerType.Start, RaceTrigger.TriggerType.Checkpoint1, RaceTrigger.TriggerType.Finish })
            {
                var gate = new GameObject(type.ToString()); gate.transform.SetParent(root.transform);
                var trigger = gate.AddComponent<RaceTrigger>(); trigger.raceTimer = race; trigger.triggerType = type;
                gate.GetComponent<BoxCollider>().isTrigger = true;
            }
            var carObject = new GameObject("Player"); carObject.transform.SetParent(root.transform);
            var body = carObject.AddComponent<Rigidbody>(); body.isKinematic = true;
            car = carObject.AddComponent<CarController>(); car.enabled = false;
            score = carObject.AddComponent<DriftScoreSystem>(); score.enabled = false;
            carObject.GetComponent<DriftTelemetry>().enabled = false;
            race.driftScore = score; score.raceTimer = race;
            pause = carObject.AddComponent<PauseMenu>();
            respawn = carObject.GetComponent<RespawnManager>(); respawn.raceTimer = race;
            hud = timerObject.AddComponent<RaceHUD>(); hud.car = car;
            string key = StageRecords.OverallKey(stage, 1);
            keys.Add(key); keys.Add(key + StageLeaderboard.Suffix); keys.Add(key + ".cars.v1.migrated"); keys.Add(key + ".cars.v1.index");
            Invoke(race, "Start");
            Check(race.TrackReady, "fixture route is valid");
        }

        public void Finish(float raw, float points)
        {
            var flow = car.GetComponent<RaceFlowPresentation>();
            flow.BeginCountdown(race);
            Set(flow, "remaining", 0f);
            Invoke(flow, "Update");
            race.StartRace();
            race.elapsedTime = raw * .5f;
            race.PassCheckpoint(1);
            race.elapsedTime = raw;
            Set(score, "<BankedDriftScore>k__BackingField", points);
            // Enable only synchronously: the finish must immediately suspend it before any vehicle Update.
            car.enabled = true;
            race.FinishRace();
            if (race.raceRunning) car.enabled = false;
        }

        public StageResultsPanel Panel => (StageResultsPanel)Field(pause, "results");
        public void Destroy()
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    static IEnumerator Validate()
    {
        Directory.CreateDirectory("Logs/Results");
        var fixture = new Fixture(true);
        fixture.race.StartRace(); fixture.race.elapsedTime = 20;
        fixture.race.FinishRace();
        Check(fixture.race.LastResult == null && !fixture.pause.ShowingResults, "incomplete run cannot show results");
        fixture.race.ResetTimer();
        fixture.Finish(92.683f, 8460);
        var completed = fixture.race.LastResult;
        Check(!fixture.race.raceRunning && fixture.pause.ShowingResults, "point-to-point finish opens full Results");
        Check(PauseMenu.IsPaused && Time.timeScale == 0 && !fixture.car.enabled && !fixture.hud.enabled, "finish uses existing pause ownership");
        Check(Cursor.visible && Cursor.lockState == CursorLockMode.None, "results cursor is available");
        Check(completed.Rank == 1 && completed.Board.runs.Count == 1 &&
            completed.Board.runs[0].time == completed.FinalAdjustedTime, "finish enters local leaderboard");
        Check(completed.DriftScore == 8460 && Mathf.Approximately(completed.StyleCredit, 4.23f), "existing scoring snapshot retained");
        Check(ReferenceEquals(fixture.Panel.DisplayedResult, completed), "display uses exact immutable snapshot");
        Check(((TMP_Text)Field(fixture.Panel, "finalTime")).text == RaceTimer.FormatTime(completed.FinalAdjustedTime), "final time matches timer");
        Check(((TMP_Text)Field(fixture.Panel, "rawTime")).text == RaceTimer.FormatTime(completed.RawTime), "raw time matches timer");
        Check(((TMP_Text)Field(fixture.Panel, "badge")).text == "NEW BEST", "first finish shows new best");
        var saved = StageRecords.Overall(fixture.stage, 1);
        Check(saved.hasBest && Mathf.Approximately(saved.bestAdjustedTime, completed.FinalAdjustedTime), "saved best matches displayed result");
        fixture.race.FinishRace();
        Check(ReferenceEquals(fixture.race.LastResult, completed), "duplicate finish cannot replace results");
        Check(StageLeaderboard.Read(fixture.race.StageRecordKey).runs.Count == 1, "duplicate finish ignored by leaderboard");
        fixture.pause.Resume();
        Check(fixture.pause.ShowingResults && Time.timeScale == 0, "Resume cannot bypass completed results");
        Invoke(fixture.hud, "UpdateResults", Time.unscaledTime);
        Check(!((GameObject)Field(fixture.hud, "results")).activeSelf, "point-to-point suppresses legacy popup");

        var restart = (Button)Field(fixture.Panel, "restart");
        var stages = (Button)Field(fixture.Panel, "stages");
        restart.onClick.Invoke();
        Check(fixture.pause.ShowingResults, "finish-frame confirm cannot restart accidentally");
        double ready = EditorApplication.timeSinceStartup + .35;
        while (EditorApplication.timeSinceStartup < ready) yield return null;
        Check(EventSystem.current.currentSelectedGameObject == restart.gameObject, "restart selected by default");
        ExecuteEvents.Execute(restart.gameObject, new AxisEventData(EventSystem.current) { moveDir = MoveDirection.Right }, ExecuteEvents.moveHandler);
        Check(EventSystem.current.currentSelectedGameObject == stages.gameObject, "keyboard/gamepad right navigation reaches Stage Select");
        ExecuteEvents.Execute(stages.gameObject, new AxisEventData(EventSystem.current) { moveDir = MoveDirection.Left }, ExecuteEvents.moveHandler);
        Check(EventSystem.current.currentSelectedGameObject == restart.gameObject, "keyboard/gamepad left navigation returns to Restart");
        foreach (var dimensions in new[] { new Vector2Int(1920, 1080), new Vector2Int(1920, 1200), new Vector2Int(1280, 720) })
            Capture(fixture.Panel, "new-best", dimensions);
        ExecuteEvents.Execute(restart.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
        Check(!fixture.pause.ShowingResults && !PauseMenu.IsPaused && Time.timeScale == 1, "submit restarts and releases pause");
        Check(fixture.car.enabled && fixture.hud.enabled && fixture.race.LastResult == null && !fixture.race.raceRunning, "restart restores gameplay and clears run only");
        Check(fixture.car.DrivingBlocked && fixture.car.GetComponent<RaceFlowPresentation>().CountingDown, "restart begins a fresh locked countdown");
        fixture.car.enabled = false;
        var countdown = fixture.car.GetComponent<RaceFlowPresentation>();
        float beforePause = (float)Field(countdown, "remaining");
        fixture.pause.Pause();
        Invoke(countdown, "Update");
        Check((float)Field(countdown, "remaining") == beforePause && !fixture.race.raceRunning, "pause suspends unscaled countdown");
        fixture.pause.Resume();
        Check(!PauseMenu.IsPaused && fixture.car.DrivingBlocked, "resume does not bypass countdown");
        Set(countdown, "remaining", 0f); Invoke(countdown, "Update");
        Check(!fixture.car.DrivingBlocked && fixture.race.raceRunning, "GO releases driving and starts timer");
        Check(fixture.car.GetComponent<Rigidbody>().constraints != RigidbodyConstraints.FreezeAll, "GO restores body constraints");
        Check(StageRecords.Overall(fixture.stage, 1).hasBest, "restart preserves best record");
        Check(fixture.respawn.SuppressRaceTriggers, "existing restart trigger guard retained");

        fixture.Finish(100, 1000);
        Check(!fixture.race.LastResult.IsNewBest && fixture.race.LastResult.Gap > 0, "slower run retains previous best");
        Capture(fixture.Panel, "slower", new Vector2Int(1920, 1080));
        fixture.pause.mainMenuScene = "MissingResultsValidationScene";
        fixture.pause.QuitToMainMenu();
        Check(fixture.pause.ShowingResults && Time.timeScale == 0 && !MainMenu.OpenStageSelectOnNextLoad, "missing scene keeps results and state intact");
        Check(!string.IsNullOrEmpty(((TMP_Text)Field(fixture.Panel, "notice")).text), "missing scene has actionable feedback");
        fixture.pause.mainMenuScene = "MainMenu";
        ready = EditorApplication.timeSinceStartup + .35;
        while (EditorApplication.timeSinceStartup < ready) yield return null;
        stages = (Button)Field(fixture.Panel, "stages");
        ExecuteEvents.Execute(stages.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
        while (SceneManager.GetActiveScene().name != "MainMenu" || UnityEngine.Object.FindAnyObjectByType<StageSelectPanel>() == null) yield return null;
        var menu = UnityEngine.Object.FindAnyObjectByType<MainMenu>();
        Check(menu != null && UnityEngine.Object.FindAnyObjectByType<StageSelectPanel>().gameObject.activeInHierarchy, "Stage Select opens existing menu picker");
        Check(!MainMenu.OpenStageSelectOnNextLoad && !PauseMenu.IsPaused && Time.timeScale == 1, "stage-select intent consumed and time restored");
        Check(Cursor.visible && Cursor.lockState == CursorLockMode.None, "stage-select transition restores menu cursor");
        Check(UnityEngine.Object.FindObjectsByType<EventSystem>().Length == 1, "stage-select transition has one EventSystem");

        while (StageboundPresentation.IsTransitioning) yield return null;
        fixture = new Fixture(true);
        fixture.Finish(85, 0);
        ready = EditorApplication.timeSinceStartup + .35;
        while (EditorApplication.timeSinceStartup < ready) yield return null;
        var main = (Button)Field(fixture.Panel, "mainMenu");
        ExecuteEvents.Execute(main.gameObject, new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler);
        while (fixture.pause != null || UnityEngine.Object.FindAnyObjectByType<MainMenu>() == null) yield return null;
        menu = UnityEngine.Object.FindAnyObjectByType<MainMenu>();
        while (Field(menu, "menu") == null) yield return null;
        Check(((GameObject)Field(menu, "menu")).activeSelf, "mouse click opens Main Menu instead of Stage Select");
        Check(!PauseMenu.IsPaused && Time.timeScale == 1 && Cursor.visible && Cursor.lockState == CursorLockMode.None, "main-menu transition restores global state");
        Check(UnityEngine.Object.FindObjectsByType<EventSystem>().Length == 1, "main-menu transition has one EventSystem");

        while (StageboundPresentation.IsTransitioning) yield return null;
        fixture = new Fixture(false);
        fixture.Finish(65, 2000);
        Check(!fixture.race.raceRunning && fixture.race.PassedCheckpoints == 1, "circuit finishes one run and retains checkpoint state");
        Check(fixture.pause.ShowingResults && PauseMenu.IsPaused && Time.timeScale == 0, "circuit opens the existing Results screen");
        Check(fixture.car.DrivingBlocked, "finished circuit blocks driving");
        var circuitResult = fixture.race.LastResult;
        Check(!fixture.race.CrossStartFinish() && ReferenceEquals(circuitResult, fixture.race.LastResult), "finish crossing cannot restart a completed run");
        Invoke(fixture.hud, "UpdateResults", Time.unscaledTime);
        Check(!((GameObject)Field(fixture.hud, "results")).activeSelf, "circuit suppresses duplicate legacy popup");
        fixture.Destroy();

        fixture = new Fixture(true);
        fixture.Finish(70, 0);
        fixture.pause.enabled = false;
        Check(!PauseMenu.IsPaused && Time.timeScale == 1 && !fixture.pause.ShowingResults, "owner disable releases results pause");
        fixture.car.enabled = false;
        fixture.Destroy();
    }

    static void Capture(StageResultsPanel panel, string name, Vector2Int size)
    {
        ((CanvasGroup)Field(panel, "reveal")).alpha = 1;
        var canvas = panel.GetComponentInParent<Canvas>();
        var cameraObject = new GameObject("Results preview camera");
        var camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color32(6, 11, 18, 255);
        var target = new RenderTexture(size.x, size.y, 24);
        var previous = RenderTexture.active;
        try
        {
            camera.targetTexture = target;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            Canvas.ForceUpdateCanvases(); Invoke(panel, "Fit");
            foreach (var text in panel.GetComponentsInChildren<TMP_Text>()) text.ForceMeshUpdate();
            Canvas.ForceUpdateCanvases();
            camera.Render(); RenderTexture.active = target;
            var png = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
            png.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0); png.Apply();
            File.WriteAllBytes("Logs/Results/" + name + "-" + size.x + "x" + size.y + ".png", png.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(png);
        }
        finally
        {
            RenderTexture.active = previous; camera.targetTexture = null;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = null;
            UnityEngine.Object.DestroyImmediate(cameraObject); target.Release(); UnityEngine.Object.DestroyImmediate(target);
        }
    }
}
