using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

public class CarController : MonoBehaviour
{
    // WHEELS
    [Header("Wheel Colliders")]
    public WheelCollider frontLeft;
    public WheelCollider frontRight;
    public WheelCollider backLeft;
    public WheelCollider backRight;

    [Header("Visual Wheels")]
    public Transform frontLeftWheel;
    public Transform frontRightWheel;
    public Transform backLeftWheel;
    public Transform backRightWheel;

    // ENGINE
    [Header("Engine")]
    public float maxEngineTorque = 360f;
    public float idleRPM = 900f;
    public float redlineRPM = 7500f;
    public float engineRevUpSpeed = 9000f;
    public float engineRevDownSpeed = 5000f;
    [Min(0.1f)]
    public float engineThrottleResponse = 24f;
    public AnimationCurve torqueCurve = new AnimationCurve(new Keyframe(900f, 0.60f), new Keyframe(2000f, 0.84f), new Keyframe(3000f, 0.95f), new Keyframe(4000f, 1.00f), new Keyframe(5000f, 1.00f), new Keyframe(6000f, 0.90f), new Keyframe(7500f, 0.65f));

    // TRANSMISSION
    [Header("Transmission")]
    public float[] gearRatios =
    {
        4.20f,
        3.00f,
        2.10f,
        1.55f,
        1.20f
    };
    public float reverseRatio = 3.80f;
    public float finalDrive = 5.30f;
    [Range(0f, 1f)]
    public float drivetrainEfficiency = 0.90f;
    public float shiftDuration = 0.20f;
    [Range(0f, 1f), Tooltip("Front share of drive torque. 0 = RWD, 1 = FWD.")]
    public float frontDriveShare;

    public enum DifferentialMode
    {
        Open,
        LimitedSlip
    }

    [Header("Rear Differential")]
    public DifferentialMode differentialMode = DifferentialMode.LimitedSlip;
    [Range(0f, 1f)]
    public float lsdStrength = 0.6f;
    [Min(0.01f)]
    public float differentialResponse = 5f;

    // -1 = R
    //  0 = N
    //  1-5 = gear
    public int currentGear = 1;

    // CLUTCH
    [Header("Clutch")]
    [Range(0f, 1f)]
    public float launchClutchMin = 0.55f;
    public float launchClutchSpeed = 15f;
    public float clutchEngageSpeed = 4f;
    public float clutchDisengageSpeed = 12f;

    [Header("Manual Clutch")]
    [Tooltip("Engagement units/sec when releasing the pedal/button.")]
    [InspectorName("Manual Clutch Release Speed")]
    [Min(0.01f)]
    public float manualClutchEngageSpeed = 20f;
    [Tooltip("Disengagement units/sec when pressing the pedal/button.")]
    [InspectorName("Manual Clutch Press Speed")]
    [Min(0.01f)]
    public float manualClutchReleaseSpeed = 20f;
    [Tooltip("Total transmitted torque cap at the engine side, before gear/final-drive multiplication.")]
    [Min(0f)]
    public float maxClutchTorque = 1400f;
    [Tooltip("Nm per RPM of mismatch, before timestep-stable clutch relaxation.")]
    [Min(0f)]
    public float clutchCouplingStrength = 1.2f;
    [Range(0f, 1f)]
    public float clutchKickStrength = 1f;
    [FormerlySerializedAs("clutchKickEngineInertia")]
    [Tooltip("Effective flywheel inertia (kg m²). All clutch torque loads this engine state.")]
    [Min(0.05f)]
    public float engineInertia = 0.35f;

    public float EngineThrottle { get; private set; }
    public float LongitudinalAcceleration { get; private set; }
    public bool DynamicsSampleValid { get; private set; }

    // BRAKES
    [Header("Brakes")]
    public float brakeTorque = 8000f;
    [Tooltip("Front axle share of service braking. Handbrake and engine braking stay separate.")]
    [Range(0.3f, 0.8f)]
    public float frontBrakeBias = .5f;
    [Tooltip("Per-wheel ABS-style pressure control for normal brakes only. Configured by the selected vehicle.")]
    public ServiceBrakeAssist.Settings serviceBrakeAssist = new ServiceBrakeAssist.Settings();
    readonly ServiceBrakeAssist frontLeftBrake = new ServiceBrakeAssist();
    readonly ServiceBrakeAssist frontRightBrake = new ServiceBrakeAssist();
    readonly ServiceBrakeAssist rearLeftBrake = new ServiceBrakeAssist();
    readonly ServiceBrakeAssist rearRightBrake = new ServiceBrakeAssist();

    // Zadná ručná brzda
    public float handbrakeTorque = 15000f;

    // HANDBRAKE GRIP
    [Header("Handbrake Grip")]
    // Koľko rear gripu zostane počas handbrake.
    // Fraction of normal sideways stiffness retained at full handbrake.
    [Range(0.1f, 1f)]
    public float handbrakeRearGrip = 0.8f;

    // Ako rýchlo zadok stratí grip po stlačení X.
    public float handbrakeGripDropSpeed = .65f;

    // Ako rýchlo sa grip vráti po pustení.
    // Nižšia hodnota = menej snapu späť.
    public float handbrakeGripRecoverySpeed = 0.65f;

    [Header("Power Slip Grip")]
    [Tooltip("Maximum lateral stiffness reduction under measured driven-wheel slip and load. Set to zero to disable.")]
    [Range(0f, 0.12f)]
    public float powerSlipGripReduction = 0.08f;
    [Min(0.01f)]
    public float powerSlipGripResponse = 4f;

    [Header("Powered drift grip recovery")]
    [Tooltip("Return of the final non-handbrake rear grip multiplier, per second. Grip loss keeps the existing power/combined-slip response.")]
    [Min(.1f)]
    public float rearGripRecoveryResponse = .8f;
    [Min(.1f)]
    public float countersteerGripRecoveryResponse = 1.6f;
    [Min(.1f)]
    public float controlledDriftGripRecoveryResponse = .6f;
    [Min(0f)]
    public float driftGripEnterAngle = 10f;
    [Min(0f)]
    public float driftGripExitAngle = 7f;
    [SerializeField]
    private bool driftGripHeld;

    public bool DriftGripHeld => driftGripHeld;
    public bool DriftReleaseRecoveryActive => driftReleaseRecovery;

    [Header("Transient Powered Breakaway")]
    public bool enableCombinedSlip = true;
    [Min(0f)]
    public float combinedSlipStart = 0.10f;
    [Min(0.01f)]
    public float combinedSlipFull = 0.22f;
    [Range(0.85f, 1f)]
    public float minimumCombinedSlipMultiplier = 0.85f;
    [Min(0.01f)]
    public float combinedSlipResponse = 8f;
    [Tooltip("Blend back to the original drift-hold grip model over this body slip angle range.")]
    [Min(0f)]
    public float breakawayHandoffStartAngle = 8f;
    [Min(0.01f)]
    public float breakawayHandoffFullAngle = 18f;

