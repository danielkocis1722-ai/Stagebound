using UnityEngine;

// Reads telemetry only. A vehicle's audio profile owns its loops and tuning.
[DisallowMultipleComponent]
[RequireComponent(typeof(CarController))]
[DefaultExecutionOrder(160)]
public class EngineAudioController : MonoBehaviour
{
    public EngineAudioProfile profile;

    private CarController car;
    private AudioSource[] sources;
    private AudioSource[] loadedSources;
    private AudioLowPassFilter[] filters, loadedFilters;
    private AudioSource supportingSource;
    private AudioLowPassFilter supportingFilter;
    private float supportingEnvelope;
    private float[] envelopes;
    private float[] loadedEnvelopes;
    private float smoothedRPM, smoothedLoad, cutEnvelope;
    private float pull, exhaustTail;
    private bool paused;
    private ContinuousEngineVoice voice;
    private AudioSource voiceSource;
    private AudioLowPassFilter voiceFilter;

    private void Start()
    {
        car = GetComponent<CarController>();
        if (profile == null || profile.layers == null || profile.layers.Length == 0)
        {
            enabled = false;
            return;
        }

        float previousRPM = 0f;
        foreach (var layer in profile.layers)
        {
            if (layer == null || layer.clip == null || layer.recordedRPM <= previousRPM)
            {
                Debug.LogError("Engine audio needs valid loops in ascending recorded RPM order.", this);
                enabled = false;
                return;
            }
            previousRPM = layer.recordedRPM;
        }
        if (profile.continuousPlayback)
        {
            smoothedRPM = car.idleRPM;
            voiceSource = CreateSource(profile.layers[0].clip, car.idleRPM, out voiceFilter, true);
            voiceSource.pitch = 1f;
            voiceSource.volume = 1f;
            if (voice.Initialize(profile, car.idleRPM))
            {
                voiceSource.Play();
                return;
            }
            Debug.LogWarning("Cannot read mono engine PCM. Using standard layer playback.", this);
            Destroy(voiceSource.gameObject);
            voice = null;
            voiceSource = null;
        }
        sources = new AudioSource[profile.layers.Length];
        loadedSources = new AudioSource[sources.Length];
        filters = new AudioLowPassFilter[sources.Length];
        loadedFilters = new AudioLowPassFilter[sources.Length];
        envelopes = new float[sources.Length];
        loadedEnvelopes = new float[sources.Length];
        smoothedRPM = Mathf.Max(car.idleRPM, car.EngineRPM);
        for (int i = 0; i < sources.Length; i++)
        {
            var layer = profile.layers[i];
            sources[i] = CreateSource(layer.clip, layer.recordedRPM, out filters[i]);
            if (layer.loadedClip != null)
                loadedSources[i] = CreateSource(layer.loadedClip, layer.recordedRPM, out loadedFilters[i]);
        }
        if (profile.supportingLoop != null)
            supportingSource = CreateSource(profile.supportingLoop, profile.supportingRPM, out supportingFilter);

        // Start together and keep silent layers running throughout crossfades.
        double startTime = AudioSettings.dspTime + .05;
        foreach (var source in sources)
            if (source != null)
                source.PlayScheduled(startTime);
        foreach (var source in loadedSources)
            if (source != null)
                source.PlayScheduled(startTime);
        if (supportingSource != null)
            supportingSource.PlayScheduled(startTime);
    }

    private AudioSource CreateSource(AudioClip clip, float recordedRPM, out AudioLowPassFilter filter, bool continuous = false)
    {
        var child = new GameObject("Engine Audio " + clip.name);
        child.transform.SetParent(transform, false);
        var source = child.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        source.volume = 0f;
        source.pitch = Pitch(recordedRPM);
        source.dopplerLevel = 0f;
        source.spatialBlend = profile.spatialBlend;
        source.minDistance = profile.minDistance;
        source.maxDistance = Mathf.Max(profile.minDistance, profile.maxDistance);
        // Unity runs filters in component order. Generate PCM before the low-pass.
        if (continuous) voice = child.AddComponent<ContinuousEngineVoice>();
        filter = child.AddComponent<AudioLowPassFilter>();
        filter.cutoffFrequency = profile.idleCutoff;
        filter.lowpassResonanceQ = 1f;
        return source;
    }

