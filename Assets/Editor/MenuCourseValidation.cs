using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class MenuCourseValidation
{
    static IEnumerator steps;
    static int frame = -1;
    public static void Run()
    {
        if (!Application.isBatchMode) throw new Exception("Batch only");
        if (!File.Exists("Assets/Resources/StagePreviews/drift-tracks-reverse.png"))
            throw new Exception("Bake the stage previews first");
        EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");
        SessionState.SetBool(nameof(MenuCourseValidation), true);
        Schedule();
        EditorApplication.delayCall += EditorApplication.EnterPlaymode;
    }

    [InitializeOnLoadMethod]
    static void Schedule()
    {
        if (!Application.isBatchMode || !SessionState.GetBool(nameof(MenuCourseValidation), false)) return;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying || frame == Time.frameCount) return;
        frame = Time.frameCount;
        try
        {
            steps ??= Test();
            if (steps.MoveNext()) return;
            Debug.Log("VERIFY PASS");
            Finish(0);
        }
        catch (Exception e) { Debug.LogException(e); Finish(1); }
    }

    static void Finish(int code)
    {
        EditorApplication.update -= Tick;
        SessionState.EraseBool(nameof(MenuCourseValidation));
        EditorApplication.Exit(code);
    }

    static void Capture(Camera camera, string name)
    {
        var old = RenderTexture.active;
        var rt = RenderTexture.GetTemporary(1280, 720, 24);
        var previousTarget = camera.targetTexture;
        camera.targetTexture = rt;
        Canvas.ForceUpdateCanvases();
        camera.Render();
        RenderTexture.active = rt;
        var png = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        png.ReadPixels(new Rect(0,0,1280,720),0,0);
        png.Apply();
        File.WriteAllBytes("Logs/" + name + ".png", png.EncodeToPNG());
        Object.Destroy(png);
        camera.targetTexture = previousTarget;
        RenderTexture.active = old;
        RenderTexture.ReleaseTemporary(rt);
    }

    static IEnumerator Test()
    {
        for(int i=0;i<12;i++) yield return null;
        var menu = Object.FindAnyObjectByType<MainMenu>();
        var source = menu.GetComponent<AudioSource>();
        var preview = Object.FindAnyObjectByType<VehiclePreview>();
        if (!source || !source.loop || source.clip.length < 63 || !source.ignoreListenerVolume || !preview.image.texture)
            throw new Exception("Menu media missing");
        var ui = menu.GetComponentInChildren<Canvas>();
        var cam = Camera.main;
        cam.cullingMask = 1;
        ui.renderMode = RenderMode.ScreenSpaceCamera;
        ui.worldCamera = cam;
        ui.planeDistance = 1;
        // A camera-space test canvas can change the preview dimensions. Allow the
        // new render target to receive a frame before reading the composed menu.
        for(int i=0;i<3;i++) yield return null;
        Capture(cam,"Garage");
        foreach (var vehicle in menu.vehicleCatalog.vehicles)
        {
            if (!preview.Show(vehicle)) throw new Exception(vehicle.name);
            for (int i=0; i<10; i++) yield return null;
            Capture(GameObject.Find("Preview Camera").GetComponent<Camera>(), "Preview-" + vehicle.vehicleId);
        }
        if (!source.isPlaying) throw new Exception("Music playback");
        var catalog = menu.stageCatalog;
        Debug.Log($"VERIFY menu {source.clip.length} seconds playing={source.isPlaying} volume={source.volume}");
        var stages = catalog.stages.Where(s=>s.IsPlayable).ToArray();
        if (!stages.Select(s=>s.stageId).SequenceEqual(new[]{"south-loop","drift-tracks","drift-tracks-reverse"})) throw new Exception("Route count");
        Vector3 regular = Vector3.zero;
        foreach(var stage in stages)
        {
            // Isolate progression before Start reads records, including on slow batch frames.
            var testStage = Object.Instantiate(stage);
            testStage.stageId = "validation-" + Guid.NewGuid().ToString("N");
            testStage.importLegacySceneBest = false;
            bool matched = false;
            void Isolate(Scene scene, LoadSceneMode mode)
            {
                if (scene.path != stage.scenePath) return;
                var timer = Object.FindAnyObjectByType<RaceTimer>();
                matched = timer.stageDefinition == stage;
                timer.stageDefinition = testStage;
                foreach (var trigger in Object.FindObjectsByType<RaceTrigger>())
                    trigger.GetComponent<BoxCollider>().enabled = false;
            }
            RaceTimer.PendingStage = stage;
            SceneManager.sceneLoaded += Isolate;
            SceneManager.LoadScene(stage.scenePath);
            for (int i=0;i<12;i++) yield return null;
            SceneManager.sceneLoaded -= Isolate;
            var race = Object.FindAnyObjectByType<RaceTimer>();
            var driver = Object.FindAnyObjectByType<RespawnManager>();
            var markers = Object.FindObjectsByType<CheckpointGate>();
            if (source || !matched || race.stageDefinition != testStage || !race.TrackReady || race.TotalCheckpoints != stage.checkpointCount ||
                markers.Length != Object.FindObjectsByType<RaceTrigger>().Length)
                throw new Exception("Route setup " + stage.name);
            // Test the anchor in chassis space even if the body has settled by this frame.
            var pivot = driver.GetComponent<VisualBodyRoll>().VisualPivot;
            var bodyLocalCenter = driver.GetComponent<Rigidbody>().centerOfMass;
            if (!pivot || Vector3.Distance(driver.transform.InverseTransformPoint(pivot.position), bodyLocalCenter) > .005f)
                throw new Exception("Off-centre body roll pivot on " + stage.name);
            if(stage.stageId=="drift-tracks") regular = driver.startPoint.forward;
            if(stage.reverseCircuit && Vector3.Dot(regular,driver.startPoint.forward)>-.98f) throw new Exception("Reverse start");
            var gates=markers.Select(m=>m.GetComponentInParent<RaceTrigger>()).Where(g=>g.triggerType==RaceTrigger.TriggerType.Checkpoint1).OrderBy(g=>g.checkpointIndex).ToArray();
            Debug.Log($"VERIFY {stage.stageId} {gates.Length} gates first={gates[0].name} last={gates[gates.Length-1].name}");
            var flow=Object.FindAnyObjectByType<RaceFlowPresentation>();
            if(flow)flow.Cancel();
            race.StartRace();
            var camera=Camera.main;
            foreach(var behaviour in camera.GetComponents<MonoBehaviour>())
                if (behaviour.GetType().Assembly == typeof(RaceTimer).Assembly) behaviour.enabled=false;
            foreach(var gate in gates)
            {
                camera.transform.SetPositionAndRotation(gate.transform.position - gate.transform.forward*24 + Vector3.up*1.6f,gate.transform.rotation);
                yield return null;
                yield return null;
                var sign=gate.transform.Find("Course markers/Next gate");
                if (!sign || !sign.gameObject.activeInHierarchy)throw new Exception("Missing sign "+gate.name);
                if (gate.checkpointIndex==1 || gate.checkpointIndex==2 && stage.reverseCircuit) Capture(camera,stage.stageId+"-CP"+gate.checkpointIndex);
                race.PassCheckpoint(gate.checkpointIndex);
                if (stage.reverseCircuit)
                {
                    driver.RecordCheckpoint(gate);
                    driver.Respawn();
                    var body = driver.GetComponent<Rigidbody>();
                    if (Vector3.Dot(body.rotation * Vector3.forward,gate.transform.forward)<.9f)
                        throw new Exception("Recovery heading " + gate.name);
                }
                yield return null;
                if(sign.gameObject.activeSelf)throw new Exception("Stale gate "+gate.name);
            }
            var finish = markers.Select(m => m.GetComponentInParent<RaceTrigger>()).First(g =>
                g.triggerType == RaceTrigger.TriggerType.StartFinish || g.triggerType == RaceTrigger.TriggerType.Finish);
            camera.transform.SetPositionAndRotation(finish.transform.position - finish.transform.forward*24 + Vector3.up*1.6f,finish.transform.rotation);
            yield return null;
            yield return null;
            if (!finish.transform.Find("Course markers/Next gate").gameObject.activeInHierarchy)
                throw new Exception("Missing finish " + stage.name);
            if (stage.reverseCircuit) Capture(camera,stage.stageId+"-Finish");
            if (stage.stageId == "south-loop")
            {
                if (race.TotalLaps != 3 || !race.InDriftZone) throw new Exception("South Loop format");
                var hud = Object.FindAnyObjectByType<DriftHUD>();
                var digits = GameObject.Find("Lap roll").GetComponentsInChildren<TMPro.TMP_Text>();
                if (digits.Length != 2 || digits[0].text != "1" || digits[1].enabled) throw new Exception("Initial lap");
                for (int lap = 2; lap <= 3; lap++)
                {
                    race.elapsedTime = 30f * (lap - 1);
                    if (!race.CrossStartFinish() || !race.raceRunning || race.LastResult != null ||
                        race.CurrentLap != lap || race.InDriftZone || race.PassedCheckpoints != 0)
                        throw new Exception("Lap boundary " + lap);
                    hud.Present(.19f);
                    if (digits[0].text != lap.ToString() || digits[0].rectTransform.anchoredPosition.y <= 0 ||
                        !digits[1].enabled || digits[1].text != (lap - 1).ToString() || digits[1].rectTransform.anchoredPosition.y >= 0)
                        throw new Exception("Lap roll direction " + lap);
                    hud.Present(.3f);
                    if (digits[0].rectTransform.anchoredPosition != Vector2.zero || digits[1].enabled)
                        throw new Exception("Lap roll did not settle " + lap);
                    if (race.CrossStartFinish()) throw new Exception("Skipped checkpoint " + lap);
                    race.PassCheckpoint(1);
                    if (!race.InDriftZone || race.ZoneNumber != lap) throw new Exception("Drift entry " + lap);
                }
                // Validate only the isolated temporary route, never a user record.
                if (race.stageDefinition != testStage || testStage == stage ||
                    race.StageRecordKey == StageRecords.OverallKey(stage, stage.checkpointCount))
                    throw new Exception("Stage isolation");
                race.elapsedTime = 90f;
                if (!race.CrossStartFinish() || race.raceRunning || race.LastResult == null ||
                    StageRecords.Overall(testStage, stage.checkpointCount).rawSplitsOfBestAdjusted.Length != 5)
                    throw new Exception("Final result");
                PlayerPrefs.DeleteKey(race.StageRecordKey);
                PlayerPrefs.DeleteKey(race.StageRecordKey + StageLeaderboard.Suffix);
                Object.FindAnyObjectByType<PauseMenu>().RestartStage();
                hud.Present(0f);
                if (digits[0].text != "1" || digits[1].enabled) throw new Exception("Lap HUD restart");
            }
            else if ((race.PassedCheckpoints & 1) != 0)
            {
                var panel = StageResultsPanel.Create(Object.FindAnyObjectByType<Canvas>().transform, () => {}, () => {}, () => {});
                panel.Show(testStage, "Validation", new RaceTimer.RunResult(30, 0, 0, 30, null, true, 0), race);
                if (!panel.transform.Find("Results Content/Final drift zone/Zone reward"))
                    throw new Exception("Missing final drift reward");
                Object.Destroy(panel.gameObject);
            }
            string scoreKey = StageRecords.VehicleKey(testStage, stage.checkpointCount, "ae86");
            PlayerPrefs.SetString(scoreKey, JsonUtility.ToJson(new StageRecords.Record { bestDriftScore = 1234 }));
            var score = StageRecords.ForVehicle(testStage, stage.checkpointCount, "ae86");
            if (score.hasBest || score.bestDriftScore != 1234) throw new Exception("Standalone drift score");
            StageRecords.ResetVehicles(testStage, stage.checkpointCount);
            driver.RestartStage();
            if(race.PassedCheckpoints!=0 || race.CurrentLap!=1) throw new Exception("Restart");
        }
        foreach (var shaderName in new[] { "CourseMarker", "ShowroomFloor", "GarageRoom" })
        {
            var shader = Resources.Load<Shader>(shaderName);
            if (!shader || ShaderUtil.ShaderHasError(shader)) throw new Exception(shaderName + " failed to compile");
        }
    }
}