    public float RearLeftCombinedSlipMultiplier { get; private set; } = 1f;
    public float RearRightCombinedSlipMultiplier { get; private set; } = 1f;
    public float CombinedSlipEntryWeight { get; private set; }
    public float VehicleSlipAngle { get; private set; }
    public float YawRate => rb != null ? rb.angularVelocity.y * Mathf.Rad2Deg : 0f;
    public float RearLeftGripMultiplier { get; private set; } = 1f;
    public float RearRightGripMultiplier { get; private set; } = 1f;
    public float HandbrakeGripMultiplier => currentHandbrakeGripMultiplier;
    public float RearLeftTorqueShare => rearLeftTorqueShare;
    public float DeliveredAxleTorque => backLeft.motorTorque + backRight.motorTorque + frontLeft.motorTorque + frontRight.motorTorque;
    public float EngineBrakeAxleTorque { get; private set; }
    public bool RevCutActive { get; private set; }
    public float LimiterFactor => RevCutActive ? 0f : 1f;
    private float cutTime;
    public bool IsShifting => shiftTimer > 0f;

    // STEERING
    [Header("Steering")]
    [Tooltip("Low-speed maximum inside-front-wheel angle.")]
    public float maxSteerAngle = 30f;
    [Tooltip("Inside-front-wheel limit above the steering lock fade speed.")]
    public float highSpeedMaxSteerAngle = 30f;
    public float fullLowSpeedLockKmh = 30f;
    public float highSpeedLockKmh = 80f;
    public bool useAckermannSteering = true;

    public float SteeringWheelbase { get; private set; }
    public float SteeringFrontTrack { get; private set; }

    public float steeringSpeed = 95f;
    [Tooltip("Wheel angle return/cross-center speed, including opposite player input. Degrees/sec.")]
    public float steeringReturnSpeed = 150f;

    // KEYBOARD SMOOTHING
    [Header("Keyboard Input Smoothing")]
    public float steeringInputSpeed = 2.0f;
    public float steeringInputReturnSpeed = 2.5f;
    public float throttleInputSpeed = 2.5f;
    public float throttleInputReturnSpeed = 3.0f;

    // CONTROLLER
    [Header("Controller")]
    [Range(0f, 0.3f)]
    public float steeringDeadzone = 0.06f;

    // Jemnejší stred analog sticku.
    // 1 = linear
    // 1.7 = jemné korekcie, plný stick stále = plný lock
    [FormerlySerializedAs("steeringExponent")]
    [Range(1f, 3f)]
    public float lowSpeedSteeringExponent = 1.4f;
    [Range(1f, 3f)]
    public float highSpeedSteeringExponent = 2.1f;
    [Min(1f)]
    public float fullSteeringCurveSpeed = 130f;
    [Tooltip("Earlier lateral tire response for small steering corrections, fading out before drift.")]
    [Range(0f, .35f)] public float corneringResponse;
    private float roadBite;
    private Vector4 baseLateralSlip;

    // CAR PHYSICS
    [Header("Car Physics")]
    public Vector3 centerOfMass = new Vector3(0f, -0.35f, 0f);

    // RUNTIME TELEMETRY
    [Header("Runtime Telemetry")]
    public float SpeedKmh;
    public float EngineRPM;
    [FormerlySerializedAs("ClutchEngagement")]
    [SerializeField, Range(0f, 1f)]
    private float finalClutchEngagement;

    public float ClutchEngagement => finalClutchEngagement;

    [Range(0f, 1f)]
    public float ClutchInput;

    public float AutomaticClutchEngagement => automaticClutchEngagement;
    public float ManualClutchEngagement => manualClutchEngagement;
    public float DrivetrainRPM { get; private set; }

    // Signed in engine/selected-gear coordinates, separate from RPM magnitude.
    public float SignedDrivetrainRPM { get; private set; }
    public float SignedRearWheelRPM => (backLeft.rpm + backRight.rpm) * .5f;
    public int GearDirection => currentGear == 0 ? 0 : currentGear > 0 ? 1 : -1;
    public float SignedLongitudinalSpeedKmh => rb != null ? Vector3.Dot(rb.linearVelocity, transform.forward) * 3.6f : 0f;
    public float ClutchRPMDifference => EngineRPM - SignedDrivetrainRPM;
    public bool ClutchKickActive => clutchKick.Active && ClutchKickTorque > 0.001f;
    public float ClutchKickTorque { get; private set; }
    public float ClutchCouplingTorque { get; private set; }
    // Read-only combustion output after throttle/limiter, before clutch and gears.
    public float EngineOutputTorque { get; private set; }
    public float ClutchEngagementRate { get; private set; }

    [Range(0f, 1f)]
    public float HandbrakeInput;
    [Range(-1f, 1f)]
    public float SteeringInput;
    [Range(0f, 1f)]
    public float ThrottleInput;
    [Range(0f, 1f)]
    public float BrakeInput;

    // GEAR TEXT
    public string CurrentGearText
    {
        get
        {
            if (currentGear == -1)
                return "R";
            if (currentGear == 0)
                return "N";
            return currentGear.ToString();
        }
    }

    // PRIVATE
    private Rigidbody rb;
    private bool runtimeInitialized;
    private float currentSteerAngle;
    private FrontAxleRecovery frontAxleRecovery;
    private float currentKeyboardSteering;
    private float currentKeyboardThrottle;
    private float shiftTimer;
    private float rearLeftNormalStiffness;
    private float rearRightNormalStiffness;
    private float currentHandbrakeGripMultiplier = 1f;
    private float rearLeftTorqueShare = 0.5f;
    private float leftPowerGrip = 1f, rightPowerGrip = 1f;
    private float leftRecoveredGrip = 1f, rightRecoveredGrip = 1f;
    private bool driftReleaseRecovery;
    private float automaticClutchEngagement = 1f, manualClutchEngagement = 1f;
    private bool clutchKickArmed;
    private float previousClutchInput;
    private int clutchKickGear;
    private float previousDriveRPM, previousDriveTorque, previousDriveRatio;
    private bool hasDriveSample;
    private readonly ClutchKickCoupling clutchKick = new ClutchKickCoupling();
    private Vector3 previousBodyVelocity, previousBodyPosition;

