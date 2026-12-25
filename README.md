<picture>
  <source media="(prefers-color-scheme: dark)" srcset="./.github/art/dark.png">
  <img src="./.github/art/light.png" alt="A coupe drifting past race flags and a striped kerb." width="100%">
</picture>

# Stagebound

Pick a car, learn a circuit and chase a cleaner lap. Stagebound is a Unity driving project where I tune how a car enters a drift, carries speed and settles back into a straight line.

**Unity 6000.6.7f1** · C# · Time attack · Drift scoring

### Drive a stage

Open the repository root in Unity Hub with the editor version in [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt). Let Unity finish importing the project, open [MainMenu](Assets/Scenes/MainMenu.unity) and enter Play mode.

Choose **Play** or **Car Select**, browse the vehicles, then select **Continue**. Pick a stage and press **Start**. Follow the checkpoints in order and cross the finish to record a time.

| Stage | Scene |
| --- | --- |
| South Loop | [SampleScene](Assets/Scenes/SampleScene.unity) |
| Track Comple Circuit | [TrackCompleCircuit](Assets/Scenes/TrackCompleCircuit.unity) |

### Under the hood

**Handling** · Start with [CarController](Assets/Scripts/CarController.cs) and the [vehicle catalogue](Assets/Scripts/VehicleCatalog.cs). The [handling notes](Docs/HandlingRefinement.md) explain the tuning decisions.

**Timing** · [RaceTimer](Assets/Scripts/RaceTimer.cs) tracks the run. [Stage records](Assets/Scripts/StageRecords.cs) keep results separate across stages.

**Drifting** · [DriftTelemetry](Assets/Scripts/DriftTelemetry.cs) and [DriftScoreSystem](Assets/Scripts/DriftScoreSystem.cs) cover the measurements and scoring.

[Menu flow](Docs/MenuAndRaceFlow.md) · [Adding a stage](Docs/Stages.md) · [Project notes](Docs)
