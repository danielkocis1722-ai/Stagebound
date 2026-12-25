using TMPro;
using UnityEngine;

// Presentation only: scoring and style-to-time calculations stay authoritative.
public class DriftHUD : MonoBehaviour
{
    private RaceTimer race;
    private DriftScoreSystem score;
    private TMP_Text checkpoints, delta, debug, clock, flyingCredit;
    public float DisplayedCredit { get; private set; }
    public float ClockPulse { get; private set; }
    private CanvasGroup callout;
    private DriftCreditRoll reward;
    private RectTransform banner;
    private int shownCheckpoint;
    private TMP_Text lapDigit, previousLap;
    private int shownLap;
    private float lapElapsed;
    private const float LapDuration = .38f, LapStep = 22f;
    private float bannerTime;
    private static readonly Color Mint = StageboundMenuUI.Mint;
    private const float BannerScale = 304f / 452f;

    public void Initialize(RectTransform parent, RaceTimer timer, DriftScoreSystem scoring, TMP_Text targetClock)
    {
        race = timer;
        score = scoring;
        clock = targetClock;
        var timing = clock.transform.parent;
        checkpoints = InstrumentCluster.Label(timing, "", 16, new Vector2(-85, -30), new Vector2(100, 26), Mint);
        checkpoints.alignment = TextAlignmentOptions.Left;
        delta = InstrumentCluster.Label(timing, "", 16, new Vector2(50, -30), new Vector2(170, 26), Color.white);
        delta.alignment = TextAlignmentOptions.Right;
        if (race.TotalLaps > 1)
        {
            checkpoints.fontSize = delta.fontSize = 14;
            checkpoints.rectTransform.anchoredPosition = new Vector2(-36, -30);
            checkpoints.rectTransform.sizeDelta = new Vector2(52, 26);
            delta.rectTransform.anchoredPosition = new Vector2(65, -30);
            delta.rectTransform.sizeDelta = new Vector2(140, 26);
            InstrumentCluster.Label(timing, "LAP", 14, new Vector2(-122, -30), new Vector2(30, 26), Mint);
            InstrumentCluster.Label(timing, $"/{race.TotalLaps}", 14, new Vector2(-82, -30), new Vector2(24, 26), Mint);

            // Clip only the changing digit so the label, total and split stay still.
            var window = InstrumentCluster.Rect(timing, "Lap roll", new Vector2(-96, -30), new Vector2(16, LapStep));
            window.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            shownLap = race.CurrentLap;
            lapDigit = InstrumentCluster.Label(window, shownLap.ToString(), 16, Vector2.zero, window.sizeDelta, Mint);
            previousLap = InstrumentCluster.Label(window, "", 16, Vector2.zero, window.sizeDelta, Mint);
            lapDigit.fontStyle = previousLap.fontStyle = FontStyles.Bold;
            previousLap.enabled = false;
            lapElapsed = LapDuration;
        }
        banner = StageboundMenuUI.Panel(parent, "Drift zone callout", new Vector2(.5f, 1), new Vector2(0, -132),
            new Vector2(452, 116), new Color32(5, 14, 23, 218));
        callout = banner.gameObject.AddComponent<CanvasGroup>();
        callout.alpha = 0;
        callout.blocksRaycasts = false;
        for (int i = 0; i < 3; i++)
        {
            var slash = InstrumentCluster.Bar(banner, "Speed stripe", new Vector2(-210 + i * 10, 0), new Vector2(6, 116), Mint);
            slash.rectTransform.localRotation = Quaternion.Euler(0, 0, -12);
        }
        reward = new DriftCreditRoll(banner, new Vector2(10, 0));
        flyingCredit = InstrumentCluster.Label(parent, "", 49, Vector2.zero, new Vector2(395, 70), Mint);
        flyingCredit.fontStyle = FontStyles.Bold | FontStyles.Italic;
        flyingCredit.enabled = false;
        debug = StageboundMenuUI.Text(parent, "Drift debug", 16, new Vector2(20, -220), new Vector2(620, 350), Color.white);
        debug.outlineWidth = .2f;
        debug.outlineColor = Color.black;
        debug.gameObject.SetActive(false);
    }

    private void PresentLap(float dt)
    {
        if (shownLap != race.CurrentLap)
        {
            bool advance = race.raceRunning && race.CurrentLap == shownLap + 1;
            previousLap.text = lapDigit.text;
            previousLap.enabled = advance;
            shownLap = race.CurrentLap;
            lapDigit.text = shownLap.ToString();
            lapElapsed = advance ? 0f : LapDuration;
            lapDigit.rectTransform.anchoredPosition = Vector2.zero;
            lapDigit.color = Mint;
        }
        if (lapElapsed >= LapDuration) return;

        lapElapsed += dt;
        float slide = Mathf.SmoothStep(0f, 1f, lapElapsed / LapDuration);
        previousLap.rectTransform.anchoredPosition = Vector2.down * (LapStep * slide);
        lapDigit.rectTransform.anchoredPosition = Vector2.up * (LapStep * (1f - slide));
        lapDigit.color = Color.Lerp(Color.white, Mint, slide * slide);
        if (lapElapsed >= LapDuration) previousLap.enabled = false;
    }

