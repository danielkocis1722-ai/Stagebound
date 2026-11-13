using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Owns only pre/post-run control locks. Driving tuning and race calculations stay elsewhere.
public sealed class RaceFlowPresentation : MonoBehaviour
{
    CarController car;
    RespawnManager respawn;
    RaceTimer race;
    bool savedDrivingBlocked;
    bool savedCountdownHeld;
    WheelCollider[] heldWheels;
    readonly float[] savedMotorTorque = new float[4], savedBrakeTorque = new float[4];
    bool held, finished;
    GameObject overlay;
    CanvasGroup group;
    TMP_Text number, subtitle;
    float remaining, goTime;
    int lastNumber;
    public bool CountingDown { get; private set; }

    void Awake()
    {
        car = GetComponent<CarController>();
        respawn = GetComponent<RespawnManager>();
        Hold();
    }

    IEnumerator Start()
    {
        // Let RaceTimer establish the existing trigger/checkpoint configuration first.
        yield return null;
        if (race != null || finished) yield break; // Restart/finish already owns the lifecycle.
        foreach (var timer in FindObjectsByType<RaceTimer>())
            if (timer.gameObject.scene == gameObject.scene) { race = timer; break; }
        BeginCountdown(race);
    }

    void Hold(bool allowRevving = false)
    {
        if (!held)
        {
            savedDrivingBlocked = car.DrivingBlocked;
            savedCountdownHeld = car.CountdownHeld;
            heldWheels = new[] { car.frontLeft, car.frontRight, car.backLeft, car.backRight };
            for (int i = 0; i < heldWheels.Length; i++)
                if (heldWheels[i] != null)
                {
                    savedMotorTorque[i] = heldWheels[i].motorTorque;
                    savedBrakeTorque[i] = heldWheels[i].brakeTorque;
                }
            held = true;
        }
        car.DrivingBlocked = true;
        car.CountdownHeld = allowRevving;
        // Parking brake commands hold the grid while gravity and suspension stay active.
        foreach (var wheel in heldWheels)
            if (wheel != null) { wheel.motorTorque = 0; wheel.brakeTorque = car.brakeTorque; }
    }

    void Release()
    {
        if (held && car != null)
        {
            for (int i = 0; i < heldWheels.Length; i++)
                if (heldWheels[i] != null)
                {
                    heldWheels[i].motorTorque = savedMotorTorque[i];
                    heldWheels[i].brakeTorque = savedBrakeTorque[i];
                }
            car.DrivingBlocked = savedDrivingBlocked;
            car.CountdownHeld = savedCountdownHeld;
        }
        held = false;
    }

    public void BeginCountdown(RaceTimer timer)
    {
        race = timer; finished = false; Hold(true);
        if (race != null) race.StartBlocked = true;
        CountingDown = true; remaining = 3f; goTime = 0; lastNumber = 0;
        if (overlay == null)
        {
            overlay = new GameObject("Stage start sequence", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            var canvas = overlay.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 80;
            var scaler = overlay.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            group = overlay.GetComponent<CanvasGroup>(); group.blocksRaycasts = false;
            var card = StageboundMenuUI.Panel(overlay.transform, "Countdown", new Vector2(.5f, .55f), Vector2.zero, new Vector2(320, 240), new Color32(6, 11, 18, 215));
            number = InstrumentCluster.Label(card, "3", 116, new Vector2(0, 15), new Vector2(280, 150), StageboundMenuUI.Mint);
            subtitle = InstrumentCluster.Label(card, "GET READY", 18, new Vector2(0, -82), new Vector2(300, 40), Color.white);
        }
        overlay.SetActive(true); group.alpha = 1;
    }

    void Update()
    {
        if (overlay == null) return;
        group.alpha = PauseMenu.IsPaused ? 0 : 1;
        if (PauseMenu.IsPaused || StageboundPresentation.IsTransitioning) return;
        if (CountingDown)
        {
            if (race == null || !race.TrackReady) { number.text = "—"; subtitle.text = "STAGE SETUP REQUIRED"; return; }
            int value = Mathf.Clamp(Mathf.CeilToInt(remaining), 1, 3);
            if (value != lastNumber) { lastNumber = value; number.text = value.ToString(); StageboundPresentation.Sound(StageboundPresentation.Cue.Tick); }
            subtitle.text = "GET READY";
            number.transform.localScale = Vector3.one * (1f + .06f * (remaining - Mathf.Floor(remaining)));
            remaining -= Time.unscaledDeltaTime;
            if (remaining > 0) return;
            CountingDown = false; race.StartBlocked = false;
            Release(); race.StartRace(); respawn.BeginStage(race);
            number.text = "GO"; subtitle.text = "FIND YOUR LINE"; goTime = .65f;
            StageboundPresentation.Sound(StageboundPresentation.Cue.Go);
        }
        else if (goTime > 0)
        {
            goTime -= Time.unscaledDeltaTime;
            group.alpha = Mathf.Clamp01(goTime / .4f);
            if (goTime <= 0) overlay.SetActive(false);
        }
    }

    public void Finish()
    {
        finished = true; CountingDown = false; goTime = 0; Hold();
        if (race != null) race.StartBlocked = true;
        if (overlay != null) overlay.SetActive(false);
        StageboundPresentation.Sound(StageboundPresentation.Cue.Finish);
    }

    public void Cancel()
    {
        CountingDown = false; Release();
        if (race != null) race.StartBlocked = false;
        if (overlay != null) overlay.SetActive(false);
    }
    void OnDisable() => Cancel();
    void OnDestroy() { if (overlay != null) Destroy(overlay); }
}
