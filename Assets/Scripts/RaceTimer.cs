using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-200)]
public class RaceTimer : MonoBehaviour
{
    public StageDefinition stageDefinition;
    public static StageDefinition PendingStage { get; set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ClearSelection() => PendingStage = null;

    // Apply the selected route once, before the car reads its starting pose.
    void Awake()
    {
        var route = PendingStage;
        if (route == null || route.scenePath != gameObject.scene.path) return;
        PendingStage = null;
        if (!route.reverseCircuit || route.stageType != StageDefinition.StageType.Circuit) return;
        stageDefinition = route;
        var turn = Quaternion.Euler(0, 180, 0);
        Transform line = null;
        foreach (var gate in FindObjectsByType<RaceTrigger>())
        {
            if (gate.gameObject.scene != gameObject.scene || (gate.raceTimer != null && gate.raceTimer != this)) continue;
            if (gate.triggerType == RaceTrigger.TriggerType.Checkpoint1)
                gate.checkpointIndex = route.checkpointCount + 1 - gate.checkpointIndex;
            else if (gate.triggerType == RaceTrigger.TriggerType.StartFinish)
                line = gate.transform;
            gate.transform.rotation *= turn;
            if (gate.respawnPoint != null && !gate.respawnPoint.IsChildOf(gate.transform))
                gate.respawnPoint.rotation *= turn;
        }
        foreach (var spawn in FindObjectsByType<RespawnManager>())
        {
            var start = spawn.startPoint;
            if (spawn.gameObject.scene != gameObject.scene || !start || (line && start.IsChildOf(line))) continue;
            // Keep the original run-up distance on the other side of the finish line.
            if (line)
            {
                var heading = Vector3.ProjectOnPlane(line.forward, Vector3.up).normalized;
                start.position += 2f * Vector3.Dot(line.position - start.position, heading) * heading;
            }
            start.rotation *= turn;
        }
    }
    public DriftScoreSystem driftScore;
    public float elapsedTime;
    public bool raceRunning;
    public bool StartBlocked { get; set; }

    public int CurrentLap { get; private set; } = 1;
    public int TotalLaps => stageDefinition != null ? stageDefinition.LapCount : 1;
    public int PassedCheckpoints { get; private set; }
    public int TotalCheckpoints { get; private set; }
    public bool InDriftZone => raceRunning && (PassedCheckpoints & 1) != 0;
    private int ZonesPerLap => (TotalCheckpoints + 1) / 2;
    public int ZoneCount => ZonesPerLap * TotalLaps;
    public int ZoneNumber => (CurrentLap - 1) * ZonesPerLap + (PassedCheckpoints + 1) / 2;
    // Only the incremental credit survives the stage cap.
    public float ZoneCredit => Mathf.Max(0f, StyleCreditFor(zoneStartScore + ZonePoints) - StyleCreditFor(zoneStartScore));
    public float ZonePoints => driftScore == null ? 0f : Mathf.Max(0, driftScore.TotalDriftScore - zoneStartScore);
    // The HUD applies this total only once a zone has closed. Raw splits
    // and saved results continue to use the original timing model.
    public float CompletedCredit { get; private set; }
    private float zoneStartScore;
    public float BestTime { get; private set; }
    public float BestRawTime { get; private set; }
    public float BestDriftScore { get; private set; }
    public float? Delta { get; private set; }
    public bool NewBest { get; private set; }
    public bool TrackReady { get; private set; }

    public sealed class RunResult
    {
        public readonly float Time, RawTime, DriftScore, StyleCredit, Best, CompletedAt;

        public float FinalAdjustedTime => Time;

        public readonly float? Gap;
        public readonly bool IsNewBest;
        public readonly int Rank;
        public readonly StageLeaderboard Board;

        public RunResult(float rawTime, float score, float credit, float best, float? gap, bool isNewBest, float completedAt, int rank = 0, StageLeaderboard board = null)
        {
            RawTime = rawTime;
            DriftScore = score;
            StyleCredit = credit;
            Time = Mathf.Max(0f, rawTime - credit);
            Best = best;
            Gap = gap;
            IsNewBest = isNewBest;
            CompletedAt = completedAt;
            Rank = rank;
            Board = board ?? new StageLeaderboard();
        }
    }

    public RunResult LastResult { get; private set; }
    public float? LatestSplit => splits.Count > 0 ? splits[splits.Count - 1] : (float?)null;
    public string BestTimeKey => BuildBestTimeKey(gameObject.scene.path, CountCheckpoints());
    public string StageRecordKey => stageDefinition != null ? StageRecords.OverallKey(stageDefinition, CountCheckpoints()) : BestTimeKey + ".style2";

    public float StyleCreditFor(float score) => stageDefinition != null ? stageDefinition.CreditFor(score) : Mathf.Clamp(score / 2000f, 0f, 8f);

    private readonly List<float> splits = new List<float>();
    private float[] bestSplits = Array.Empty<float>();
    private string key;
    private bool hasBest;

    private void Start()
    {
        var checkpoints = new SortedSet<int>();
        bool start = false, finish = false;
        foreach (var trigger in FindObjectsByType<RaceTrigger>())
        {
            if (trigger.gameObject.scene != gameObject.scene)
                continue;
            if (trigger.raceTimer != null && trigger.raceTimer != this)
                continue;
            trigger.raceTimer = this;
            if (Application.isPlaying) CheckpointGate.Attach(trigger);
            if (trigger.triggerType == RaceTrigger.TriggerType.Checkpoint1)
                checkpoints.Add(trigger.checkpointIndex);
            else
            {
                start |= trigger.triggerType == RaceTrigger.TriggerType.StartFinish || trigger.triggerType == RaceTrigger.TriggerType.Start;
                finish |= trigger.triggerType == RaceTrigger.TriggerType.StartFinish || trigger.triggerType == RaceTrigger.TriggerType.Finish;
            }
        }

        TotalCheckpoints = checkpoints.Count;
        TrackReady = start && finish && TotalCheckpoints > 0;
        int expected = 1;
        foreach (int index in checkpoints)
            if (index != expected++)
                TrackReady = false;
        // Increment this suffix when the route or checkpoint positions change.
        key = StageRecordKey;
        StageRecords.PrepareVehicleRecords(stageDefinition, TotalCheckpoints, gameObject.scene.path);
        LoadRecords();
        ResetTimer();
    }

    private void LoadRecords()
    {
        var saved = StageRecords.Overall(stageDefinition, TotalCheckpoints, gameObject.scene.path);
        BestTime = saved.bestAdjustedTime;
        BestRawTime = saved.bestRawTime;
        BestDriftScore = saved.bestDriftScore;
        hasBest = saved.hasBest;
        bestSplits = saved.rawSplitsOfBestAdjusted;
    }

    public bool HasBest => hasBest;

    private void Update()
    {
        if (raceRunning)
            elapsedTime += Time.deltaTime;
    }

    public void StartRace()
    {
        if (!TrackReady || raceRunning || StartBlocked || LastResult != null)
            return;
        ResetTimer();
        raceRunning = true;
    }

    public void PassCheckpoint(int index)
    {
        if (!raceRunning || index != PassedCheckpoints + 1 || index > TotalCheckpoints)
            return;
        AddSplit();
        if (driftScore != null) driftScore.EndCombo();
        PassedCheckpoints++;
        if (InDriftZone) zoneStartScore = driftScore != null ? driftScore.TotalDriftScore : 0f;
        else CompletedCredit = driftScore != null ? StyleCreditFor(driftScore.TotalDriftScore) : 0f;
    }

    private void AddSplit()
    {
        int index = splits.Count;
        splits.Add(elapsedTime);
        Delta = index < bestSplits.Length ? elapsedTime - bestSplits[index] : (float?)null;
    }

    public void FinishRace()
    {
        if (!raceRunning || PassedCheckpoints != TotalCheckpoints || elapsedTime <= 0f)
            return;
        if (CurrentLap < TotalLaps)
        {
            AddSplit();
            if (driftScore != null)
            {
                driftScore.BeginLap();
                CompletedCredit = StyleCreditFor(driftScore.TotalDriftScore);
            }
            CurrentLap++;
            PassedCheckpoints = 0;
            return;
        }
        raceRunning = false;
        float score = driftScore != null ? driftScore.FinishRun() : 0f;
        float credit = StyleCreditFor(score);
        CompletedCredit = credit;
        float adjusted = Mathf.Max(0f, elapsedTime - credit);
        Delta = hasBest ? adjusted - BestTime : (float?)null;
        NewBest = !hasBest || adjusted < BestTime;
        BestRawTime = BestRawTime <= 0f ? elapsedTime : Mathf.Min(BestRawTime, elapsedTime);
        BestDriftScore = Mathf.Max(BestDriftScore, score);
        if (NewBest)
        {
            BestTime = adjusted;
            hasBest = true;
            bestSplits = splits.ToArray();
        }

        var vehicle = CurrentVehicle();
        int rank = StageLeaderboard.Submit(key, vehicle != null ? vehicle.displayName : null, adjusted, score);
        StageRecords.RecordVehicleRun(stageDefinition, TotalCheckpoints, vehicle != null ? vehicle.vehicleId : "", elapsedTime, score, credit, splits.ToArray());
        PlayerPrefs.SetString(key, JsonUtility.ToJson(new StageRecords.Record { hasBest = hasBest, bestAdjustedTime = BestTime, bestRawTime = BestRawTime, bestDriftScore = BestDriftScore, rawSplitsOfBestAdjusted = bestSplits }));
        PlayerPrefs.Save();
        LastResult = new RunResult(elapsedTime, score, credit, BestTime, Delta, NewBest, Time.unscaledTime, rank, StageLeaderboard.Read(key));
        PauseMenu.ShowStageResults(this);
    }

    public bool CrossStartFinish()
    {
        if (!TrackReady)
            return false;
        if (!raceRunning)
        {
            StartRace();
            return raceRunning;
        }

        if (PassedCheckpoints != TotalCheckpoints || elapsedTime <= 0f)
            return false;
        FinishRace();
        return true;
    }

    public void ResetTimer()
    {
        ResetRunState();
        LastResult = null;
    }

    private void ResetRunState()
    {
        if (driftScore != null)
            driftScore.ResetRun();
        elapsedTime = 0;
        CurrentLap = 1;
        PassedCheckpoints = 0;
        zoneStartScore = 0f;
        CompletedCredit = 0f;
        raceRunning = NewBest = false;
        Delta = null;
        splits.Clear();
    }

    public static string BuildBestTimeKey(string scenePath, int checkpointCount) => "Stagebound.Best." + scenePath + "." + checkpointCount + ".v1";

    private int CountCheckpoints()
    {
        var indices = new HashSet<int>();
        foreach (var trigger in FindObjectsByType<RaceTrigger>())
            if (trigger.gameObject.scene == gameObject.scene && (trigger.raceTimer == null || trigger.raceTimer == this) && trigger.triggerType == RaceTrigger.TriggerType.Checkpoint1)
                indices.Add(trigger.checkpointIndex);
        return indices.Count;
    }

    public void ResetBestTime()
    {
        // Delete just this route's record. HUD layout, opacity and other settings remain intact.
        PlayerPrefs.DeleteKey(BestTimeKey);
        PlayerPrefs.DeleteKey(StageRecordKey);
        PlayerPrefs.DeleteKey(StageRecordKey + StageLeaderboard.Suffix);
        StageRecords.ResetVehicles(stageDefinition, CountCheckpoints());
        PlayerPrefs.Save();
        BestTime = BestRawTime = BestDriftScore = 0;
        hasBest = false;
        bestSplits = Array.Empty<float>();
        Delta = null;
        NewBest = false;
    }

    private VehicleDefinition CurrentVehicle()
    {
        foreach (var rig in FindObjectsByType<VehicleRigLoader>())
            if (rig.gameObject.scene == gameObject.scene && rig.CurrentDefinition != null)
                return rig.CurrentDefinition;
        return null;
    }

    public static string FormatTime(float time)
    {
        int ms = Mathf.FloorToInt(Mathf.Max(0, time) * 1000);
        return $"{ms / 60000:00}:{ms / 1000 % 60:00}.{ms % 1000:000}";
    }
}
