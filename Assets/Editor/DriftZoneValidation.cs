using System;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

public static class DriftZoneValidation
{
    static void Check(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException(description);
    }

    public static void Run()
    {
        var owner = new GameObject("Drift zone validation");
        string key = "Stagebound.Validation." + Guid.NewGuid().ToString("N");
        try
        {
            var timer = owner.AddComponent<RaceTimer>();
            var score = owner.AddComponent<DriftScoreSystem>();
            timer.driftScore = score;
            score.raceTimer = timer;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(DriftScoreSystem).GetMethod("Awake", flags).Invoke(score, null);
            typeof(RaceTimer).GetProperty("TotalCheckpoints").SetValue(timer, 3);
            typeof(RaceTimer).GetProperty("TrackReady").SetValue(timer, true);
            timer.StartRace();
            var hit = new WheelHit { sidewaysSlip = .55f };
            void Slide()
            {
                score.Telemetry.EvaluateSample(new Vector3(9, 0, 15), Vector3.forward, 20, true, hit, true, hit, .1f);
                score.Advance(.1f);
            }
            timer.PassCheckpoint(2);
            Slide();
            Check(!timer.InDriftZone && score.TotalDriftScore == 0, "No points before CP1");
            timer.PassCheckpoint(1);
            Slide();
            float first = timer.ZonePoints;
            timer.PassCheckpoint(1);
            Check(first > 0 && timer.ZonePoints == first && score.ComboActive, "Duplicate gate ignored");
            timer.PassCheckpoint(2);
            Slide();
            Check(!score.ComboActive && score.BankedDriftScore == first && score.TotalDriftScore == first, "Zone closed");
            Check(Mathf.Approximately(timer.ZoneCredit, score.StyleCredit), "First zone credit");
            timer.PassCheckpoint(3);
            Check(timer.ZonePoints == 0 && timer.InDriftZone, "Final zone starts fresh");
            Slide();
            Check(score.FinishRun() > first && score.StyleCredit > 0, "Final segment scored");
            Check(Mathf.Approximately(timer.ZoneCredit, score.StyleCredit - timer.StyleCreditFor(first)), "Only new credit");
            var ui = InstrumentCluster.Rect(owner.transform, "Reward test", Vector2.zero, new Vector2(452, 116));
            var roll = new DriftCreditRoll(ui, Vector2.zero);
            roll.ShowReward(2840, 1.42f);
            roll.Render(.9f);
            Check(roll.Headline.rectTransform.anchoredPosition.y < 0 && roll.Headline.alpha < 1, "Points slide and blur");
            roll.Render(1.3f);
            var labels = ui.GetComponentsInChildren<TMPro.TMP_Text>();
            Check(Array.Exists(labels, t => t.enabled && t.text == $"−{1.42f:0.000} s") &&
                Array.FindAll(labels, t => t.enabled).Length == 1, "Only seconds remain");
            roll.ShowStart();
            Check(roll.Headline.enabled && roll.Headline.rectTransform.anchoredPosition == Vector2.zero, "Next gate resets roll");
            timer.ResetTimer();
            Check(!timer.InDriftZone && score.TotalDriftScore == 0 && timer.ZonePoints == 0, "Restart cleared scores");
            for (int i = 7; i >= 1; i--) StageLeaderboard.Submit(key, "Test", i, 100);
            Check(StageLeaderboard.Submit(key, "Tie", 2, 200) == 2, "Drift breaks ties");
            var list = StageLeaderboard.Read(key).runs;
            Check(list.Count == 5 && list[0].time == 1 && list[4].time == 4 && list[1].car == "Tie", "Top five");
            Check(StageLeaderboard.Submit(key, "Slow", 8, 100) == 0 && StageLeaderboard.Read(key + ".other").runs.Count == 0, "Route isolation");
            Debug.Log("PASS drift zones, banking, restart, ranking and route isolation");
        }
        finally
        {
            PlayerPrefs.DeleteKey(key + StageLeaderboard.Suffix);
            Object.DestroyImmediate(owner);
        }
    }
}
