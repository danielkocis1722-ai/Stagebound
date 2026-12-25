using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Presentation only: all values are the immutable, already-recorded finish snapshot.
public sealed class StageResultsPanel : MonoBehaviour
{
    private RectTransform content;
    private TMP_Text stage, vehicle, finalTime, rawTime, driftScore, styleCredit, bestTime, badge, gap, notice;
    private LeaderboardView leaderboard;
    private TMP_Text place;
    private Button restart, stages, mainMenu;
    private InputSystemUIInputModule inputModule;
    private bool ownsFocus, previousDeselect;
    private float acceptInputAfter;
    private CanvasGroup reveal;
    private float revealTime;
    private DriftCreditRoll finalZone;
    private RectTransform finalZoneRoot;
    public RaceTimer.RunResult DisplayedResult { get; private set; }

    public static StageResultsPanel Create(Transform parent, Action onRestart, Action onStages, Action onMenu)
    {
        var root = StageboundMenuUI.Panel(parent, "Stage Results", new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, new Color32(6, 11, 18, 255));
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;
        root.GetComponent<Image>().raycastTarget = true;
        var panel = root.gameObject.AddComponent<StageResultsPanel>();
        panel.Build(onRestart, onStages, onMenu);
        root.gameObject.SetActive(false);
        return panel;
    }

    private TMP_Text Label(Transform parent, string value, float size, float x, float y, float width, float height, Color color)
    {
        var label = StageboundMenuUI.Text(parent, value, size, new Vector2(x, -y), new Vector2(width, height), color);
        label.overflowMode = TextOverflowModes.Ellipsis;
        return label;
    }

    private void Build(Action onRestart, Action onStages, Action onMenu)
    {
        content = StageboundMenuUI.Panel(transform, "Results Content", new Vector2(.5f, .5f), Vector2.zero, new Vector2(1480, 860), new Color32(10, 18, 29, 255));
        reveal = content.gameObject.AddComponent<CanvasGroup>();
        Label(content, "STAGEBOUND  /  RESULTS", 20, 40, 28, 900, 32, StageboundMenuUI.Muted);
        StageboundMenuUI.Panel(content, "Header rule", new Vector2(0, 1), new Vector2(40, -78), new Vector2(1400, 1), new Color32(91, 255, 191, 75));
        stage = Label(content, "", 48, 40, 100, 1400, 65, Color.white);
        vehicle = Label(content, "", 19, 40, 172, 1400, 32, StageboundMenuUI.Muted);

        StageboundMenuUI.Panel(content, "Final time accent", new Vector2(0, 1), new Vector2(40, -252), new Vector2(4, 156), StageboundMenuUI.Mint);
        Label(content, "FINAL TIME", 22, 68, 246, 720, 35, StageboundMenuUI.Mint);
        finalTime = Label(content, "", 77, 60, 282, 409, 109, Color.white);
        leaderboard = new LeaderboardView(content, 800, 231, false);
        place = Label(content, "", 23, 800, 603, 640, 40, StageboundMenuUI.Mint);
        place.alignment = TextAlignmentOptions.Right;
        badge = Label(content, "", 22, 474, 250, 300, 41, StageboundMenuUI.Mint);
        gap = Label(content, "", 19, 474, 302, 282, 92, StageboundMenuUI.Muted);
        gap.textWrappingMode = TextWrappingModes.Normal;

        rawTime = Metric("RAW TIME", 40, 432, Color.white);
        driftScore = Metric("DRIFT SCORE", 399, 432, Color.white);
        styleCredit = Metric("STYLE CREDIT", 40, 522, StageboundMenuUI.Mint);
        bestTime = Metric("BEST TIME", 399, 522, StageboundMenuUI.Mint);
        Label(content, "RAW TIME  −  STYLE CREDIT  =  FINAL TIME", 16, 40, 618, 1400, 28, StageboundMenuUI.Muted);

        restart = StageboundMenuUI.Button(content, "RESTART STAGE", new Vector2(40, -700), new Vector2(448, 64), () => { if (Time.unscaledTime >= acceptInputAfter) onRestart?.Invoke(); });
        stages = StageboundMenuUI.Button(content, "STAGE SELECT", new Vector2(516, -700), new Vector2(448, 64), () => { if (Time.unscaledTime >= acceptInputAfter) onStages?.Invoke(); });
        mainMenu = StageboundMenuUI.Button(content, "MAIN MENU", new Vector2(992, -700), new Vector2(448, 64), () => { if (Time.unscaledTime >= acceptInputAfter) onMenu?.Invoke(); });
        var buttons = new[] { restart, stages, mainMenu };
        for (int i = 0; i < buttons.Length; i++)
        {
            var previous = buttons[(i + 2) % 3];
            var next = buttons[(i + 1) % 3];
            buttons[i].navigation = new Navigation { mode = Navigation.Mode.Explicit,
                selectOnLeft = previous, selectOnUp = previous, selectOnRight = next, selectOnDown = next };
        }
        notice = Label(content, "", 18, 40, 660, 1400, 30, new Color32(255, 160, 140, 255));
        Label(content, "ARROWS / D-PAD  NAVIGATE     ·     ENTER / CROSS  CONFIRM", 16, 40, 802, 1400, 28, StageboundMenuUI.Muted);
    }