    public void Present(float dt)
    {
        if (race == null || reward == null)
            return;
        if (lapDigit != null)
        {
            PresentLap(dt);
            checkpoints.text = $"CP {race.PassedCheckpoints}/{race.TotalCheckpoints}";
        }
        else checkpoints.text = $"CP  {race.PassedCheckpoints:00}/{race.TotalCheckpoints:00}";
        float? gap = race.Delta;
        delta.text = gap.HasValue ? $"SPLIT  {gap.Value:+0.000;-0.000;0.000} s"
            : "SPLIT  " + (race.LatestSplit.HasValue ? RaceTimer.FormatTime(race.LatestSplit.Value) : "—");
        delta.color = !gap.HasValue ? Color.white : gap.Value <= 0 ? Mint : new Color32(255, 102, 111, 255);
        DisplayedCredit = race.CompletedCredit;
        ClockPulse = 0;
        bool flying = false;
        if (score == null) return;
        var t = score.Telemetry;
        bool zone = race.InDriftZone;
        float duration = zone ? DriftCreditRoll.RollEnd : DriftCreditRoll.Duration;
        if (!race.raceRunning)
        {
            shownCheckpoint = 0;
            bannerTime = 0;
        }
        else if (shownCheckpoint != race.PassedCheckpoints)
        {
            shownCheckpoint = race.PassedCheckpoints;
            // The player has already seen the score, so shorten the hold at the gate.
            bannerTime = zone ? duration : duration - .52f;
            if (zone) reward.ShowStart();
            else reward.ShowReward(race.ZonePoints, race.ZoneCredit);
            StageboundPresentation.Sound(zone ? StageboundPresentation.Cue.Go : StageboundPresentation.Cue.Confirm);
        }
        bannerTime = Mathf.Max(0, bannerTime - dt);
        float elapsed = duration - bannerTime;
        if (zone) reward.ShowScore(race.ZonePoints, score.ComboActive ? score.CurrentComboMultiplier : 1f, elapsed);
        else if (bannerTime > 0) reward.Render(elapsed);
        float enter = zone ? Mathf.SmoothStep(0, 1, elapsed / .16f) : 1f;
        callout.alpha = zone ? enter : Mathf.SmoothStep(0, 1, bannerTime / .32f);
        banner.localScale = Vector3.one * BannerScale * Mathf.Lerp(1.1f, 1f, enter);
        banner.anchoredPosition = new Vector2(0, -132 + 20 * (1f - callout.alpha));

        if (!zone && bannerTime > 0 && race.ZoneCredit > 0)
        {
            // Fly in canvas coordinates so a clock moved in HUD edit mode remains the target.
            float flight = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.48f, 1.94f, elapsed));
            float apply = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.84f, 2.26f, elapsed));
            DisplayedCredit = Mathf.Max(0, race.CompletedCredit - race.ZoneCredit * (1 - apply));
            ClockPulse = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.8f, 1.97f, elapsed))
                * Mathf.SmoothStep(0, 1, bannerTime / .42f);
            float handoff = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.34f, 1.48f, elapsed));
            callout.alpha *= 1f - handoff;
            flying = handoff > 0 && flight < 1;
            if (flying)
            {
                flyingCredit.text = reward.SecondsText;
                flyingCredit.rectTransform.position = Vector3.Lerp(reward.Viewport.position, clock.transform.position, flight);
                flyingCredit.rectTransform.localScale = Vector3.one * BannerScale * Mathf.Lerp(1f, .52f, flight);
                flyingCredit.alpha = handoff * (1f - Mathf.InverseLerp(.56f, 1f, flight));
            }
        }

        flyingCredit.enabled = flying;
        debug.gameObject.SetActive(score.showDebug);
        if (score.showDebug)
            debug.text = $"DRIFT DEBUG | {t.IsDrifting} | DIR {t.DriftDirection}\n" + $"ANGLE {t.VehicleSlipAngle:0.0}° | SPEED {t.CurrentDriftSpeed:0.0} | FORWARD {t.ForwardSpeedKmh:0.0} km/h\n" + $"YAW {t.CurrentYawRate:0.0}°/s | REAR GROUNDED {t.RearGrounded}\n" + $"BL FWD {t.BLForwardSlip:0.000} SIDE {t.BLSidewaysSlip:0.000}\n" + $"BR FWD {t.BRForwardSlip:0.000} SIDE {t.BRSidewaysSlip:0.000}\n" + $"ANGLE x{score.CurrentAngleMultiplier:0.00} SPEED x{score.CurrentSpeedMultiplier:0.00} COMBO x{score.CurrentComboMultiplier:0.00}\n" + $"ACTIVE {score.ActiveComboScore:0} BANKED {score.BankedDriftScore:0} CREDIT {score.StyleCredit:0.000}s\n" + $"AREA EXHAUSTED {score.AreaBudgetExhausted}";
    }
}
