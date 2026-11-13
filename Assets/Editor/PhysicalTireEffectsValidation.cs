using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Isolated native WheelCollider samples; never modifies a playable vehicle or scene.
public static class PhysicalTireEffectsValidation
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    public static void Run()
    {
        var oldMode = Physics.simulationMode;
        var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.name = "Tire test surface"; ground.transform.position = new Vector3(0, -.25f, 0); ground.transform.localScale = new Vector3(200, .5f, 200);
        var root = new GameObject("Native wheel effects test"); root.transform.position = new Vector3(0, .55f, 0);
        var body = root.AddComponent<Rigidbody>(); body.mass = 1200;
        var car = root.AddComponent<CarController>(); car.enabled = false;
        var wheels = new WheelCollider[4];
        for (int i = 0; i < 4; i++)
        {
            var wheel = new GameObject("Wheel " + i); wheel.transform.SetParent(root.transform, false);
            wheel.transform.localPosition = new Vector3(i % 2 == 0 ? -.7f : .7f, 0, i < 2 ? 1.1f : -1.1f);
            wheels[i] = wheel.AddComponent<WheelCollider>(); wheels[i].radius = .32f; wheels[i].suspensionDistance = .3f;
        }
        car.frontLeft = wheels[0]; car.frontRight = wheels[1]; car.backLeft = wheels[2]; car.backRight = wheels[3];
        var marks = root.AddComponent<SkidmarkSystem>();
        marks.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Effects/VehicleFeedback/Skidmarks.mat");
        typeof(SkidmarkSystem).GetMethod("Awake", Private).Invoke(marks, null);
        var effects = root.AddComponent<WheelEffects>();
        effects.smokeMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Effects/VehicleFeedback/TireSmoke.mat");
        typeof(WheelEffects).GetMethod("Awake", Private).Invoke(effects, null);
        var update = typeof(WheelEffects).GetMethod("FixedUpdate", Private);
        try
        {
            Physics.simulationMode = SimulationMode.Script;
            Physics.SyncTransforms();
            for (int i = 0; i < 150; i++) Physics.Simulate(.02f);
            body.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ;
            wheels[2].motorTorque = wheels[3].motorTorque = 3500;
            bool rearSmoke = false, rearMark = false;
            for (int i = 0; i < 150; i++)
            {
                Physics.Simulate(.02f); update.Invoke(effects, null);
                rearSmoke |= effects.wheels[2].emissionRate > 1 && effects.wheels[3].emissionRate > 1;
                rearMark |= effects.wheels[2].markIntensity > .05f;
            }
            Check(rearSmoke && rearMark, "stationary rear burnout");
            foreach (var wheel in effects.wheels)
                if (wheel.smoke != null) wheel.smoke.Simulate(1f, true, false, false);
            Capture(root, ground, marks, "burnout", new Vector3(3, 2.5f, -4), new Vector3(0, .3f, -1));
            body.constraints = RigidbodyConstraints.FreezeRotation;
            wheels[2].motorTorque = wheels[3].motorTorque = 0;
            bool drift = false;
            for (int i = 0; i < 70; i++)
            {
                body.linearVelocity = new Vector3(9, 0, 14);
                Physics.Simulate(.02f); update.Invoke(effects, null);
                drift |= effects.wheels[2].emissionRate > 1 && effects.wheels[3].markIntensity > .05f;
            }
            Check(drift, "rear lateral slip");
            Capture(root, ground, marks, "drift-marks", body.position * .5f + new Vector3(10, 15, -10), body.position * .5f);
            wheels[0].brakeTorque = 25000;
            bool lockup = false;
            for (int i = 0; i < 80; i++)
            {
                body.linearVelocity = new Vector3(0, 0, 18);
                Physics.Simulate(.02f); update.Invoke(effects, null);
                lockup |= effects.wheels[0].markIntensity > .05f;
            }
            Check(lockup, "individual wheel lockup");
            Check((int)typeof(SkidmarkSystem).GetField("nextSegment", Private).GetValue(marks) > 0, "native contacts generate mesh");
            root.transform.position = new Vector3(0, 20, 0); body.position = root.transform.position; Physics.SyncTransforms(); Physics.Simulate(.02f); update.Invoke(effects, null);
            foreach (var wheel in effects.wheels) Check(wheel.emissionRate == 0 && !wheel.hasPrevious, "airborne cuts emission and ribbon");
            Directory.CreateDirectory("Logs/RacePolish");
            File.WriteAllText("Logs/RacePolish/tires.txt", "PASS: real WheelCollider burnout, rear drift, individual lockup, mesh output and airborne cutoff.");
        }
        finally
        {
            Physics.simulationMode = oldMode;
            UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(ground);
        }
    }
    static void Check(bool valid, string message) { if (!valid) throw new Exception("Tire effects: " + message); }

    static void Capture(GameObject root, GameObject ground, SkidmarkSystem marks, string name, Vector3 position, Vector3 target)
    {
        typeof(SkidmarkSystem).GetMethod("LateUpdate", Private).Invoke(marks, null);
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.SetColor("_BaseColor", new Color(.24f, .26f, .28f));
        ground.GetComponent<Renderer>().sharedMaterial = material;
        var lightObject = new GameObject("Tire preview light", typeof(Light));
        var light = lightObject.GetComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.2f;
        lightObject.transform.rotation = Quaternion.Euler(50, -30, 0);
        var cameraObject = new GameObject("Tire preview camera", typeof(Camera));
        var camera = cameraObject.GetComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.08f, .11f, .15f);
        camera.transform.position = position; camera.transform.LookAt(target);
        var rt = new RenderTexture(1280, 720, 24); camera.targetTexture = rt; camera.Render();
        var previous = RenderTexture.active; RenderTexture.active = rt;
        var png = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        png.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); png.Apply();
        Directory.CreateDirectory("Logs/RacePolish"); File.WriteAllBytes("Logs/RacePolish/" + name + ".png", png.EncodeToPNG());
        RenderTexture.active = previous; camera.targetTexture = null; rt.Release();
        UnityEngine.Object.DestroyImmediate(png); UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(cameraObject);
        UnityEngine.Object.DestroyImmediate(lightObject); UnityEngine.Object.DestroyImmediate(material);
    }
}