    private TMP_Text Metric(string title, float x, float y, Color valueColor)
    {
        var card = StageboundMenuUI.Panel(content, title, new Vector2(0, 1), new Vector2(x, -y), new Vector2(344, 82), new Color32(15, 27, 39, 255));
        Label(card, title, 15, 18, 9, 300, 24, StageboundMenuUI.Muted);
        return Label(card, "", 30, 18, 32, 312, 44, valueColor);
    }

    public void Show(StageDefinition definition, string carName, RaceTimer.RunResult result, RaceTimer race = null)
    {
        if (result == null) throw new ArgumentNullException(nameof(result));
        DisplayedResult = result;
        // TMP needs an active hierarchy before the last zone builds its outline material.
        gameObject.SetActive(true);
        // An odd last checkpoint leaves the final drift zone open until finish.
        bool endsInZone = race != null && (race.PassedCheckpoints & 1) != 0 && race.driftScore != null;
        if (endsInZone && finalZoneRoot == null)
        {
            finalZoneRoot = InstrumentCluster.Rect(content, "Final drift zone", new Vector2(540, 391), new Vector2(395, 70));
            finalZoneRoot.localScale = Vector3.one * .78f;
            finalZone = new DriftCreditRoll(finalZoneRoot, Vector2.zero);
        }
        if (finalZoneRoot != null) finalZoneRoot.gameObject.SetActive(endsInZone);
        if (endsInZone) finalZone.ShowReward(race.ZonePoints, race.ZoneCredit);
        leaderboard.Show(result.Board, result.Rank);
        place.text = result.Rank > 0 ? $"THIS RUN   /   #{result.Rank:00}" : "THIS RUN   /   OUTSIDE TOP 5";
        // A finish-frame handbrake/confirm press must not immediately restart the stage.
        acceptInputAfter = Time.unscaledTime + .2f;
        revealTime = 0; reveal.alpha = Application.isPlaying ? 0 : 1;
        stage.text = definition != null ? definition.stageName.ToUpperInvariant() : "STAGE COMPLETE";
        vehicle.text = "STAGE COMPLETE  /  " + (definition != null ? definition.TypeLabel : "SINGLE RUN") + (string.IsNullOrEmpty(carName) ? "" : "  /  " + carName.ToUpperInvariant());
        finalTime.text = RaceTimer.FormatTime(result.FinalAdjustedTime);
        rawTime.text = RaceTimer.FormatTime(result.RawTime);
        driftScore.text = result.DriftScore.ToString("N0");
        styleCredit.text = "−" + result.StyleCredit.ToString("0.000") + " s";
        bestTime.text = RaceTimer.FormatTime(result.Best);
        badge.text = result.IsNewBest ? "NEW BEST" : "RUN COMPLETE";
        badge.color = result.IsNewBest ? StageboundMenuUI.Mint : Color.white;
        gap.text = !result.Gap.HasValue ? "Your first recorded finish." :
            result.Gap.Value < 0 ? Mathf.Abs(result.Gap.Value).ToString("0.000") + " s faster than your previous best." :
            result.Gap.Value == 0 ? "Matched your best time." : result.Gap.Value.ToString("0.000") + " s off your best time.";
        notice.text = "";
        inputModule = EventSystem.current != null ? EventSystem.current.GetComponent<InputSystemUIInputModule>() : null;
        if (inputModule != null && !ownsFocus)
        {
            previousDeselect = inputModule.deselectOnBackgroundClick;
            inputModule.deselectOnBackgroundClick = false;
            ownsFocus = true;
        }
        Fit();
        StageboundMenuUI.Select(restart);
    }

    public void ShowError(string message) => notice.text = message;

    private void Fit()
    {
        var parent = (RectTransform)transform;
        content.localScale = Vector3.one * Mathf.Clamp(Mathf.Min((parent.rect.width - 64) / 1480f, (parent.rect.height - 64) / 860f), .1f, 1f);
    }

    private void LateUpdate()
    {
        revealTime += Time.unscaledDeltaTime;
        if (finalZoneRoot != null && finalZoneRoot.gameObject.activeSelf && finalZone.Headline.enabled)
            finalZone.Render(revealTime);
        reveal.alpha = Mathf.SmoothStep(0, 1, revealTime / .28f);
        Fit();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        // Recover navigation after a mouse click or another component clearing selection.
        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null)
            StageboundMenuUI.Select(restart);
    }

    private void OnDisable()
    {
        if (ownsFocus && inputModule != null)
            inputModule.deselectOnBackgroundClick = previousDeselect;
        ownsFocus = false;
    }
}
