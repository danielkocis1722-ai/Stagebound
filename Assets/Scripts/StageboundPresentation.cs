using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Persistent, unscaled UI curtain and quiet procedural UI cues; never touches engine audio.
public sealed class StageboundPresentation : MonoBehaviour
{
    public enum Cue { Navigate, Confirm, Back, Tick, Go, Finish }
    static StageboundPresentation instance;
    CanvasGroup curtain;
    TMP_Text label;
    AudioSource source;
    readonly AudioClip[] clips = new AudioClip[6];
    float lastSound;
    public static bool IsTransitioning => instance != null && instance.busy;
    bool busy;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatic() => instance = null;

    static StageboundPresentation Get()
    {
        if (instance != null) return instance;
        var root = new GameObject("Stagebound presentation");
        DontDestroyOnLoad(root);
        instance = root.AddComponent<StageboundPresentation>();
        return instance;
    }

    void Awake()
    {
        source = gameObject.AddComponent<AudioSource>(); source.playOnAwake = false;
        source.spatialBlend = 0; source.ignoreListenerPause = true;
        var root = new GameObject("Transition curtain", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 1000;
        var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
        curtain = root.GetComponent<CanvasGroup>(); curtain.alpha = 0; curtain.blocksRaycasts = false;
        var shade = StageboundMenuUI.Panel(root.transform, "Fade", new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, new Color32(6, 11, 18, 255));
        shade.anchorMin = Vector2.zero; shade.anchorMax = Vector2.one; shade.offsetMin = shade.offsetMax = Vector2.zero;
        shade.GetComponent<Image>().raycastTarget = true;
        label = InstrumentCluster.Label(shade, "", 22, Vector2.zero, new Vector2(700, 80), StageboundMenuUI.Mint);
    }

    public static void Sound(Cue cue)
    {
        if (!Application.isPlaying) return;
        var owner = Get();
        if (cue == Cue.Navigate && Time.unscaledTime - owner.lastSound < .065f) return;
        owner.lastSound = Time.unscaledTime;
        int index = (int)cue;
        if (owner.clips[index] == null)
        {
            float duration = cue == Cue.Finish ? .38f : cue == Cue.Go ? .22f : .075f;
            float hz = new[] { 560f, 820f, 420f, 660f, 1040f, 880f }[index];
            int samples = Mathf.RoundToInt(22050 * duration);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / 22050, envelope = Mathf.Sin(Mathf.PI * i / samples);
                data[i] = Mathf.Sin(2 * Mathf.PI * hz * t) * envelope * envelope * .12f;
            }
            var clip = AudioClip.Create("UI " + cue, samples, 1, 22050, false); clip.SetData(data, 0); owner.clips[index] = clip;
        }
        // Match the existing SFX volume without modifying the vehicle/mixer path.
        float target = StageboundAudioSettings.Master * StageboundAudioSettings.Sfx;
        owner.source.PlayOneShot(owner.clips[index], AudioListener.volume > .001f ? Mathf.Clamp01(target / AudioListener.volume) : 0);
    }

    public static void Switch(Action action)
    {
        if (!Application.isPlaying) { action(); return; }
        var owner = Get(); if (!owner.busy) owner.StartCoroutine(owner.Transition(action, null));
    }
    public static void LoadScene(string path)
    {
        var owner = Get(); if (!owner.busy) owner.StartCoroutine(owner.Transition(null, path));
    }
    IEnumerator Fade(float target, float duration)
    {
        float from = curtain.alpha;
        for (float t = 0; t < duration; t += Time.unscaledDeltaTime)
        { curtain.alpha = Mathf.Lerp(from, target, Mathf.SmoothStep(0, 1, t / duration)); yield return null; }
        curtain.alpha = target;
    }
    IEnumerator Transition(Action action, string scene)
    {
        busy = true; curtain.blocksRaycasts = true; label.text = scene == null ? "" : "STAGEBOUND  /  LOADING";
        yield return Fade(1, .18f);
        if (scene == null) action?.Invoke();
        else
        {
            var operation = SceneManager.LoadSceneAsync(scene);
            if (operation != null) while (!operation.isDone) yield return null;
            yield return null;
        }
        yield return Fade(0, .24f);
        curtain.blocksRaycasts = false; busy = false;
    }
    void OnDestroy()
    {
        foreach (var clip in clips) if (clip != null) Destroy(clip);
        if (instance == this) instance = null;
    }
}
