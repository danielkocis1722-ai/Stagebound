using System;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class InstrumentClusterValidation
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const string Folder = "Logs/HUD";
    [InitializeOnLoadMethod]
    static void Schedule() => EditorApplication.delayCall += () =>
    {
        if (EditorApplication.isPlaying || !File.Exists(Folder + "/render.request")) return;
        File.Delete(Folder + "/render.request"); Run();
    };
    [MenuItem("Stagebound/Validate and render instrument cluster")]
    public static void Run()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("Exit Play Mode to render isolated HUD previews."); return; }
        Directory.CreateDirectory(Folder);
        try
        {
            Check(InstrumentCluster.LabelStep(240) == 40 && InstrumentCluster.LabelStep(300) == 50, "clean speed intervals");
            Check(InstrumentCluster.GaugeAngle(-20, 240) == 225 && InstrumentCluster.GaugeAngle(400, 240) == -45, "visual range clamp");
            foreach (string name in new[] { "AE86", "SkylineR32", "RX7" })
                foreach (int height in new[] { 1080, 1200 }) Render(name, height);
            File.WriteAllText(Folder + "/validation.txt", "PASS: all three configs, 1920x1080 and 1920x1200 renders; zero/idle/redline/overrange; N/R/1-6; no hierarchy rebuild on update; display config switching. Synthetic UI states, not driven gameplay. " + DateTime.UtcNow.ToString("O"));
        }
        catch (Exception e) { File.WriteAllText(Folder + "/validation.txt", "FAIL " + e); Debug.LogException(e); }
    }
    static object Field(object o, string name) => o.GetType().GetField(name, Private).GetValue(o);
    static void Set(object o, string name, object value) => o.GetType().GetField(name, Private).SetValue(o, value);
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    static void Render(string vehicle, int height)
    {
        var scene = EditorSceneManager.NewPreviewScene();
        GameObject owner = null, root = null;
        RenderTexture texture = null; Texture2D png = null;
        var previous = RenderTexture.active;
        try
        {
            owner = new GameObject("HUD preview bindings"); SceneManager.MoveGameObjectToScene(owner, scene);
            var car = owner.AddComponent<CarController>(); var race = owner.AddComponent<RaceTimer>();
            race.driftScore = owner.AddComponent<DriftScoreSystem>();
            var hud = owner.AddComponent<RaceHUD>(); hud.car = car; Set(hud, "race", race);
            typeof(RaceHUD).GetMethod("EnsureHUD", Private).Invoke(hud, null);
            root = (GameObject)Field(hud, "hudRoot"); SceneManager.MoveGameObjectToScene(root, scene);
            var canvas = root.GetComponent<Canvas>();
            var safe = (RectTransform)Field(hud, "safeArea"); safe.anchorMin = Vector2.zero; safe.anchorMax = Vector2.one;
            var cluster = (InstrumentCluster)Field(hud, "cluster");
            var config = AssetDatabase.LoadAssetAtPath<VehicleConfig>($"Assets/Vehicles/Configs/{vehicle}_VehicleConfig.asset");
            cluster.Configure(config.hudDisplay, config.engine.redlineRPM, vehicle == "SkylineR32" ? "SKYLINE R32" : vehicle);
            Check(cluster.MaxSpeed == config.hudDisplay.HudMaxSpeedKmh && cluster.Redline == config.engine.redlineRPM, "vehicle display values");
            int children = cluster.GetComponentsInChildren<RectTransform>().Length;
            foreach (float rpm in new[] { 0f, config.engine.idleRPM, config.engine.redlineRPM, 20000f })
                foreach (string gear in new[] { "N", "R", "1", "2", "3", "4", "5", "6" }) cluster.Present(400f, rpm, gear, config.engine.redlineRPM, .02f);
            Check(cluster.GetComponentsInChildren<RectTransform>().Length == children, "update rebuilt hierarchy");
            cluster.Configure(new VehicleConfig.HudDisplay { HudMaxSpeedKmh = 200, HudMaxRpm = 8000, RedlineStartRpm = 6800 }, 6800, "SWITCH");
            Check(cluster.MaxSpeed == 200 && cluster.Redline == 6800, "config switch");
            cluster.Configure(config.hudDisplay, config.engine.redlineRPM, vehicle == "SkylineR32" ? "SKYLINE R32" : vehicle);
            cluster.Present(86f, 6200f, "3", config.engine.redlineRPM, 1f);
            ((TMP_Text)Field(hud, "clock")).text = "01:24.382";
            var drift = (DriftHUD)Field(hud, "driftHUD");
            var scoring = race.driftScore;
            scoring.raceTimer = race;
            Set(scoring, "<Telemetry>k__BackingField", owner.GetComponent<DriftTelemetry>());
            Set(scoring.Telemetry, "<VehicleSlipAngle>k__BackingField", 24f);
            race.raceRunning = true;
            Set(race, "<TotalCheckpoints>k__BackingField", 9);
            race.PassCheckpoint(1);
            Set(scoring, "<ComboActive>k__BackingField", true);
            Set(scoring, "<ActiveComboScore>k__BackingField", 2840f);
            drift.Present(0);
            var reward = (DriftCreditRoll)Field(drift, "reward");
            Check(reward.Headline.enabled && reward.Headline.text == "DRIFT!", "Brief zone title");
            drift.Present(.94f);
            Check(reward.Headline.rectTransform.anchoredPosition.y < 0 && reward.Incoming.enabled && reward.Incoming.alpha < 1, "Roll into points");
            drift.Present(.4f);
            Check(!reward.Headline.enabled && reward.Incoming.text.Contains(2840f.ToString("N0")), "Points replace title");
            scoring.EndCombo();
            drift.Present(0);
            Check(reward.Incoming.text.Contains(2840f.ToString("N0")) && !reward.Incoming.text.Contains("×"), "Keep banked points without status");
            race.PassCheckpoint(2);
            drift.Present(0);
            Check(reward.Headline.text.Contains("PTS") && !reward.Incoming.enabled, "Keep score at gate");
            Check(race.CompletedCredit > 0 && drift.DisplayedCredit == 0, "Wait for reward before subtracting");
            drift.Present(.7f);
            Check(!reward.Headline.enabled && reward.Incoming.text.EndsWith(" s"), "Only seconds remain");
            drift.Present(.48f);
            Check(((TMP_Text)Field(drift, "flyingCredit")).enabled, "Seconds travel to clock");
            drift.Present(.35f);
            Check(drift.DisplayedCredit > 0 && drift.DisplayedCredit < race.CompletedCredit && drift.ClockPulse > 0, "Smooth credit");
            drift.Present(.6f);
            Check(drift.DisplayedCredit == race.CompletedCredit && drift.ClockPulse == 0, "Credit applied once");
            race.PassCheckpoint(3);
            Set(scoring, "<ComboActive>k__BackingField", true);
            Set(scoring, "<ActiveComboScore>k__BackingField", 1320f);
            Set(scoring, "<CurrentComboMultiplier>k__BackingField", 1.7f);
            drift.Present(0);
            Set(race, "<Delta>k__BackingField", (float?)-.842f);
            drift.Present(10f);
            Check(((CanvasGroup)Field(drift, "callout")).alpha == 1 && reward.Incoming.enabled && reward.Incoming.text.Contains("×") && !reward.Headline.enabled, "Live score stays visible throughout zone");
            Check(((TMP_Text)Field(drift, "delta")).transform.parent == ((TMP_Text)Field(hud, "clock")).transform.parent, "Split moves with clock");
            Check(reward.Incoming.text.Contains(1320f.ToString("N0")), "Next zone updates points");
            var banner = (RectTransform)Field(drift, "banner");
            Check(banner.rect.Contains(reward.Viewport.localPosition), "Heading stays inside the drift banner");
            if (height == 1200)
            {
                reward.ShowScore(123456, 3.5f, 10f);
                reward.Incoming.ForceMeshUpdate();
                Check(!reward.Incoming.isTextOverflowing && reward.Incoming.textBounds.size.x <= reward.Viewport.rect.width, "Large score and multiplier fit");
                race.PassCheckpoint(4);
                drift.Present(2.5f);
                Check(!((TMP_Text)Field(drift, "flyingCredit")).enabled && drift.DisplayedCredit == race.CompletedCredit, "Settled timer");
                race.ResetTimer();
                drift.Present(0);
                Check(drift.DisplayedCredit == 0 && race.CompletedCredit == 0, "Restart cleared displayed credit");
                Set(race, "<PassedCheckpoints>k__BackingField", 4);
                Set(race, "<Delta>k__BackingField", (float?)-.842f);
                Set(race, "hasBest", true);
                Set(race, "<BestTime>k__BackingField", 138.44f);
                drift.Present(0);
            }
            var camObject = new GameObject("Preview camera"); SceneManager.MoveGameObjectToScene(camObject, scene);
            var camera = camObject.AddComponent<Camera>(); camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(33, 43, 51, 255);
            camera.scene = scene;
            texture = new RenderTexture(1920, height, 24); camera.targetTexture = texture;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            Canvas.ForceUpdateCanvases();
            foreach (var text in root.GetComponentsInChildren<TMP_Text>()) text.ForceMeshUpdate();
            Canvas.ForceUpdateCanvases();
            foreach (var arc in root.GetComponentsInChildren<ClusterArc>())
            {
                var mesh = arc.canvasRenderer.GetMesh();
                Check(mesh != null && mesh.vertexCount > 0, "Empty procedural arc mesh: " + arc.name);
            }
            camera.Render(); RenderTexture.active = texture;
            png = new Texture2D(1920, height, TextureFormat.RGB24, false); png.ReadPixels(new Rect(0, 0, 1920, height), 0, 0); png.Apply();
            File.WriteAllBytes($"{Folder}/{vehicle}-{height}.png", png.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            if (owner != null) UnityEngine.Object.DestroyImmediate(owner);
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            if (png != null) UnityEngine.Object.DestroyImmediate(png);
            if (texture != null) { texture.Release(); UnityEngine.Object.DestroyImmediate(texture); }
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
