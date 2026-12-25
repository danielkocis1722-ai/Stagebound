using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

// Only visuals. The scene's existing BoxCollider remains the sole crossing test.
public sealed class CheckpointGate : MonoBehaviour
{
    RaceTrigger gate;
    Transform sign;
    TextMeshPro label;
    Material material;
    Mesh posts, board;
    MeshRenderer edges;
    Camera view;
    FollowCamera follow;
    int lastDistance = -1;
    string title;

    public static void Attach(RaceTrigger trigger)
    {
        if (trigger.GetComponentInChildren<CheckpointGate>() != null) return;
        var root = new GameObject("Course markers");
        root.transform.SetParent(trigger.transform, false);
        root.AddComponent<CheckpointGate>().Build(trigger);
    }

    void Build(RaceTrigger trigger)
    {
        gate = trigger;
        var box = gate.GetComponent<BoxCollider>();
        transform.localPosition = box.center;
        var scale = transform.lossyScale;
        float halfWidth = Mathf.Abs(box.size.x * scale.x) * .5f;
        transform.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
        bool cp = gate.triggerType == RaceTrigger.TriggerType.Checkpoint1;
        bool start = gate.triggerType == RaceTrigger.TriggerType.Start;
        bool entry = cp && gate.checkpointIndex % 2 == 1;
        title = cp ? (entry ? "DRIFT" : "SPLIT") + $"  {gate.checkpointIndex:00}" : start ? "START" : "FINISH";
        Color32 ink = new Color32(9, 20, 32, 255);
        Color32 accent = !cp ? new Color32(255, 255, 255, 255)
            : entry ? new Color32(71, 255, 180, 255) : new Color32(255, 191, 55, 255);
        material = new Material(Resources.Load<Shader>("CourseMarker"));
        var vertices = new List<Vector3>();
        var colors = new List<Color32>();
        var triangles = new List<int>();
        void Strip(float x, float y, float w, float h, float skew, Color32 color)
        {
            int n = vertices.Count;
            vertices.Add(new Vector3(x, y));
            vertices.Add(new Vector3(x + w, y));
            vertices.Add(new Vector3(x + w + skew, y + h));
            vertices.Add(new Vector3(x + skew, y + h));
            for (int i = 0; i < 4; i++) colors.Add(color);
            triangles.AddRange(new[] { n, n+1, n+2, n, n+2, n+3 });
        }
        Mesh BuildMesh(GameObject obj)
        {
            var mesh = new Mesh { name = obj.name };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            vertices.Clear(); colors.Clear(); triangles.Clear();
            return mesh;
        }
        // Stripes follow the actual gate edges. Leave the racing line clear.
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * halfWidth;
            Strip(x, -2, side * .14f, 5.6f, 0, accent);
            Strip(x + side * .14f, -2, side * .46f, 5.6f, 0, ink);
            for (int i = 0; i < 6; i++)
                Strip(x + side * .14f, i * .58f - .21f, side * .46f, .29f, 0, i % 2 == 0 ? accent : (Color32)Color.white);
            Strip(x + side * .6f, -2, side * .06f, 5.6f, 0, accent);
            Strip(x, 3.6f, side * .66f, .16f, 0, accent);
        }
        posts = BuildMesh(gameObject);
        edges = GetComponent<MeshRenderer>();
        sign = new GameObject("Next gate").transform;
        sign.SetParent(transform, false);
        sign.localPosition = Vector3.up * 3.25f;
        Strip(-2.9f, -.47f, 5.6f, .94f, .2f, ink);
        Strip(-2.9f, -.57f, 5.6f, .1f, 0, accent);
        Strip(-3.13f, -.47f, .14f, .94f, .2f, accent);
        board = BuildMesh(sign.gameObject);
        label = new GameObject("Gate distance", typeof(TextMeshPro)).GetComponent<TextMeshPro>();
        label.transform.SetParent(sign, false);
        label.transform.localPosition = Vector3.back * .04f;
        label.rectTransform.sizeDelta = new Vector2(5.5f, .92f);
        label.alignment = TextAlignmentOptions.Center;
        label.fontStyle = FontStyles.Bold | FontStyles.Italic;
        label.fontSize = 5.2f;
        label.color = accent;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        sign.gameObject.SetActive(false);
    }

    void LateUpdate()
    {
        if (!view)
        {
            view = Camera.main;
            if (view) follow = view.GetComponent<FollowCamera>();
        }
        var race = gate.raceTimer;
        if (!view || !race) return;
        Vector3 offset = transform.position - view.transform.position;
        float distance = offset.magnitude;
        bool cp = gate.triggerType == RaceTrigger.TriggerType.Checkpoint1;
        bool finish = gate.triggerType != RaceTrigger.TriggerType.Start && !cp;
        bool next = cp ? gate.checkpointIndex == race.PassedCheckpoints + 1
            : finish && race.PassedCheckpoints == race.TotalCheckpoints;
        bool visible = distance < 180f && Vector3.Dot(view.transform.forward, offset) > 0;
        edges.enabled = visible;
        bool show = visible && next && race.raceRunning && distance > 5f;
        if (show != sign.gameObject.activeSelf) sign.gameObject.SetActive(show);
        if (!show) { lastDistance = -1; return; }
        sign.rotation = view.transform.rotation;
        sign.localScale = Vector3.one * Mathf.Clamp(distance / 38f, 1f, 2.8f);
        float remaining = follow && follow.isActiveAndEnabled && follow.carRigidbody
            ? Vector3.Distance(follow.carRigidbody.position, transform.position) : distance;
        int metres = Mathf.RoundToInt(remaining);
        if (metres == lastDistance) return;
        lastDistance = metres;
        string caption = finish && race.CurrentLap < race.TotalLaps ? $"LAP {race.CurrentLap+1}/{race.TotalLaps}" : title;
        label.text = $"{caption}   <color=#FFFFFF>{metres} m</color>";
    }

    void OnDestroy()
    {
        Destroy(posts);
        Destroy(board);
        Destroy(material);
    }
}
