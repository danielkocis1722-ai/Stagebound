using TMPro;
using UnityEngine;

// Presentation only: scoring and style-to-time calculations stay authoritative.
public class DriftHUD : MonoBehaviour
{
    private RaceTimer race;
    private DriftScoreSystem score;
    private TMP_Text drift, style, debug;
    private CanvasGroup emphasis, callout;
    private TMP_Text instruction, total;
    private DriftCreditRoll reward;
    private RectTransform banner, progress;
    private int shownCheckpoint;
    private float bannerTime;
    private static readonly Color Mint = StageboundMenuUI.Mint;
    private const float StartDuration = 1.65f;

    public DraggableHUDPanel Panel { get; private set; }

    public void Initialize(RectTransform parent, RaceTimer timer, DriftScoreSystem scoring)
    {
        race = timer;
        score = scoring;
        var panel = StageboundMenuUI.Panel(parent, "Drift style", Vector2.zero, new Vector2(32, 42),
            new Vector2(360, 198), new Color32(8, 16, 25, 190));
        StageboundMenuUI.Panel(panel, "Combo track", Vector2.up, Vector2.zero, new Vector2(360, 5), new Color32(52, 74, 88, 255));
        progress = StageboundMenuUI.Panel(panel, "Combo fill", Vector2.up, Vector2.zero, new Vector2(360, 5), Mint);
        drift = StageboundMenuUI.Text(panel, "DRIFT", 23, new Vector2(20, -17), new Vector2(328, 117), Color.white);
        emphasis = drift.gameObject.AddComponent<CanvasGroup>();
        StageboundMenuUI.Panel(panel, "Score line", Vector2.up, new Vector2(20, -132), new Vector2(320, 1), new Color32(157, 174, 193, 95));
        total = StageboundMenuUI.Text(panel, "", 19, new Vector2(20, -145), new Vector2(165, 49), Color.white);
        style = StageboundMenuUI.Text(panel, "", 19, new Vector2(180, -145), new Vector2(160, 49), Mint);
        style.alignment = TextAlignmentOptions.TopRight;
        foreach (var text in new[] { drift, style, total })
        {
            text.outlineWidth = .12f;
            text.outlineColor = new Color32(5, 10, 16, 230);
        }
        banner = StageboundMenuUI.Panel(parent, "Drift zone callout", new Vector2(.5f, 1), new Vector2(0, -184),
            new Vector2(452, 116), new Color32(5, 14, 23, 218));
        callout = banner.gameObject.AddComponent<CanvasGroup>();
        callout.alpha = 0;
        callout.blocksRaycasts = false;
        for (int i = 0; i < 3; i++)
        {
            var slash = InstrumentCluster.Bar(banner, "Speed stripe", new Vector2(-210 + i * 10, 0), new Vector2(6, 116), Mint);
            slash.rectTransform.localRotation = Quaternion.Euler(0, 0, -12);
        }
        reward = new DriftCreditRoll(banner, new Vector2(10, 15));
        instruction = InstrumentCluster.Label(banner, "", 17, new Vector2(10, -33), new Vector2(392, 29), Color.white);
        Canvas.ForceUpdateCanvases();
        Panel = panel.gameObject.AddComponent<DraggableHUDPanel>();
        Panel.backgroundOpacity = .72f;
        if (Application.isPlaying) Panel.Initialize("Stagebound.HUD.Drift.v2");
        debug = StageboundMenuUI.Text(parent, "Drift debug", 16, new Vector2(20, -220), new Vector2(620, 350), Color.white);
        debug.outlineWidth = .2f;
        debug.outlineColor = Color.black;
        debug.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (score == null || race == null || drift == null)
            return;
        var t = score.Telemetry;
        bool zone = race.InDriftZone;
        bool active = zone && score.ComboActive;
        bool bank = zone && !active && race.ZonePoints > 0 && Time.unscaledTime - score.LastBankedAt < 2f && score.LastBankedScore > 0;
        string end = race.PassedCheckpoints == race.TotalCheckpoints ? "FINISH" : $"CP {race.PassedCheckpoints + 1:00}";
        if (!race.raceRunning)
        {
            shownCheckpoint = 0;
            bannerTime = 0;
        }
        else if (shownCheckpoint != race.PassedCheckpoints)
        {
            shownCheckpoint = race.PassedCheckpoints;
            bannerTime = zone ? StartDuration : DriftCreditRoll.Duration;
            if (zone) reward.ShowStart();
            else reward.ShowReward(race.ZonePoints, race.ZoneCredit);
            instruction.text = zone ? $"ZONE {race.ZoneNumber:00}   /   SCORE UNTIL {end}" : $"ZONE {race.ZoneNumber:00}   /   COMPLETE";
            StageboundPresentation.Sound(zone ? StageboundPresentation.Cue.Go : StageboundPresentation.Cue.Confirm);
        }
        bannerTime = Mathf.Max(0, bannerTime - Time.deltaTime);
        float elapsed = (zone ? StartDuration : DriftCreditRoll.Duration) - bannerTime;
        if (!zone && bannerTime > 0) reward.Render(elapsed);
        float enter = Mathf.SmoothStep(0, 1, elapsed / .16f);
        callout.alpha = enter * Mathf.SmoothStep(0, 1, bannerTime / .32f);
        banner.localScale = Vector3.one * Mathf.Lerp(1.18f, 1f, enter);
        banner.anchoredPosition = new Vector2(0, -184 + 20 * (1f - callout.alpha));

        emphasis.alpha = zone ? 1f : .85f;
        progress.localScale = new Vector3(active ? Mathf.InverseLerp(1f, score.MaxCombo, score.CurrentComboMultiplier) : 0f, 1, 1);
        string state = active ? "LIVE" : bank ? "BANKED" : "READY";
        drift.text = zone
            ? $"<size=16><color=#5BFFBF>ZONE {race.ZoneNumber:00}   /   {state}</color></size>\n<size=43>{race.ZonePoints:N0}</size>   <size=25><color=#5BFFBF>\u00d7{score.CurrentComboMultiplier:0.0}</color></size>\n<size=16>{(active ? t.CurrentDriftAngle : 0):0}\u00b0   /   UNTIL {end}</size>"
            : $"<size=16><color=#9DAEC1>DRIFT ZONES   /   {race.ZoneNumber:00} OF {race.ZoneCount:00}</color></size>\n<size=34>{(race.PassedCheckpoints < race.TotalCheckpoints ? "NEXT  " + end : "FINISH")}</size>\n<size=16>{(race.PassedCheckpoints < race.TotalCheckpoints ? "SCORING STARTS AT THE GATE" : "ALL ZONES COMPLETE")}</size>";
        total.text = $"<size=13><color=#9DAEC1>TOTAL DRIFT</color></size>\n{score.TotalDriftScore:N0} PTS";
        style.text = $"<size=13><color=#9DAEC1>STYLE CREDIT</color></size>\n-{score.StyleCredit:0.000} s";
        debug.gameObject.SetActive(score.showDebug);
        if (score.showDebug)
            debug.text = $"DRIFT DEBUG | {t.IsDrifting} | DIR {t.DriftDirection}\n" + $"ANGLE {t.VehicleSlipAngle:0.0}° | SPEED {t.CurrentDriftSpeed:0.0} | FORWARD {t.ForwardSpeedKmh:0.0} km/h\n" + $"YAW {t.CurrentYawRate:0.0}°/s | REAR GROUNDED {t.RearGrounded}\n" + $"BL FWD {t.BLForwardSlip:0.000} SIDE {t.BLSidewaysSlip:0.000}\n" + $"BR FWD {t.BRForwardSlip:0.000} SIDE {t.BRSidewaysSlip:0.000}\n" + $"ANGLE x{score.CurrentAngleMultiplier:0.00} SPEED x{score.CurrentSpeedMultiplier:0.00} COMBO x{score.CurrentComboMultiplier:0.00}\n" + $"ACTIVE {score.ActiveComboScore:0} BANKED {score.BankedDriftScore:0} CREDIT {score.StyleCredit:0.000}s\n" + $"AREA EXHAUSTED {score.AreaBudgetExhausted}";
    }
}
