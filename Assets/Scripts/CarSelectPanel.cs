using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class CarSelectPanel : MonoBehaviour
{
    private VehicleCatalog catalog;
    private Action onBack;
    private Action<VehicleDefinition> onSelect;
    private int index;
    private TMP_Text nameLabel, detail, description, status, count, previewHint, manufacturer;
    private readonly RectTransform[] bars = new RectTransform[4];
    private Button select, back, browser, previous, next;

    public Button Browser => browser;

    private VehiclePreview preview;
    private InputSystemUIInputModule inputModule;
    private bool previousBackgroundDeselect, ownsNavigationFocus;

    public VehicleDefinition DisplayedVehicle => catalog != null && catalog.vehicles != null && index >= 0 && index < catalog.vehicles.Length ? catalog.vehicles[index] : null;
    public bool CanSelect => DisplayedVehicle != null && DisplayedVehicle.IsPlayable;

    public static CarSelectPanel Create(Transform parent, VehicleCatalog vehicles, Action leave, Action<VehicleDefinition> choose)
    {
        var root = StageboundMenuUI.Panel(parent, "Car Select", new Vector2(.5f, .5f), Vector2.zero, new Vector2(1560, 900), new Color32(10, 18, 29, 245));
        var panel = root.gameObject.AddComponent<CarSelectPanel>();
        panel.catalog = vehicles;
        panel.onBack = leave;
        panel.onSelect = choose;
        panel.Build();
        root.gameObject.SetActive(false);
        return panel;
    }

    private void Build()
    {
        StageboundMenuUI.Text(transform, "STAGEBOUND  /  GARAGE", 20, new Vector2(40, -26), new Vector2(1100, 70), Color.white);
        count = StageboundMenuUI.Text(transform, "", 18, new Vector2(1390, -32), new Vector2(120, 35), StageboundMenuUI.Muted);
        StageboundMenuUI.Panel(transform, "Header rule", new Vector2(0, 1), new Vector2(40, -64), new Vector2(1480, 1), new Color32(91, 255, 191, 75));
        StageboundMenuUI.Text(transform, "BROWSE COLLECTION", 14, new Vector2(370, -774), new Vector2(300, 26), StageboundMenuUI.Muted);
        previous = StageboundMenuUI.Button(transform, "<", new Vector2(40, -754), new Vector2(70, 54), () => Browse(-1));
        next = StageboundMenuUI.Button(transform, ">", new Vector2(920, -754), new Vector2(70, 54), () => Browse(1));
        var browserRect = StageboundMenuUI.Panel(transform, "Car Browser", new Vector2(0, 1), new Vector2(40, -111), new Vector2(1480, 78), Color.white);
        browser = browserRect.gameObject.AddComponent<Button>();
        browser.targetGraphic = browserRect.GetComponent<Image>();
        browser.targetGraphic.raycastTarget = true;
        var colors = browser.colors;
        colors.normalColor = new Color32(10, 18, 29, 0);
        colors.highlightedColor = colors.selectedColor = new Color32(30, 58, 65, 150);
        browser.colors = colors;
        browser.onClick.AddListener(Confirm);
        nameLabel = StageboundMenuUI.Text(browserRect, "", 52, new Vector2(0, 0), new Vector2(1460, 78), Color.white);
        manufacturer = StageboundMenuUI.Text(transform, "", 17, new Vector2(40, -82), new Vector2(1400, 28), StageboundMenuUI.Mint);
        detail = StageboundMenuUI.Text(transform, "", 20, new Vector2(1050, -254), new Vector2(460, 76), StageboundMenuUI.Mint);
        description = StageboundMenuUI.Text(transform, "", 22, new Vector2(1050, -352), new Vector2(450, 140), StageboundMenuUI.Muted);
        description.textWrappingMode = TextWrappingModes.Normal;
        var labels = new[]
        {
            "POWER",
            "HANDLING",
            "DRIFT",
            "STABILITY"
        };
        for (int i = 0; i < 4; i++)
        {
            float y = 526 + i * 48;
            StageboundMenuUI.Text(transform, labels[i], 17, new Vector2(1050, -y), new Vector2(150, 30), StageboundMenuUI.Muted);
            var track = StageboundMenuUI.Panel(transform, labels[i] + " Track", new Vector2(0, 1), new Vector2(1200, -y - 8), new Vector2(300, 5), new Color32(42, 58, 73, 255));
            bars[i] = StageboundMenuUI.Panel(track, labels[i] + " Fill", new Vector2(0, 1), Vector2.zero, new Vector2(300, 5), StageboundMenuUI.Mint);
        }

        var frame = StageboundMenuUI.Panel(transform, "Vehicle Preview", new Vector2(0, 1), new Vector2(40, -208), new Vector2(960, 530), new Color32(9, 17, 26, 220));
        var imageObject = new GameObject("Preview Image", typeof(RectTransform), typeof(RawImage));
        var image = imageObject.GetComponent<RawImage>();
        image.rectTransform.SetParent(frame, false);
        image.rectTransform.anchorMin = Vector2.zero;
        image.rectTransform.anchorMax = Vector2.one;
        image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
        image.raycastTarget = false;
        preview = imageObject.AddComponent<VehiclePreview>();
        preview.image = image;
        previewHint = StageboundMenuUI.Text(frame, "", 18, new Vector2(24, -180), new Vector2(610, 60), StageboundMenuUI.Muted);
        status = StageboundMenuUI.Text(transform, "", 18, new Vector2(1050, -210), new Vector2(460, 32), StageboundMenuUI.Mint);
        select = StageboundMenuUI.Button(transform, "CONTINUE", new Vector2(1050, -754), new Vector2(285, 60), Confirm);
        back = StageboundMenuUI.Button(transform, "BACK", new Vector2(1350, -754), new Vector2(160, 60), Back);
        StageboundMenuUI.Text(transform, "L1 / R1: CAR    ARROWS / D-PAD / STICK: NAVIGATE    ENTER / CROSS: CONTINUE    ESC / CIRCLE: BACK", 16, new Vector2(40, -850), new Vector2(1480, 30), StageboundMenuUI.Muted);
        foreach (var button in new[]
        {
            previous,
            next,
            browser,
            select,
            back
        }

        )
        {
            button.gameObject.AddComponent<CarSelectNavigation>().panel = this;
            button.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit
            };
        }

        UpdateNavigation();
    }

    public void Show()
    {
        gameObject.SetActive(true);
        // Keep keyboard/controller focus when a pointer clicks the blank card.
        inputModule = EventSystem.current != null ? EventSystem.current.GetComponent<InputSystemUIInputModule>() : null;
        if (inputModule != null && !ownsNavigationFocus)
        {
            previousBackgroundDeselect = inputModule.deselectOnBackgroundClick;
            inputModule.deselectOnBackgroundClick = false;
            ownsNavigationFocus = true;
        }

        index = 0;
        string reason = null;
        if (catalog == null || !catalog.IsValid(out reason))
        {
            nameLabel.text = "VEHICLES UNAVAILABLE";
            status.text = catalog == null ? "Assign a vehicle catalog." : reason;
            select.interactable = false;
            StageboundMenuUI.Select(back);
            return;
        }

        var saved = VehicleSelection.Resolve(catalog);
        index = Array.IndexOf(catalog.vehicles, saved);
        if (index < 0)
            index = 0;
        Refresh();
        StageboundMenuUI.Select(select.interactable ? select : back);
    }

    public void ChangeVehicle(int direction)
    {
        if (!isActiveAndEnabled || catalog == null || catalog.vehicles == null || catalog.vehicles.Length == 0)
            return;
        index = (index + direction % catalog.vehicles.Length + catalog.vehicles.Length) % catalog.vehicles.Length;
        var focused = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        Refresh();
        if (focused == select.gameObject && !select.interactable)
            StageboundMenuUI.Select(back);
        else if (focused == null || !focused.transform.IsChildOf(transform))
            StageboundMenuUI.Select(select.interactable ? select : back);
    }

    private void Refresh()
    {
        var vehicle = DisplayedVehicle;
        if (vehicle == null)
        {
            select.interactable = false;
            return;
        }

        manufacturer.text = (vehicle.manufacturer ?? "").ToUpperInvariant() + "   /   PERFORMANCE COLLECTION";
        nameLabel.text = (string.IsNullOrWhiteSpace(vehicle.displayName) ? vehicle.vehicleId : vehicle.displayName).ToUpperInvariant();
        detail.text = vehicle.config != null ? $"{vehicle.drivetrainLabel}   /   DRIVETRAIN\n{vehicle.config.chassis.mass:0} kg     /     {vehicle.config.engine.maxEngineTorque:0} Nm" : vehicle.drivetrainLabel;
        description.text = vehicle.description;
        count.text = $"{index + 1:00} / {catalog.vehicles.Length:00}";
        var values = new[]
        {
            vehicle.power,
            vehicle.handling,
            vehicle.drift,
            vehicle.stability
        };
        for (int i = 0; i < 4; i++)
            bars[i].sizeDelta = new Vector2(300 * Mathf.Clamp01(values[i]), 5);
        select.interactable = vehicle.IsPlayable;
        status.text = vehicle.IsPlayable ? (VehicleSelection.Resolve(catalog) == vehicle ? "CURRENT CAR" : "AVAILABLE") : vehicle.unavailableLabel;
        previewHint.text = preview.Show(vehicle) ? "" : vehicle.visualPrefab == null ? "MODEL NOT YET ASSIGNED" : "VEHICLE PREVIEW";
        UpdateNavigation();
    }

    private void Browse(int direction)
    {
        ChangeVehicle(direction);
        StageboundMenuUI.Select(browser);
    }

    private void UpdateNavigation()
    {
        previous.navigation = new Navigation
        {
            mode = Navigation.Mode.Explicit,
            selectOnLeft = back, selectOnRight = next,
            selectOnUp = browser, selectOnDown = select.interactable ? select : back
        };
        next.navigation = new Navigation
        {
            mode = Navigation.Mode.Explicit,
            selectOnLeft = previous, selectOnRight = select.interactable ? select : back,
            selectOnUp = browser, selectOnDown = select.interactable ? select : back
        };
        browser.navigation = new Navigation
        {
            mode = Navigation.Mode.Explicit,
            selectOnDown = select.interactable ? select : back,
            selectOnUp = back,
            selectOnLeft = previous, selectOnRight = next
        };
        select.navigation = new Navigation
        {
            mode = Navigation.Mode.Explicit,
            selectOnUp = browser,
            selectOnDown = back,
            selectOnLeft = next, selectOnRight = back
        };
        back.navigation = new Navigation
        {
            mode = Navigation.Mode.Explicit,
            selectOnUp = select.interactable ? select : browser,
            selectOnDown = browser,
            selectOnLeft = select.interactable ? select : next, selectOnRight = previous
        };
    }

    public void Confirm()
    {
        if (CanSelect)
            onSelect?.Invoke(DisplayedVehicle);
    }

    public void Back()
    {
        gameObject.SetActive(false);
        onBack?.Invoke();
    }

    private void OnDisable()
    {
        if (ownsNavigationFocus && inputModule != null)
            inputModule.deselectOnBackgroundClick = previousBackgroundDeselect;
        ownsNavigationFocus = false;
    }

    private void Update()
    {
        // Fit the composition within the parent canvas at both 16:9 and 16:10.
        if (transform.parent is RectTransform parent)
        {
            float scale = Mathf.Min(1f, (parent.rect.width - 64f) / 1560f, (parent.rect.height - 64f) / 900f);
            transform.localScale = Vector3.one * Mathf.Max(.1f, scale);
        }
        var pad = Gamepad.current;
        if (pad != null && pad.leftShoulder.wasPressedThisFrame)
            ChangeVehicle(-1);
        if (pad != null && pad.rightShoulder.wasPressedThisFrame)
            ChangeVehicle(1);
    }
}