    // START
    private void Start()
    {
        rb = GetComponent<Rigidbody>();
        ActiveDrivingSource = Gamepad.current != null ? DrivingSource.Gamepad : DrivingSource.Keyboard;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        WheelInput = GetComponent<LogitechWheelInput>();
        if (WheelInput == null)
            WheelInput = gameObject.AddComponent<LogitechWheelInput>();
#endif
        frontAxleRecovery = GetComponent<FrontAxleRecovery>();
        rb.centerOfMass = centerOfMass;
        EngineRPM = idleRPM;
        automaticClutchEngagement = manualClutchEngagement = finalClutchEngagement = 1f;
        clutchKick.Cancel();
        ClutchCouplingTorque = ClutchKickTorque = ClutchEngagementRate = 0f;
        hasDriveSample = false;
        EngineThrottle = 0f;
        previousBodyVelocity = rb.linearVelocity;
        previousBodyPosition = rb.position;
        LongitudinalAcceleration = 0f;
        DynamicsSampleValid = false;
        // Zapamätáme si normálny rear sideways grip
        rearLeftNormalStiffness = backLeft.sidewaysFriction.stiffness;
        rearRightNormalStiffness = backRight.sidewaysFriction.stiffness;
        baseLateralSlip = new Vector4(frontLeft.sidewaysFriction.extremumSlip, frontRight.sidewaysFriction.extremumSlip,
            backLeft.sidewaysFriction.extremumSlip, backRight.sidewaysFriction.extremumSlip);
        runtimeInitialized = true;
        // Stabilnejší WheelCollider simulation
        if (frontLeft != null)
        {
            frontLeft.ConfigureVehicleSubsteps(5f, 12, 15);
        }
    }

    // UPDATE
    // Presentation lifecycle gate only; normal driving calculations remain unchanged.
    public bool DrivingBlocked { get; set; }
    public bool CountdownHeld { get; set; }
    private void Update()
    {
        if (DrivingBlocked && !CountdownHeld) return;
        UpdateDrivingSource();
        if (DrivingBlocked) return;
        HandleGearInput();
    }

    // FIXED UPDATE
    private void FixedUpdate()
    {
        if (DrivingBlocked)
        {
            if (CountdownHeld)
            {
                ReadInput();
                SteeringInput = BrakeInput = HandbrakeInput = 0f;
                currentKeyboardSteering = 0f;
                if (ClutchInput <= .5f) ThrottleInput = currentKeyboardThrottle = 0f;
                UpdateEngineThrottle();
                UpdateClutch();
                UpdateRevCut(ThrottleInput);
                FreeRev(ThrottleInput);
                hasDriveSample = false;
            }
            // The countdown gates driving, not suspension/contact simulation or wheel poses.
            UpdateLongitudinalAcceleration();
            SpeedKmh = rb.linearVelocity.magnitude * 3.6f;
            UpdateVisualWheels();
            return;
        }
        ReadInput();
        UpdateEngineThrottle();
        UpdateLongitudinalAcceleration();
        SpeedKmh = rb.linearVelocity.magnitude * 3.6f;
        UpdateClutch();
        UpdateEngineRPM();
        HandleSteering();
        HandleMotor();
        HandleBrakes();
        UpdateVisualWheels();
        if (shiftTimer > 0f)
        {
            shiftTimer -= Time.fixedDeltaTime;
        }
    }

    // Stage lifecycle reset only. No configuration or normal driving equations change.
    public void ResetStageRuntime()
    {
        DrivingBlocked = CountdownHeld = false;
        ThrottleInput = BrakeInput = ClutchInput = HandbrakeInput = SteeringInput = 0f;
        currentKeyboardThrottle = currentKeyboardSteering = currentSteerAngle = shiftTimer = 0f;
        EngineRPM = idleRPM;
        currentGear = 1;
        EngineThrottle = EngineOutputTorque = EngineBrakeAxleTorque = 0f;
        ClutchKickTorque = ClutchCouplingTorque = ClutchEngagementRate = 0f;
        automaticClutchEngagement = manualClutchEngagement = finalClutchEngagement = 1f;
        clutchKick.Cancel();
        clutchKickArmed = false;
        previousClutchInput = 0f;
        clutchKickGear = 0;
        previousDriveRPM = previousDriveTorque = previousDriveRatio = 0f;
        hasDriveSample = false;
        DrivetrainRPM = SignedDrivetrainRPM = SpeedKmh = LongitudinalAcceleration = VehicleSlipAngle = 0f;
        RevCutActive = false;
        cutTime = 0f;
        DynamicsSampleValid = false;
        var body = GetComponent<Rigidbody>();
        previousBodyVelocity = body != null ? body.linearVelocity : Vector3.zero;
        previousBodyPosition = transform.position;
        currentHandbrakeGripMultiplier = leftPowerGrip = rightPowerGrip = leftRecoveredGrip = rightRecoveredGrip = 1f;
        RearLeftCombinedSlipMultiplier = RearRightCombinedSlipMultiplier = RearLeftGripMultiplier = RearRightGripMultiplier = 1f;
        CombinedSlipEntryWeight = 0f;
        rearLeftTorqueShare = .5f;
        driftReleaseRecovery = false;
        frontLeftBrake.Reset(); frontRightBrake.Reset(); rearLeftBrake.Reset(); rearRightBrake.Reset();
        foreach (var wheel in new[] { frontLeft, frontRight, backLeft, backRight })
            if (wheel != null) wheel.motorTorque = wheel.brakeTorque = wheel.steerAngle = 0f;
        if (runtimeInitialized)
        {
            SetRoadBite(0f);
            var left = backLeft.sidewaysFriction;
            left.stiffness = rearLeftNormalStiffness;
            backLeft.sidewaysFriction = left;
            var right = backRight.sidewaysFriction;
            right.stiffness = rearRightNormalStiffness;
            backRight.sidewaysFriction = right;
            if (frontAxleRecovery != null) frontAxleRecovery.ResetRuntime();
        }
        observedPad = null;
        padActivityAnchor = Vector3.zero;
        UpdateVisualWheels();
    }

    public enum DrivingSource { Keyboard, Gamepad, Wheel }
    public DrivingSource ActiveDrivingSource { get; private set; }
    public LogitechWheelInput WheelInput { get; private set; }
    private Gamepad observedPad;
    private Vector3 padActivityAnchor;

