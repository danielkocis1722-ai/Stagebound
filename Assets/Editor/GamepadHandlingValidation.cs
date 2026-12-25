using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

// Batch Play Mode test. Run without -quit so the editor can enter Play Mode. Seed a rolling car once, then drive through normal pad inputs.
public static class GamepadHandlingValidation
{
    static Action Invoke(MonoBehaviour owner, string method) =>
        (Action)owner.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)
            .CreateDelegate(typeof(Action), owner);

    public static void Run()
    {
        if (!Application.isBatchMode || Application.isPlaying)
            throw new InvalidOperationException("Run with -batchmode -executeMethod GamepadHandlingValidation.Run");
        SessionState.SetBool(nameof(GamepadHandlingValidation), true);
        Schedule();
        EditorApplication.delayCall += EditorApplication.EnterPlaymode;
    }

    [InitializeOnLoadMethod]
    static void Schedule()
    {
        if (!Application.isBatchMode || !SessionState.GetBool(nameof(GamepadHandlingValidation), false)) return;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying || Time.frameCount < 3) return;
        EditorApplication.update -= Tick;
        SessionState.EraseBool(nameof(GamepadHandlingValidation));
        try
        {
            Validate();
            Debug.Log("HANDLING PASS");
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }

    static void Validate()
    {
        var old = InputSystem.settings;
        var settings = UnityEngine.Object.Instantiate(old);
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
        InputSystem.settings = settings;
        var pad = InputSystem.AddDevice<Gamepad>();
        try
        {
            var catalog = AssetDatabase.LoadAssetAtPath<VehicleCatalog>("Assets/Vehicles/VehicleCatalog.asset");
            foreach (var vehicle in catalog.vehicles)
            {
                float front = vehicle.vehicleId == "civic-ek9" ? 1f : vehicle.vehicleId == "skyline-r32-awd" ? .3f : 0f;
                Drive(pad, vehicle.config, false, front);
            }
            foreach (var name in new[] { "RX7", "SkylineR32", "AE86" })
            {
                var config = AssetDatabase.LoadAssetAtPath<VehicleConfig>($"Assets/Vehicles/Configs/{name}_VehicleConfig.asset");
                Drive(pad, config, false);
                Drive(pad, config, true);
            }
        }
        finally
        {
            InputSystem.RemoveDevice(pad);
            // Unity can destroy its temporary default when a replacement is installed.
            if (old != null) InputSystem.settings = old;
        }
    }

    static void Drive(Gamepad pad, VehicleConfig config, bool spin, float? expectedFront = null)
    {
        var scene = SceneManager.CreateScene(Guid.NewGuid().ToString(), new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        try
        {
            var physics = scene.GetPhysicsScene();
            if (!physics.IsValid() || physics == Physics.defaultPhysicsScene) throw new Exception("No isolated physics");
            var floor = new GameObject("Pad");
            SceneManager.MoveGameObjectToScene(floor, scene);
            floor.transform.position = Vector3.down * .5f;
            floor.AddComponent<BoxCollider>().size = new Vector3(1000, 1, 1000);
            var root = new GameObject(config.name);
            SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.position = Vector3.up * .7f;
            var body = root.AddComponent<Rigidbody>();
            var car = root.AddComponent<CarController>();
            var bar = root.AddComponent<AntiRollBar>();
            var recovery = root.AddComponent<FrontAxleRecovery>();
            T Child<T>() where T : Component
            {
                var obj = new GameObject(typeof(T).Name);
                obj.transform.SetParent(root.transform, false);
                return obj.AddComponent<T>();
            }
            car.frontLeft = bar.frontLeft = Child<WheelCollider>();
            car.frontRight = bar.frontRight = Child<WheelCollider>();
            car.backLeft = bar.rearLeft = Child<WheelCollider>();
            car.backRight = bar.rearRight = Child<WheelCollider>();
            config.ApplyTo(car, Child<BoxCollider>());
            Invoke(car, "Start")();
            Invoke(bar, "Awake")();
            Invoke(recovery, "Awake")();
            var update = Invoke(car, "Update");
            var drive = Invoke(car, "FixedUpdate");
            var balance = Invoke(bar, "FixedUpdate");
            var recover = Invoke(recovery, "FixedUpdate");
            float dt = Time.fixedDeltaTime;
            for (int i = 0; i < 100; i++) physics.Simulate(dt);
            if (expectedFront.HasValue)
            {
                float peak = 0f;
                for (int i = 0; i < 80; i++)
                {
                    InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = .8f });
                    InputSystem.Update();
                    update();
                    drive();
                    balance();
                    float total = car.DeliveredAxleTorque;
                    peak = Mathf.Max(peak, total);
                    float front = car.frontLeft.motorTorque + car.frontRight.motorTorque;
                    if (Mathf.Abs(front - total * expectedFront.Value) > .01f)
                        throw new Exception($"Incorrect drive split {config.name}: {front}/{total}");
                    physics.Simulate(dt);
                }
                if (peak < 1f || car.SignedLongitudinalSpeedKmh < 5f)
                    throw new Exception("No launch " + config.name);
                Debug.Log($"HANDLING {config.name} front={expectedFront:P0} launch={car.SignedLongitudinalSpeedKmh:F1}");
                car.currentGear = 0;
                drive();
                if (car.DeliveredAxleTorque != 0f) throw new Exception("Torque in neutral " + config.name);
                InputSystem.QueueStateEvent(pad, new GamepadState());
                InputSystem.Update();
                return;
            }
            body.linearVelocity = Vector3.forward * ((spin ? 78 : 100) / 3.6f);
            for (int i = 0; i < 20; i++) physics.Simulate(dt);
            car.currentGear = 3;
            car.EngineRPM = car.SignedRearWheelRPM * car.gearRatios[2] * car.finalDrive;
            car.SpeedKmh = body.linearVelocity.magnitude * 3.6f;
            float peakSlip = 0, heading = 0;
            bool reverse = false, turning = false, exiting = false;
            for (int i = 0; i < (spin ? 450 : 70); i++)
            {
                float steer = i < 25 ? .4f : 0f, gas = .3f;
                bool circle = false, brake = false;
                if (spin)
                {
                    brake = i >= 13 && heading < 110 && i < 65;
                    steer = heading < 110 ? 1 : 0;
                    gas = i < 13 ? 1 : 0;
                    if (!reverse && heading > 100 && car.SignedLongitudinalSpeedKmh < 0)
                        circle = reverse = true;
                    if (reverse)
                    {
                        if (car.SignedLongitudinalSpeedKmh < -35) turning = true;
                        if (turning && !exiting && heading >= 330) circle = exiting = true;
                        steer = turning && !exiting ? -1 : 0;
                        gas = exiting ? .6f : turning ? 0 : .8f;
                    }
                }
                var state = new GamepadState { leftStick = Vector2.right * steer, rightTrigger = gas };
                if (brake) state = state.WithButton(GamepadButton.South);
                if (circle) state = state.WithButton(GamepadButton.East);
                InputSystem.QueueStateEvent(pad, state);
                InputSystem.Update();
                update();
                if (car.currentGear != (exiting ? 1 : reverse ? -1 : 3))
                    throw new Exception($"{config.name} incorrect gear {car.currentGear} at step {i}");
                drive();
                balance();
                if (recovery.enabled) recover();
                physics.Simulate(dt);
                heading += car.YawRate * dt;
                peakSlip = Mathf.Max(peakSlip, Mathf.Abs(car.VehicleSlipAngle));
            }
            Debug.Log($"HANDLING {config.name} spin={spin} peak={peakSlip:F2} end={car.VehicleSlipAngle:F2} heading={heading:F1} speed={car.SignedLongitudinalSpeedKmh:F1}");
            if (spin ? !exiting || Mathf.Abs(heading - 360) > 20 || car.SignedLongitudinalSpeedKmh < 5
                     : heading < 4 || peakSlip > 4 || Mathf.Abs(car.VehicleSlipAngle) > 2)
                throw new Exception("Unexpected steering response " + config.name);
            if (!spin)
            {
                void Tap(GamepadButton button)
                {
                    InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(button));
                    InputSystem.Update();
                    update();
                    InputSystem.QueueStateEvent(pad, new GamepadState());
                    InputSystem.Update();
                    update();
                }

                if (car.SignedLongitudinalSpeedKmh < 50) throw new Exception("Expected a rolling car");
                Tap(GamepadButton.RightShoulder);
                if (car.currentGear != 4 || !car.IsShifting) throw new Exception("Expected upshift");
                for (int gear = 0; gear <= car.gearRatios.Length; gear++)
                {
                    car.currentGear = gear;
                    Tap(GamepadButton.East);
                    if (car.currentGear != -1) throw new Exception($"Circle failed from gear {gear}");
                    Tap(GamepadButton.East);
                    if (car.currentGear != 1) throw new Exception("Circle failed to return to first");
                }
            }
            car.ResetStageRuntime();
            if (!Mathf.Approximately(car.backLeft.sidewaysFriction.extremumSlip, config.backLeft.sidewaysTires.extremumSlip))
                throw new Exception("Tire peak not restored on restart");
        }
        finally { SceneManager.UnloadSceneAsync(scene); }
    }
}
