using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// Render only the visual prefab. The race rig and vehicle physics never run here.
public class VehiclePreview : MonoBehaviour
{
    public RawImage image;
    public bool heroView;
    private GameObject world;
    private Transform turntable;
    private RenderTexture texture;
    private RenderTexture previousTexture;
    private RawImage previousImage;
    private float blend = 1f;
    private Material floorMaterial;
    private const int PreviewLayer = 30;
    private Camera garageCamera;
    private Transform garage;
    private float yaw;
    private bool resizePending;
    private static readonly int FootprintAngle = Shader.PropertyToID("_FootprintAngle");

    public bool Show(VehicleDefinition definition)
    {
        bool crossfade = image.enabled && image.texture == texture && texture != null && Application.isPlaying;
        if (crossfade)
        {
            if (previousTexture == null)
            {
                previousTexture = new RenderTexture(texture.descriptor) { name = "Previous showroom frame" };
                previousTexture.Create();
                previousImage = new GameObject("Preview crossfade", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                previousImage.transform.SetParent(image.transform, false);
                previousImage.rectTransform.anchorMin = Vector2.zero;
                previousImage.rectTransform.anchorMax = Vector2.one;
                previousImage.rectTransform.offsetMin = previousImage.rectTransform.offsetMax = Vector2.zero;
                previousImage.raycastTarget = false;
                previousImage.texture = previousTexture;
            }
            // Reuse the outgoing snapshot during rapid browsing instead of stacking cameras.
            if (blend >= .5f) Graphics.Blit(texture, previousTexture);
            blend = 0f;
            previousImage.enabled = true;
            previousImage.color = Color.white;
        }
        ClearWorld();
        image.texture = null;
        image.enabled = false;
        image.uvRect = new Rect(0, 0, 1, 1);
        if (definition == null)
            return false;
        if (definition.visualPrefab == null || !definition.visualPrefab.IsComplete(out _))
        {
            if (definition.previewImage == null)
                return false;
            var sprite = definition.previewImage;
            image.texture = sprite.texture;
            image.uvRect = new Rect(sprite.rect.x / sprite.texture.width, sprite.rect.y / sprite.texture.height, sprite.rect.width / sprite.texture.width, sprite.rect.height / sprite.texture.height);
            image.enabled = true;
            return true;
        }

        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            return false;
        if (texture == null)
        {
            texture = new RenderTexture(heroView ? 1920 : 1440, heroView ? 1080 : 795, 24)
            {
                name = "Stagebound Vehicle Preview"
            };
            texture.Create();
        }

        world = new GameObject("Vehicle Preview (visual only)");
        world.transform.position = new Vector3(0, -1000, 0);
        turntable = new GameObject("Turntable").transform;
        turntable.SetParent(world.transform, false);
        var model = Instantiate(definition.visualPrefab, turntable, false);
        model.gameObject.SetActive(true);
        var config = definition.config;
        if (config != null)
        {
            model.transform.SetLocalPositionAndRotation(config.visualPositionOffset, Quaternion.Euler(config.visualRotationOffset));
            model.transform.localScale = config.visualScale;
        }

        foreach (var child in model.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = PreviewLayer;
        // Disabled rig helpers can extend below the tyres (especially on the AE86).
        var renderers = model.GetComponentsInChildren<Renderer>();
        Bounds bounds = default;
        bool visible = false;
        foreach (var renderer in renderers)
        {
            if (!renderer.enabled || renderer.forceRenderingOff) continue;
            if (visible) bounds.Encapsulate(renderer.bounds);
            else bounds = renderer.bounds;
            visible = true;
        }
        if (!visible)
        {
            ClearWorld();
            return false;
        }

        float ground = float.PositiveInfinity;
        foreach (var wheel in new[] { model.frontLeftWheel, model.frontRightWheel, model.backLeftWheel, model.backRightWheel })
            foreach (var mesh in wheel.GetComponentsInChildren<Renderer>())
                if (mesh.enabled) ground = Mathf.Min(ground, mesh.bounds.min.y);
        if (!float.IsFinite(ground)) ground = bounds.min.y;
        bounds.SetMinMax(new Vector3(bounds.min.x, ground, bounds.min.z), bounds.max);
        model.transform.position += turntable.position - bounds.center;
        float radius = Mathf.Max(.5f, bounds.extents.magnitude);
        var cameraObject = new GameObject("Preview Camera", typeof(Camera));
        cameraObject.transform.SetParent(world.transform, false);
        var camera = cameraObject.GetComponent<Camera>();
        camera.targetTexture = texture;
        camera.cullingMask = 1 << PreviewLayer;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color32(12, 21, 29, 255);
        camera.fieldOfView = 35;
        camera.nearClipPlane = .05f;
        camera.farClipPlane = radius * 12;
        camera.allowHDR = false;
        camera.allowMSAA = false;
        var data = camera.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.High;
        Vector3 view = heroView ? new Vector3(1, .26f, 1) : new Vector3(1, .40f, -1);
        camera.transform.position = turntable.position + view.normalized * radius * (heroView ? 3.04f : 2.55f);
        camera.transform.LookAt(turntable.position);
        var lampObject = new GameObject("Preview Light", typeof(Light));
        lampObject.transform.SetParent(world.transform, false);
        var lamp = lampObject.GetComponent<Light>();
        lamp.type = LightType.Directional;
        lamp.intensity = 1.6f;
        lamp.cullingMask = 1 << PreviewLayer;
        lamp.shadows = LightShadows.None;
        lamp.transform.rotation = Quaternion.Euler(40, -35, 0);
        var fillObject = new GameObject("Showroom fill", typeof(Light));
        fillObject.transform.SetParent(world.transform, false);
        var fill = fillObject.GetComponent<Light>();
        fill.type = LightType.Point;
        fill.color = new Color(.65f, .83f, 1f);
        fill.intensity = 4f;
        fill.range = radius * 5f;
        fill.cullingMask = 1 << PreviewLayer;
        fillObject.transform.localPosition = new Vector3(-radius, radius, -radius);
        var rim = new GameObject("Rim light", typeof(Light)).GetComponent<Light>();
        rim.transform.SetParent(world.transform, false);
        rim.transform.localPosition = new Vector3(-radius, radius * .55f, radius);
        rim.color = new Color(.36f, 1f, .83f);
        rim.type = LightType.Point;
        rim.range = radius * 3;
        rim.intensity = 9f;
        rim.cullingMask = 1 << PreviewLayer;
        if (heroView)
        {
            garageCamera = camera;
            var room = GameObject.CreatePrimitive(PrimitiveType.Cube);
            room.name = "Service bay";
            room.layer = PreviewLayer;
            room.GetComponent<Collider>().enabled = false;
            garage = room.transform;
            garage.SetParent(world.transform, false);
            garage.localRotation = Quaternion.LookRotation(new Vector3(-1, 0, -1));
            // The camera is inside a room measuring 11 x 1.48 x 6 car radii.
            garage.localPosition = garage.localRotation * new Vector3(0, .74f * radius - bounds.extents.y - .005f, -.6f * radius);
            garage.localScale = new Vector3(11, 1.48f, 6) * radius;
            if (floorMaterial == null) floorMaterial = new Material(Resources.Load<Shader>("GarageRoom"));
            floorMaterial.SetVector("_Footprint", new Vector4(bounds.extents.x, bounds.extents.z, 0, 0) / radius);
            var wall = room.GetComponent<MeshRenderer>();
            wall.shadowCastingMode = ShadowCastingMode.Off;
            wall.sharedMaterial = floorMaterial;
            yaw = -6f;
            turntable.localRotation = Quaternion.Euler(0, yaw, 0);
            if (image.canvas) FrameGarage();
            UpdateShadow();
        }
        else
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floor.name = "Showroom plinth";
            floor.layer = PreviewLayer;
            floor.transform.SetParent(turntable, false);
            floor.transform.localPosition = new Vector3(0, -bounds.extents.y - .07f, 0);
            floor.transform.localScale = new Vector3(radius * 2.25f, .06f, radius * 2.25f);
            floor.GetComponent<Collider>().enabled = false;
            if (floorMaterial == null)
                floorMaterial = new Material(Resources.Load<Shader>("ShowroomFloor"));
            floorMaterial.SetVector("_Footprint", new Vector4(bounds.extents.x, bounds.extents.z, 0, 0) / (radius * 2.25f));
            floor.GetComponent<Renderer>().sharedMaterial = floorMaterial;
        }
        image.texture = texture;
        image.enabled = true;
        world.SetActive(isActiveAndEnabled);
        return true;
    }

    void FrameGarage()
    {
        var rect = image.rectTransform.rect;
        if (rect.height < 1 || rect.width < 1) return;
        float aspect = rect.width / rect.height;
        int width = Mathf.Clamp(Mathf.RoundToInt(rect.width * image.canvas.scaleFactor), 1280, 2560);
        int height = Mathf.Clamp(Mathf.RoundToInt(width / aspect), 540, 1600);
        if (texture.width != width || texture.height != height)
        {
            garageCamera.targetTexture = null;
            texture.Release();
            texture.width = width;
            texture.height = height;
            texture.Create();
            garageCamera.targetTexture = texture;
        }
        // Off-axis framing leaves the left side for navigation without stretching the model.
        float fov = 2 * Mathf.Rad2Deg * Mathf.Atan(Mathf.Max(.255f, .522f / aspect));
        var projection = Matrix4x4.Perspective(fov, aspect, garageCamera.nearClipPlane, garageCamera.farClipPlane);
        projection.m02 = -.30f;
        // Leave headroom for the bottom caption on ultrawide displays.
        projection.m12 = Mathf.Lerp(.065f, -.05f, Mathf.InverseLerp(1.78f, 2.25f, aspect));
        garageCamera.projectionMatrix = projection;
    }

    private void OnRectTransformDimensionsChange()
    {
        resizePending = true;
    }

    private void UpdateShadow()
    {
        var axis = garage.InverseTransformDirection(turntable.right);
        floorMaterial.SetVector(FootprintAngle, new Vector4(axis.x, axis.z, 0, 0));
    }

    private void Update()
    {
        if (turntable && heroView)
        {
            if (resizePending && image.canvas)
            {
                FrameGarage();
                resizePending = false;
            }
            yaw = Mathf.Repeat(yaw - 4.5f * Mathf.Min(.05f, Time.unscaledDeltaTime), 360f);
            turntable.localRotation = Quaternion.Euler(0, yaw, 0);
            UpdateShadow();
        }
        else if (turntable)
            turntable.Rotate(Vector3.up, 7 * Time.unscaledDeltaTime, Space.Self);
        if (previousImage != null && previousImage.enabled)
        {
            blend = Mathf.Min(1f, blend + Time.unscaledDeltaTime / .38f);
            previousImage.color = new Color(1, 1, 1, 1f - Mathf.SmoothStep(0, 1, blend));
            if (blend >= 1f) previousImage.enabled = false;
        }
    }

    private void OnEnable()
    {
        if (world != null)
            world.SetActive(true);
    }

    private void OnDisable()
    {
        if (world != null)
            world.SetActive(false);
    }

    private void ClearWorld()
    {
        if (world != null)
        {
            world.SetActive(false);
            Release(world);
        }

        turntable = null;
        garageCamera = null;
        garage = null;
    }

    private void OnDestroy()
    {
        ClearWorld();
        if (texture != null)
        {
            texture.Release();
            Release(texture);
        }
        if (previousTexture != null) { previousTexture.Release(); Release(previousTexture); }
        Release(floorMaterial);
    }

    private static void Release(Object value)
    {
        if (value == null) return;
        if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
    }
}