    private void SetPaused(bool value)
    {
        if (voiceSource != null)
        {
            voice.Paused = value;
            if (value) voiceSource.Pause();
            else voiceSource.UnPause();
            return;
        }
        SetVoicesPaused(sources, value);
        SetVoicesPaused(loadedSources, value);
        if (supportingSource != null)
        {
            if (value) supportingSource.Pause();
            else supportingSource.UnPause();
        }
    }

    private static void SetVoicesPaused(AudioSource[] voices, bool value)
    {
        foreach (var source in voices)
            if (source != null)
            {
                if (value) source.Pause();
                else source.UnPause();
            }
    }

    private float Pitch(float recordedRPM) =>
        Mathf.Clamp(smoothedRPM / Mathf.Max(100f, recordedRPM), profile.minimumPitch, profile.maximumPitch);

    private void Update()
    {
        if (sources == null && voice == null)
            return;
        bool shouldPause = PauseMenu.IsPaused || Time.timeScale <= 0f;
        if (paused != shouldPause)
        {
            paused = shouldPause;
            SetPaused(paused);
        }
        if (paused)
            return;

        float rpmBlend = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Clamp(profile.rpmSmoothTime, .01f, car.RevCutActive ? .012f : .03f));
        float volumeBlend = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(.01f, profile.volumeSmoothTime));
        smoothedRPM = Mathf.Lerp(smoothedRPM, Mathf.Max(0f, car.EngineRPM), rpmBlend);
        float pedal = car.IsShifting && car.ClutchInput <= .05f ? 0f : Mathf.Clamp01(car.EngineThrottle);
        smoothedLoad = Mathf.Lerp(smoothedLoad, pedal, volumeBlend);
        float volume = Mathf.Lerp(profile.idleVolume, profile.loadedVolume, smoothedLoad);
        volume *= Mathf.SmoothStep(0f, 1f, smoothedRPM / Mathf.Max(1f, car.idleRPM));
        float rpmAmount = Mathf.InverseLerp(car.idleRPM, car.redlineRPM, smoothedRPM);
        float cutoff = Mathf.Clamp(Mathf.Lerp(profile.idleCutoff, profile.highRPMCutoff, rpmAmount) *
            Mathf.Lerp(profile.coastBrightness, 1f, smoothedLoad), 80f, 22000f);

        float cutTarget = car.RevCutActive ? 1f : 0f;
        cutEnvelope = Mathf.Lerp(cutEnvelope, cutTarget, 1f - Mathf.Exp(-Time.deltaTime / .009f));
        float limiter = 1f - profile.limiterDepth * cutEnvelope;
        if (voice != null)
        {
            // Let the exhaust stay audible on lift. Only combustion is interrupted.
            float overrun = .18f * rpmAmount * (1f - smoothedLoad);
            // The same pedal opening sounds different on a free rev and a pull.
            float coupled = car.currentGear == 0 || car.IsShifting || car.HandbrakeInput > .05f
                ? 0f : Mathf.Clamp01(car.ClutchEngagement);
            float effort = pedal * Mathf.Lerp(.54f, 1f, coupled);
            // The clutch reports torque before gear multiplication. Wheel torque
            // would exaggerate first gear. Longer ratios shade the exhaust only
            // while transmitting power, never the crank frequency.
            float transmitted = Mathf.Clamp01(car.ClutchCouplingTorque / Mathf.Max(1f, car.maxEngineTorque));
            float tall = 0f;
            var ratios = car.gearRatios;
            if (car.currentGear > 0 && ratios != null && car.currentGear <= ratios.Length)
                tall = Mathf.InverseLerp(2.25f, 1f, ratios[car.currentGear - 1]);
            float drive = transmitted * coupled * pedal * rpmAmount;
            float targetPull = drive * Mathf.Lerp(.25f, 1f, tall);
            pull = Mathf.Lerp(pull, targetPull, 1f - Mathf.Exp(-Time.deltaTime / (targetPull > pull ? .14f : .042f)));

            // Stored exhaust energy decays more slowly than the throttle closes.
            // Keep a short tail through the shift, then let engine braking take over.
            exhaustTail = Mathf.Lerp(exhaustTail, drive, 1f - Mathf.Exp(-Time.deltaTime / (drive > exhaustTail ? .08f : .23f)));
            float lift = exhaustTail * (1f - pedal);
            float braking = Mathf.Clamp01(-car.ClutchCouplingTorque / Mathf.Max(1f, car.maxEngineTorque * .25f))
                * coupled * rpmAmount * (1f - pedal);
            voice.SetTargets(Mathf.Max(0f, car.EngineRPM), pedal, (volume + overrun + .16f * lift) * (profile.exhaust != null && profile.exhaust.Length > 0 ? 1f : limiter),
                effort, car.RevCutActive, pull, lift, braking);
            voiceFilter.cutoffFrequency = cutoff;
            return;
        }

        int lower = 0;
        while (lower < sources.Length - 1 && smoothedRPM >= profile.layers[lower + 1].recordedRPM)
            lower++;
        int upper = Mathf.Min(lower + 1, sources.Length - 1);
        float crossfade = lower == upper ? 0f : Mathf.InverseLerp(profile.layers[lower].recordedRPM,
            profile.layers[upper].recordedRPM, smoothedRPM);

        float coastGain = profile.independentLoadLoops ? Mathf.Cos(smoothedLoad * Mathf.PI * .5f) : 1f - smoothedLoad;
        float loadGain = profile.independentLoadLoops ? Mathf.Sin(smoothedLoad * Mathf.PI * .5f) : smoothedLoad;
        for (int i = 0; i < sources.Length; i++)
        {
            var source = sources[i];
            if (source == null)
                continue;
            float weight = i == lower ? Mathf.Cos(crossfade * Mathf.PI * .5f)
                : i == upper ? Mathf.Sin(crossfade * Mathf.PI * .5f) : 0f;
            source.pitch = Pitch(profile.layers[i].recordedRPM);
            float layerVolume = volume * weight * profile.layers[i].gain;
            float targetVolume = loadedSources[i] != null ? layerVolume * coastGain : layerVolume;
            // Smooth the base envelope while the limiter supplies a continuous modulation.
            envelopes[i] = Mathf.Lerp(envelopes[i], targetVolume, volumeBlend);
            source.volume = envelopes[i] * limiter;
            filters[i].cutoffFrequency = cutoff;
            if (loadedSources[i] != null)
            {
                loadedSources[i].pitch = source.pitch;
                loadedEnvelopes[i] = Mathf.Lerp(loadedEnvelopes[i], layerVolume * loadGain, volumeBlend);
                loadedSources[i].volume = loadedEnvelopes[i] * limiter;
                loadedFilters[i].cutoffFrequency = cutoff;
            }
        }
        if (supportingSource != null)
        {
            float gain = Mathf.Clamp(profile.supportingGain, 0f, .08f);
            supportingEnvelope = Mathf.Lerp(supportingEnvelope, volume * gain * smoothedLoad, volumeBlend);
            supportingSource.volume = supportingEnvelope * limiter;
            supportingSource.pitch = Pitch(profile.supportingRPM);
            supportingFilter.cutoffFrequency = Mathf.Min(cutoff, 2500f);
        }
    }

    private void OnDisable()
    {
        if (sources == null && voice == null)
            return;
        SetPaused(true);
    }

    private void OnEnable()
    {
        if ((sources == null && voice == null) || paused)
            return;
        SetPaused(false);
    }

    private void OnDestroy()
    {
        if (voiceSource != null) { Destroy(voiceSource.gameObject); return; }
        if (sources == null && voice == null)
            return;
        foreach (var source in sources)
            if (source != null)
                Destroy(source.gameObject);
        foreach (var source in loadedSources)
            if (source != null)
                Destroy(source.gameObject);
        if (supportingSource != null)
            Destroy(supportingSource.gameObject);
    }
}