    private void UpdateDrivingSource()
    {
        var keyboard = Keyboard.current;
        var pad = Gamepad.current;
        bool keyActivity = keyboard != null &&
            (keyboard.wKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame ||
             keyboard.aKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame ||
             keyboard.leftArrowKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame ||
             keyboard.spaceKey.wasPressedThisFrame || keyboard.qKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame);
        if (pad != observedPad)
        {
            observedPad = pad;
            padActivityAnchor = Vector3.zero;
        }

        bool padActivity = false;
        if (pad != null)
        {
            var axes = new Vector3(pad.leftStick.x.ReadValue(), pad.rightTrigger.ReadValue(), pad.leftTrigger.ReadValue());
            var change = axes - padActivityAnchor;
            bool steerMoved = Mathf.Abs(change.x) >= .04f;
            bool throttleMoved = Mathf.Abs(change.y) >= .04f;
            bool brakeMoved = Mathf.Abs(change.z) >= .04f;
            padActivity = (steerMoved && Mathf.Abs(axes.x) >= .12f) ||
                (throttleMoved && axes.y >= .08f) || (brakeMoved && axes.z >= .08f) ||
                pad.buttonSouth.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame ||
                pad.buttonEast.wasPressedThisFrame ||
                pad.leftShoulder.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame;
            if (steerMoved) padActivityAnchor.x = axes.x;
            if (throttleMoved) padActivityAnchor.y = axes.y;
            if (brakeMoved) padActivityAnchor.z = axes.z;
        }

        bool wheelReady = WheelInput != null && WheelInput.CanDrive;
        if (keyActivity)
            ActiveDrivingSource = DrivingSource.Keyboard;
        else if (padActivity)
            ActiveDrivingSource = DrivingSource.Gamepad;
        else if (wheelReady && WheelInput.HasActivity)
            ActiveDrivingSource = DrivingSource.Wheel;
        else if ((ActiveDrivingSource == DrivingSource.Wheel && !wheelReady) ||
                 (ActiveDrivingSource == DrivingSource.Gamepad && pad == null))
            ActiveDrivingSource = pad != null ? DrivingSource.Gamepad : DrivingSource.Keyboard;
    }

    // INPUT
    private void ReadInput()
    {
        if (ActiveDrivingSource == DrivingSource.Wheel && WheelInput != null && WheelInput.CanDrive)
        {
            currentKeyboardSteering = currentKeyboardThrottle = 0f;
            SteeringInput = WheelInput.SteeringInput;
            ThrottleInput = WheelInput.ThrottleInput;
            BrakeInput = WheelInput.BrakeInput;
            ClutchInput = WheelInput.ClutchInput;
            HandbrakeInput = WheelInput.Handbrake ? 1f : 0f;
            return;
        }
        Gamepad gamepad = ActiveDrivingSource == DrivingSource.Keyboard ? null : Gamepad.current;
        // Square / west face button; keyboard remains usable with a pad connected.
        ClutchInput = (gamepad != null && gamepad.buttonWest.isPressed) || (Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed) ? 1f : 0f;
        // CONTROLLER / DUALSENSE
        if (gamepad != null)
        {
            currentKeyboardSteering = currentKeyboardThrottle = 0f;
            float steer = gamepad.leftStick.x.ReadValue();
            // R2 = throttle
            ThrottleInput = gamepad.rightTrigger.ReadValue();
            // L2 = brake
            BrakeInput = gamepad.leftTrigger.ReadValue();
            // X / Cross = handbrake
            HandbrakeInput = gamepad.buttonSouth.isPressed ? 1f : 0f;
            SteeringInput = ApplySteeringCurve(steer);
            return;
        }

        // KEYBOARD
        Keyboard keyboard = Keyboard.current;
        // Preserve the Horizontal axis bindings: A/D and left/right arrows.
        float rawSteering = keyboard == null ? 0f : ((keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) ? 1f : 0f) - ((keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) ? 1f : 0f);
        float rawThrottle = keyboard != null && keyboard.wKey.isPressed ? 1f : 0f;
        // -----------------------------
        // STEERING SMOOTHING
        // -----------------------------
        float steerChangeSpeed = Mathf.Abs(rawSteering) > 0.01f ? steeringInputSpeed : steeringInputReturnSpeed;
        currentKeyboardSteering = Mathf.MoveTowards(currentKeyboardSteering, rawSteering, steerChangeSpeed * Time.fixedDeltaTime);
        SteeringInput = currentKeyboardSteering;
        // -----------------------------
        // THROTTLE SMOOTHING
        // -----------------------------
        float throttleChangeSpeed = rawThrottle > currentKeyboardThrottle ? throttleInputSpeed : throttleInputReturnSpeed;
        currentKeyboardThrottle = Mathf.MoveTowards(currentKeyboardThrottle, rawThrottle, throttleChangeSpeed * Time.fixedDeltaTime);
        ThrottleInput = currentKeyboardThrottle;
        // S = normal brake
        BrakeInput = keyboard != null && keyboard.sKey.isPressed ? 1f : 0f;
        // SPACE = handbrake
        HandbrakeInput = keyboard != null && keyboard.spaceKey.isPressed ? 1f : 0f;
    }

    // CONTROLLER STEERING CURVE
    private float ApplySteeringCurve(float input)
    {
        float absoluteInput = Mathf.Abs(input);
        if (absoluteInput <= steeringDeadzone)
        {
            return 0f;
        }

        float normalizedInput = Mathf.Clamp01((absoluteInput - steeringDeadzone) / (1f - steeringDeadzone));
        // Shape precision near center progressively; never scale maximum lock.
        float speedBlend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(SpeedKmh / Mathf.Max(1f, fullSteeringCurveSpeed)));
        float exponent = Mathf.Lerp(lowSpeedSteeringExponent, highSpeedSteeringExponent, speedBlend);
        float curvedInput = Mathf.Pow(normalizedInput, exponent);
        // The pad axis already has a hardware dead zone. A little linear
        // response near centre avoids a dead spot followed by a sudden turn.
        float precision = normalizedInput * (.14f + .43f * normalizedInput);
        float blend = RoadWeight() * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.37f, .55f, normalizedInput)));
        return Mathf.Sign(input) * Mathf.Lerp(curvedInput, precision, blend);
    }

    // GEARS
    private void HandleGearInput()
    {
        // Circle can interrupt a shift. Only the gear changes instantly, not the car's velocity.
        var gamepad = ActiveDrivingSource == DrivingSource.Gamepad ? Gamepad.current : null;
        if (gamepad != null && gamepad.buttonEast.wasPressedThisFrame)
        {
            currentGear = currentGear == -1 ? 1 : -1;
            shiftTimer = Mathf.Min(shiftDuration, .08f);
            return;
        }

        if (shiftTimer > 0f)
            return;
        if (ActiveDrivingSource == DrivingSource.Wheel && WheelInput != null && WheelInput.CanDrive)
        {
            if (WheelInput.useHShifter)
            {
                if (WheelInput.TryGetSelectedGear(out int gear) && gear != currentGear && gear <= gearRatios.Length)
                {
                    currentGear = gear;
                    shiftTimer = shiftDuration;
                }
            }
            else if (WheelInput.ShiftUpPressed) ShiftUp();
            else if (WheelInput.ShiftDownPressed) ShiftDown();
            return;
        }
        if (gamepad != null)
        {
            // R1 = shift up
            if (gamepad.rightShoulder.wasPressedThisFrame)
            {
                ShiftUp();
            }

            // L1 = shift down
            if (gamepad.leftShoulder.wasPressedThisFrame)
            {
                ShiftDown();
            }

            return;
        }

        // KEYBOARD
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;
        if (keyboard.eKey.wasPressedThisFrame)
        {
            ShiftUp();
        }

        if (keyboard.qKey.wasPressedThisFrame)
        {
            ShiftDown();
        }
    }

    private void ShiftUp()
    {
        if (currentGear >= gearRatios.Length)
            return;
        currentGear++;
        shiftTimer = shiftDuration;
    }

    private void ShiftDown()
    {
        if (currentGear < 0)
            return;
        currentGear--;
        shiftTimer = shiftDuration;
    }

    private void UpdateLongitudinalAcceleration()
    {
        float dt = Time.fixedDeltaTime;
        Vector3 change = rb.linearVelocity - previousBodyVelocity;
        Vector3 positionError = rb.position - previousBodyPosition - previousBodyVelocity * dt;
        DynamicsSampleValid = change.magnitude <= 35f * dt && positionError.sqrMagnitude <= 4f;
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        float acceleration = DynamicsSampleValid ? Vector3.Dot(change / Mathf.Max(dt, .001f), forward) : 0f;
        LongitudinalAcceleration = DynamicsSampleValid ? Mathf.Lerp(LongitudinalAcceleration, Mathf.Clamp(acceleration, -20f, 20f), 1f - Mathf.Exp(-14f * dt)) : 0f;
        previousBodyVelocity = rb.linearVelocity;
        previousBodyPosition = rb.position;
    }

    private void UpdateEngineThrottle()
    {
        EngineThrottle = Mathf.Lerp(EngineThrottle, ThrottleInput, 1f - Mathf.Exp(-Mathf.Max(0.1f, engineThrottleResponse) * Time.fixedDeltaTime));
    }

    // CLUTCH
    private void UpdateClutch()
    {
        float targetClutch;
        if (currentGear == 0 || shiftTimer > 0f)
        {
            targetClutch = 0f;
        }
        else if (ThrottleInput > 0.05f && SpeedKmh < launchClutchSpeed)
        {
            float launchFactor = Mathf.InverseLerp(0f, launchClutchSpeed, SpeedKmh);
            targetClutch = Mathf.Lerp(launchClutchMin, 1f, launchFactor);
        }
        else
        {
            targetClutch = 1f;
        }

        float clutchSpeed = targetClutch > automaticClutchEngagement ? clutchEngageSpeed : clutchDisengageSpeed;
        automaticClutchEngagement = Mathf.MoveTowards(automaticClutchEngagement, targetClutch, clutchSpeed * Time.fixedDeltaTime);
        float manualTarget = 1f - Mathf.Clamp01(ClutchInput);
        float manualRate = manualTarget > manualClutchEngagement ? manualClutchEngageSpeed : manualClutchReleaseSpeed;
        manualClutchEngagement = Mathf.MoveTowards(manualClutchEngagement, manualTarget, Mathf.Max(0f, manualRate) * Time.fixedDeltaTime);
        float previousEngagement = finalClutchEngagement;
        finalClutchEngagement = automaticClutchEngagement * manualClutchEngagement;
        ClutchEngagementRate = (finalClutchEngagement - previousEngagement) / Time.fixedDeltaTime;
        if (ClutchInput > previousClutchInput + .01f)
            clutchKick.Cancel();
        // Require an actual disconnection, then a release. Holding or repeatedly
        // tapping a partly engaged clutch cannot continuously retrigger torque.
        if (ClutchInput > 0.5f && manualClutchEngagement <= 0.01f)
            clutchKickArmed = true;
        if (previousClutchInput > 0.5f && ClutchInput <= 0.5f)
        {
            if (clutchKickArmed && CanClutchKick() && ClutchRPMDifference > 0f)
            {
                clutchKick.Begin(ClutchEngagementRate);
                clutchKickGear = currentGear;
            }

            clutchKickArmed = false;
        }

        previousClutchInput = ClutchInput;
    }

    private bool CanClutchKick() => currentGear > 0 && !IsShifting && SpeedKmh >= launchClutchSpeed && ThrottleInput > 0.05f && HandbrakeInput <= 0.05f && BrakeInput <= 0.02f;

    // ENGINE RPM
    private void UpdateEngineRPM()
    {
        float effectiveThrottle = shiftTimer > 0f && ClutchInput <= 0.05f ? 0f : ThrottleInput;
        UpdateRevCut(effectiveThrottle);
        float shaftRPM = Mathf.Lerp(SignedRearWheelRPM, (frontLeft.rpm + frontRight.rpm) * .5f, frontDriveShare);
        SignedDrivetrainRPM = shaftRPM * GearDirection * Mathf.Abs(GetCurrentGearRatio()) * finalDrive;
        DrivetrainRPM = Mathf.Abs(SignedDrivetrainRPM);
        if (currentGear == 0 || shiftTimer > 0f || HandbrakeInput > .05f || ClutchEngagement <= .001f)
            FreeRev(effectiveThrottle);
    }

    // One cut signal drives combustion, engine sound and shift lights.
    private void UpdateRevCut(float pedal)
    {
        if (pedal <= .01f || EngineRPM < redlineRPM - 500f)
            RevCutActive = false;
        else if (RevCutActive)
        {
            cutTime += Time.fixedDeltaTime;
            // Under load the wheels can hold the crank near redline. Allow a
            // short firing pulse after 100 ms even if the shaft barely slows.
            if (cutTime >= .099f || (cutTime >= .059f && EngineRPM <= redlineRPM - 220f))
                RevCutActive = false;
        }
        else if (EngineRPM >= redlineRPM)
        {
            RevCutActive = true;
            cutTime = 0f;
        }
    }

    private void FreeRev(float pedal)
    {
        float speed = Mathf.InverseLerp(idleRPM, redlineRPM, EngineRPM);
        float throttle = RevCutActive || pedal <= .01f ? 0f : EngineThrottle;
        // The unloaded engine balances throttle against rising friction.
        float drive = engineRevUpSpeed * throttle * (1f - .22f * speed);
        float closedDrag = Mathf.Lerp(.38f, 1f, speed);
        float drag = engineRevDownSpeed * Mathf.Lerp(closedDrag, speed, Mathf.Clamp01(throttle * 5f))
            * (1f - throttle * throttle * throttle);
        EngineRPM = Mathf.Clamp(EngineRPM + (drive - drag) * Time.fixedDeltaTime, idleRPM, redlineRPM);
    }

    // ENGINE TORQUE
    private void HandleMotor()
    {
        if (frontDriveShare < 1f) UpdateDifferential();
        EngineOutputTorque = 0f;
        ClutchKickTorque = 0f;
        ClutchCouplingTorque = 0f;
        float torqueMultiplier = Mathf.Max(0f, torqueCurve.Evaluate(EngineRPM));
        EngineBrakeAxleTorque = 0f;
        // Neutral / shifting
        if (currentGear == 0 || shiftTimer > 0f)
        {
            clutchKick.Cancel();
            hasDriveSample = false;
            SetMotorTorque(0f);
            return;
        }

        // HANDBRAKE
        //
        // Toto je DÔLEŽITÉ:
        // počas handbrake motor nebojuje proti zadným brzdám.
        if (HandbrakeInput > 0.05f)
        {
            clutchKick.Cancel();
            hasDriveSample = false;
            SetMotorTorque(0f);
            return;
        }

        float gearRatio = GetCurrentGearRatio();
        EngineOutputTorque = maxEngineTorque * torqueMultiplier * EngineThrottle * LimiterFactor;
        // During fuel cut, apply crank drag through the clutch, so a connected
        // engine cannot bounce independently of the driven wheels.
        float coast = Mathf.InverseLerp(idleRPM, redlineRPM, EngineRPM) * Mathf.Clamp01(1f - EngineThrottle * 8f);
        float dragTorque = engineInertia * engineRevDownSpeed * (2f * Mathf.PI / 60f)
            * (RevCutActive ? .55f : .22f * coast * ClutchEngagement);
        float engineTorque = EngineOutputTorque - dragTorque;
        if (!CanClutchKick() || currentGear != clutchKickGear || ClutchInput > 0.5f)
            clutchKick.Cancel();
        // Preserve the normal idle floor, but never turn an opposing shaft into
        // forward overrun by taking its absolute RPM before clutch coupling.
        float clutchShaftRPM = SignedDrivetrainRPM < 0f ? SignedDrivetrainRPM : Mathf.Max(idleRPM, SignedDrivetrainRPM);
        float inertia = ReflectedWheelInertia(gearRatio);
        float transmitted = clutchKick.Step(EngineRPM, clutchShaftRPM, engineTorque, maxEngineTorque, maxClutchTorque, clutchCouplingStrength, clutchKickStrength, engineInertia, ClutchEngagement, Time.fixedDeltaTime, inertia, EstimateDrivetrainLoad(gearRatio, inertia));
        previousDriveRPM = SignedDrivetrainRPM;
        previousDriveTorque = transmitted;
        previousDriveRatio = gearRatio * GearDirection;
        hasDriveSample = true;
        ClutchCouplingTorque = transmitted;
        ClutchKickTorque = clutchKick.Active ? Mathf.Max(0f, clutchKick.SynchronizingTorque) : 0f;
        if (ClutchEngagement > .001f)
        {
            float deltaRPM = (engineTorque - transmitted) * Time.fixedDeltaTime / Mathf.Max(.05f, engineInertia) * (60f / (2f * Mathf.PI));
            // The uncoupled fraction loses RPM without braking the wheels.
            float freeDrag = (1f - EngineThrottle) * (1f - ClutchEngagement) * engineRevDownSpeed * Time.fixedDeltaTime;
            EngineRPM = Mathf.Clamp(EngineRPM + deltaRPM - freeDrag, idleRPM, redlineRPM);
        }

        // DRIVETRAIN
        float torqueScale = Mathf.Abs(gearRatio) * finalDrive * drivetrainEfficiency;
        // Negative clutch torque is passive wheel-to-engine overrun, not reverse
        // engine power. Wheel brakes oppose rotation without driving through zero.
        EngineBrakeAxleTorque = Mathf.Max(0f, -transmitted) * torqueScale;
        float wheelTorque = Mathf.Max(0f, transmitted) * GearDirection * torqueScale;
        SetMotorTorque(wheelTorque);
    }

    private void SetMotorTorque(float axleTorque)
    {
        // Open front differential. Keep the existing rear LSD and split total torque only once.
        float rear = axleTorque * (1f - frontDriveShare);
        frontLeft.motorTorque = frontRight.motorTorque = axleTorque * frontDriveShare * .5f;
        backLeft.motorTorque = rear * rearLeftTorqueShare;
        backRight.motorTorque = rear * (1f - rearLeftTorqueShare);
    }

    private float ReflectedWheelInertia(float gearRatio)
    {
        // Tire/chassis reaction is already included by EstimateDrivetrainLoad.
        // Reflect the physical rotating wheels here, rather than also adding a
        // slip-dependent chassis inertia to the same clutch solve. Counting that
        // contact load twice creates drive/overrun oscillation as traction changes.
        float axleInertia = .5f * (backLeft.mass * backLeft.radius * backLeft.radius + backRight.mass * backRight.radius * backRight.radius);
        if (frontDriveShare > 0f)
        {
            // The input speed is the same weighted sum as the output torque split.
            float front = .5f * (frontLeft.mass * frontLeft.radius * frontLeft.radius + frontRight.mass * frontRight.radius * frontRight.radius);
            float rearShare = 1f - frontDriveShare;
            axleInertia = 1f / (frontDriveShare * frontDriveShare / front + rearShare * rearShare / axleInertia);
        }
        float ratio = Mathf.Abs(gearRatio * finalDrive);
        return axleInertia / Mathf.Max(.001f, ratio * ratio * Mathf.Max(.01f, drivetrainEfficiency));
    }

    private float EstimateDrivetrainLoad(float gearRatio, float inertia)
    {
        if (!hasDriveSample || !Mathf.Approximately(previousDriveRatio, gearRatio * GearDirection))
            return 0f;
        // Infer tire/road resistance from the last applied torque and the actual
        // wheel acceleration, rather than assuming an unloaded spinning wheel.
        float acceleration = (SignedDrivetrainRPM - previousDriveRPM) * (2f * Mathf.PI / 60f) / Time.fixedDeltaTime;
        return Mathf.Clamp(previousDriveTorque - inertia * acceleration, -maxClutchTorque, maxClutchTorque);
    }

    private void UpdateDifferential()
    {
        bool leftGrounded = backLeft.GetGroundHit(out WheelHit leftHit);
        bool rightGrounded = backRight.GetGroundHit(out WheelHit rightHit);
        float target = differentialMode == DifferentialMode.Open ? 0.5f : RearTraction.TargetLeftShare(leftGrounded, rightGrounded, leftHit.forwardSlip, rightHit.forwardSlip, lsdStrength);
        rearLeftTorqueShare = differentialMode == DifferentialMode.Open ? 0.5f : RearTraction.Follow(rearLeftTorqueShare, target, differentialResponse, Time.fixedDeltaTime);
    }

    private float GetCurrentGearRatio()
    {
        if (currentGear == -1)
        {
            return reverseRatio;
        }

        if (currentGear <= 0)
        {
            return 0f;
        }

        int index = Mathf.Clamp(currentGear - 1, 0, gearRatios.Length - 1);
        return gearRatios[index];
    }

    // STEERING
    private void HandleSteering()
    {
        if (ActiveDrivingSource == DrivingSource.Wheel && WheelInput != null && WheelInput.CanDrive)
        {
            currentSteerAngle = WheelInput.RoadWheelTarget;
        }
        else
        {
            float lockBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(fullLowSpeedLockKmh, Mathf.Max(fullLowSpeedLockKmh + 1f, highSpeedLockKmh), SpeedKmh));
            float steeringLimit = Mathf.Lerp(maxSteerAngle, highSpeedMaxSteerAngle, lockBlend);
            float targetSteerAngle = SteeringInput * steeringLimit;
            float rate = Mathf.Abs(SteeringInput) > 0.01f && SteeringInput * currentSteerAngle >= 0f ? steeringSpeed : steeringReturnSpeed;
            // Allow quick lock for a reversing J-turn without speeding up forward countersteer.
            if (currentGear == -1 && ActiveDrivingSource == DrivingSource.Gamepad)
                rate = Mathf.Lerp(rate, Mathf.Max(rate, 220f), Mathf.InverseLerp(12f, 32f, -SignedLongitudinalSpeedKmh));
            // Opposite input crosses center at the configured return rate.
            currentSteerAngle = Mathf.MoveTowards(currentSteerAngle, targetSteerAngle, rate * Time.fixedDeltaTime);
        }
        UpdateSteeringGeometry();
        float leftAngle = currentSteerAngle, rightAngle = currentSteerAngle;
        if (useAckermannSteering)
            AckermannSteering.Calculate(currentSteerAngle, SteeringWheelbase, SteeringFrontTrack, out leftAngle, out rightAngle);
        frontLeft.steerAngle = leftAngle;
        frontRight.steerAngle = rightAngle;
    }

    private void UpdateSteeringGeometry()
    {
        Vector3 fl = frontLeft.transform.TransformPoint(frontLeft.center);
        Vector3 fr = frontRight.transform.TransformPoint(frontRight.center);
        Vector3 rear = (backLeft.transform.TransformPoint(backLeft.center) + backRight.transform.TransformPoint(backRight.center)) * 0.5f;
        SteeringWheelbase = Mathf.Abs(Vector3.Dot((fl + fr) * 0.5f - rear, transform.forward));
        SteeringFrontTrack = Mathf.Abs(Vector3.Dot(fr - fl, transform.right));
    }

    // BRAKES + HANDBRAKE
    private void HandleBrakes()
    {
        float normalBrake = Mathf.Clamp01(BrakeInput) * brakeTorque;
        // Preserve brakeTorque's historical per-wheel meaning at a 50/50 split.
        float frontServiceBrake = normalBrake * (2f * frontBrakeBias);
        float rearServiceBrake = normalBrake * (2f * (1f - frontBrakeBias));
        float rearHandbrake = HandbrakeInput * handbrakeTorque;
        // NORMAL BRAKE
        frontLeft.brakeTorque = frontLeftBrake.Apply(frontLeft, rb, frontServiceBrake, serviceBrakeAssist, false, Time.fixedDeltaTime) + EngineBrakeTorque(frontLeft, frontDriveShare * .5f);
        frontRight.brakeTorque = frontRightBrake.Apply(frontRight, rb, frontServiceBrake, serviceBrakeAssist, false, Time.fixedDeltaTime) + EngineBrakeTorque(frontRight, frontDriveShare * .5f);
        // REAR + HANDBRAKE
        backLeft.brakeTorque = rearLeftBrake.Apply(backLeft, rb, rearServiceBrake, serviceBrakeAssist, HandbrakeInput > .05f, Time.fixedDeltaTime) + rearHandbrake + EngineBrakeTorque(backLeft, (1f - frontDriveShare) * rearLeftTorqueShare);
        backRight.brakeTorque = rearRightBrake.Apply(backRight, rb, rearServiceBrake, serviceBrakeAssist, HandbrakeInput > .05f, Time.fixedDeltaTime) + rearHandbrake + EngineBrakeTorque(backRight, (1f - frontDriveShare) * (1f - rearLeftTorqueShare));
        // HANDBRAKE REAR GRIP
        UpdateSlipAngle();
        UpdateDriftGripState();
        UpdateRoadBite();
        float targetGripMultiplier = Mathf.Lerp(1f, handbrakeRearGrip, HandbrakeInput);
        float gripChangeSpeed = targetGripMultiplier < currentHandbrakeGripMultiplier ? handbrakeGripDropSpeed : handbrakeGripRecoverySpeed;
        currentHandbrakeGripMultiplier = Mathf.MoveTowards(currentHandbrakeGripMultiplier, targetGripMultiplier, gripChangeSpeed * Time.fixedDeltaTime);
        // Keep handbrake grip independent of powered-drift recovery.
        leftPowerGrip = UpdatePowerGrip(backLeft, leftPowerGrip);
        rightPowerGrip = UpdatePowerGrip(backRight, rightPowerGrip);
        float driftHandoff = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(breakawayHandoffStartAngle, Mathf.Max(breakawayHandoffStartAngle + 0.01f, breakawayHandoffFullAngle), Mathf.Abs(VehicleSlipAngle)));
        float speedGate = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(25f, 30f, SpeedKmh));
        float steeringGate = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.16f, Mathf.Abs(SteeringInput)));
        CombinedSlipEntryWeight = enableCombinedSlip && currentGear > 0 && !IsShifting && ClutchEngagement > 0.01f && BrakeInput <= 0.02f && HandbrakeInput <= 0.05f ? speedGate * steeringGate * (1f - driftHandoff) : 0f;
        RearLeftCombinedSlipMultiplier = UpdateCombinedSlip(backLeft, RearLeftCombinedSlipMultiplier);
        RearRightCombinedSlipMultiplier = UpdateCombinedSlip(backRight, RearRightCombinedSlipMultiplier);
        float leftTarget = currentHandbrakeGripMultiplier * Mathf.Lerp(leftPowerGrip, RearLeftCombinedSlipMultiplier, CombinedSlipEntryWeight);
        float rightTarget = currentHandbrakeGripMultiplier * Mathf.Lerp(rightPowerGrip, RearRightCombinedSlipMultiplier, CombinedSlipEntryWeight);
        if (HandbrakeInput > .05f)
        {
            leftTarget = Mathf.Min(leftTarget, leftRecoveredGrip);
            rightTarget = Mathf.Min(rightTarget, rightRecoveredGrip);
        }

        // Smooth the actual final multiplier, including released handbrake grip.
        // Applying the handbrake still follows the original drop/locking path.
        if (HandbrakeInput > .05f || SpeedKmh < 1f || SignedLongitudinalSpeedKmh < -2f)
            driftReleaseRecovery = false;
        else if (DriftGripHeld && currentHandbrakeGripMultiplier < .999f)
            driftReleaseRecovery = true;
        if (currentHandbrakeGripMultiplier >= .999f && leftRecoveredGrip >= .999f && rightRecoveredGrip >= .999f)
            driftReleaseRecovery = false;
        bool normalGrip = HandbrakeInput <= .05f && (currentHandbrakeGripMultiplier >= .999f || driftReleaseRecovery);
        if (SpeedKmh < 1f && HandbrakeInput <= .05f)
        {
            leftRecoveredGrip = leftTarget;
            rightRecoveredGrip = rightTarget;
        }

        leftRecoveredGrip = RecoverRearGrip(leftRecoveredGrip, leftTarget, normalGrip);
        rightRecoveredGrip = RecoverRearGrip(rightRecoveredGrip, rightTarget, normalGrip);
        RearLeftGripMultiplier = leftRecoveredGrip;
        RearRightGripMultiplier = rightRecoveredGrip;
        SetSidewaysStiffness(backLeft, rearLeftNormalStiffness * RearLeftGripMultiplier);
        SetSidewaysStiffness(backRight, rearRightNormalStiffness * RearRightGripMultiplier);
    }

    private float RoadWeight()
    {
        if (currentGear <= 0 || HandbrakeInput > .05f || DriftGripHeld) return 0f;
        float speed = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(40f, 90f, SpeedKmh));
        float slide = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4f, 10f, Mathf.Abs(VehicleSlipAngle)));
        // Preserve the rack through a fast left/right transition even when
        // the slip angle briefly crosses zero between two slides.
        float rotation = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(20f, 40f, Mathf.Abs(YawRate)));
        return speed * (1f - slide) * (1f - rotation);
    }

    private void UpdateRoadBite()
    {
        if (!runtimeInitialized || (corneringResponse <= 0f && roadBite == 0f)) return;
        float turn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.10f, .26f, Mathf.Abs(SteeringInput)));
        float target = corneringResponse * RoadWeight() * (1f - turn);
        float step = (target < roadBite ? 3f : 1f) * Time.fixedDeltaTime;
        SetRoadBite(Mathf.MoveTowards(roadBite, target, step));
    }

    private void SetRoadBite(float amount)
    {
        if (amount == roadBite) return;
        roadBite = amount;
        // Move the peak earlier without changing peak force, the sliding
        // plateau or the stiffness owned by drift and handbrake recovery.
        SetLateralPeak(frontLeft, baseLateralSlip.x * (1f - .75f * amount));
        SetLateralPeak(frontRight, baseLateralSlip.y * (1f - .75f * amount));
        SetLateralPeak(backLeft, baseLateralSlip.z * (1f - amount));
        SetLateralPeak(backRight, baseLateralSlip.w * (1f - amount));
    }

    private static void SetLateralPeak(WheelCollider wheel, float slip)
    {
        var curve = wheel.sidewaysFriction;
        curve.extremumSlip = slip;
        wheel.sidewaysFriction = curve;
    }

    private void UpdateSlipAngle()
    {
        Vector3 horizontal = Vector3.ProjectOnPlane(rb.linearVelocity, Vector3.up);
        VehicleSlipAngle = horizontal.sqrMagnitude > 1f ? Vector3.SignedAngle(Vector3.ProjectOnPlane(transform.forward, Vector3.up), horizontal, Vector3.up) : 0f;
    }

    private float RecoverRearGrip(float current, float target, bool smoothRecovery)
    {
        float deliberateRecovery = frontAxleRecovery != null && frontAxleRecovery.isActiveAndEnabled ? frontAxleRecovery.DeliberateRecoveryWeight : 0f;
        float ordinaryResponse = frontAxleRecovery != null && frontAxleRecovery.isActiveAndEnabled && frontAxleRecovery.IsControlledDrift ? controlledDriftGripRecoveryResponse : rearGripRecoveryResponse;
        float response = Mathf.Lerp(ordinaryResponse, countersteerGripRecoveryResponse, deliberateRecovery);
        return !smoothRecovery || target <= current ? target : RearTraction.Follow(current, target, response, Time.fixedDeltaTime);
    }

    private float EngineBrakeTorque(WheelCollider wheel, float share) => wheel.rpm * GearDirection > 0f ? EngineBrakeAxleTorque * share : 0f;

    private void UpdateDriftGripState()
    {
        // Handling-only hysteresis; DriftTelemetry/score detection is unchanged.
        float threshold = DriftGripHeld ? Mathf.Min(driftGripExitAngle, driftGripEnterAngle) : driftGripEnterAngle;
        driftGripHeld = SpeedKmh >= 28f && currentGear > 0 && HandbrakeInput <= .05f && BrakeInput <= .02f && Vector3.Dot(rb.linearVelocity, transform.forward) > 4f && backLeft.isGrounded && backRight.isGrounded && Mathf.Abs(VehicleSlipAngle) >= threshold;
    }

    private float UpdateCombinedSlip(WheelCollider wheel, float current)
    {
        float target = 1f;
        if (enableCombinedSlip && currentGear > 0 && !IsShifting && ClutchEngagement > 0.01f && BrakeInput <= 0.02f && HandbrakeInput <= 0.05f && wheel.GetGroundHit(out WheelHit hit))
            target = RearTraction.CombinedSlip(hit.forwardSlip, ThrottleInput, hit.force, rb.mass * Physics.gravity.magnitude * 0.25f, combinedSlipStart, combinedSlipFull, minimumCombinedSlipMultiplier);
        return RearTraction.Follow(current, target, combinedSlipResponse, Time.fixedDeltaTime);
    }

    private float UpdatePowerGrip(WheelCollider wheel, float current)
    {
        float target = 1f;
        if (currentGear > 0 && !IsShifting && HandbrakeInput <= 0.05f && BrakeInput <= 0.02f && wheel.GetGroundHit(out WheelHit hit))
        {
            float referenceLoad = rb.mass * Physics.gravity.magnitude * 0.25f;
            // Powered WheelHit slip can have either sign. Use magnitude only in
            // the latched drift, retaining the existing normal-driving model.
            float slip = DriftGripHeld && currentHandbrakeGripMultiplier >= .999f ? -Mathf.Abs(hit.forwardSlip) : hit.forwardSlip;
            target = RearTraction.PowerGrip(slip, hit.force, referenceLoad, ThrottleInput, wheel.forwardFriction.extremumSlip, powerSlipGripReduction);
        }

        return RearTraction.Follow(current, target, powerSlipGripResponse, Time.fixedDeltaTime);
    }

    private void SetSidewaysStiffness(WheelCollider wheel, float stiffness)
    {
        WheelFrictionCurve friction = wheel.sidewaysFriction;
        friction.stiffness = stiffness;
        wheel.sidewaysFriction = friction;
    }

    // VISUAL WHEELS
    private void UpdateVisualWheels()
    {
        UpdateWheel(frontLeft, frontLeftWheel);
        UpdateWheel(frontRight, frontRightWheel);
        UpdateWheel(backLeft, backLeftWheel);
        UpdateWheel(backRight, backRightWheel);
    }

    private void UpdateWheel(WheelCollider collider, Transform wheel)
    {
        if (collider == null || wheel == null)
        {
            return;
        }

        collider.GetWorldPose(out Vector3 position, out Quaternion rotation);
        wheel.position = position;
        wheel.rotation = rotation;
    }
}
