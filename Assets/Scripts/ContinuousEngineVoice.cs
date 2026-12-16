using System;
using UnityEngine;

// One mono voice. All loops read from the same crank position, even when silent.
// Unity calls the filter on the mixer thread. Only the main thread touches clips.
[RequireComponent(typeof(AudioSource))]
public sealed class ContinuousEngineVoice : MonoBehaviour
{
    sealed class Band
    {
        public float rpm, gain;
        public float[] coast, load;
        public double coastRate, loadRate;

        // Round the number of firing events, not the sample period. Otherwise a
        // fractional sample at each loop seam eventually puts bands out of phase.
        public double Rate(int samples, int frequency, int pulses)
        {
            double nominal = frequency * 60.0 / rpm;
            if (pulses <= 0) return nominal;
            double count = Math.Round(samples * pulses / nominal);
            return count > 0 ? samples * (double)pulses / count : nominal;
        }

        public float Read(double turns, float off, float on)
        {
            float a = Sample(coast, turns * coastRate);
            return gain * (load == null ? a : a * off + Sample(load, turns * loadRate) * on);
        }

        static float Sample(float[] buffer, double sample)
        {
            long whole = (long)sample;
            int index = (int)(whole % buffer.Length);
            int next = index + 1 == buffer.Length ? 0 : index + 1;
            return buffer[index] + (buffer[next] - buffer[index]) * (float)(sample - whole);
        }
    }

    Band[] bands, exhaust, upper;
    float engineGain, exhaustGain, upperGain;
    float combustion, combustionBlend, pressure, release, drag;
    volatile float targetPressure, targetRelease, targetDrag;
    volatile float targetCombustion;
    volatile bool targetCut;
    bool throttleArmed = true;
    volatile int cutSequence;
    int lastCut;
    float cutDepth, cutBlend, cutGain;

    // Short recorded attacks are independent of looping layers. Retrigger
    // only after the previous tail has played to avoid clicking at the limiter.
    sealed class Attack
    {
        readonly float[] pcm;
        readonly double step;
        double cursor;

        public Attack(AudioClip clip, int rate, bool singlePulse = false)
        {
            pcm = clip == null ? null : ReadMono(clip);
            // ATG's 200 ms take contains a second burst. Keep the first one
            // and fade it before the next physical ignition cut can arrive.
            if (singlePulse && pcm != null)
            {
                int end = Math.Min(pcm.Length, clip.frequency * 75 / 1000);
                Array.Resize(ref pcm, end);
                int fade = Math.Min(end, clip.frequency * 20 / 1000);
                for (int i = 0; i < fade; i++)
                    pcm[end - 1 - i] *= (float)i / fade;
            }
            step = clip == null ? 0 : (double)clip.frequency / rate;
            cursor = pcm?.Length ?? 0;
        }

        public float Tick(bool trigger)
        {
            if (pcm == null) return 0;
            if (cursor >= pcm.Length - 1)
            {
                if (!trigger) return 0;
                cursor = 0;
            }
            int i = (int)cursor;
            float sample = pcm[i] + (pcm[i + 1] - pcm[i]) * (float)(cursor - i);
            cursor += step;
            return sample;
        }
    }

    Attack intake, redline;
    double turns;
    float rpm, load, level, rpmBlend, loadBlend, levelBlend, samplePeriod;
    volatile float targetRPM, targetLoad, targetLevel;
    AudioClip carrier;
    public volatile bool Paused;

    static float[] ReadMono(AudioClip clip)
    {
        if (clip.channels != 1 || clip.samples < 2) return null;
        var samples = new float[clip.samples];
        return clip.GetData(samples, 0) ? samples : null;
    }

    static Band[] ReadBands(EngineAudioProfile.Layer[] layers, int pulses)
    {
        if (layers == null) return Array.Empty<Band>();
        var data = new Band[layers.Length];
        for (int i = 0; i < data.Length; i++)
        {
            var layer = layers[i];
            if (layer == null || layer.clip == null || !float.IsFinite(layer.recordedRPM) ||
                layer.recordedRPM <= (i == 0 ? 0 : data[i - 1].rpm)) return null;
            var band = new Band {
                rpm = layer.recordedRPM, gain = layer.gain,
                coast = ReadMono(layer.clip)
            };
            if (band.coast == null) return null;
            band.coastRate = band.Rate(band.coast.Length, layer.clip.frequency, pulses);
            if (layer.loadedClip != null)
            {
                if (layer.loadedClip.frequency != layer.clip.frequency) return null;
                band.load = ReadMono(layer.loadedClip);
                if (band.load == null) return null;
                band.loadRate = band.Rate(band.load.Length, layer.loadedClip.frequency, pulses);
            }
            data[i] = band;
        }
        return data;
    }

    public bool Initialize(EngineAudioProfile profile, float idle)
    {
        var data = ReadBands(profile.layers, profile.firingPulsesPerTurn);
        exhaust = ReadBands(profile.exhaust, 0);
        upper = ReadBands(profile.upperRegister, 0);
        if (data == null || data.Length == 0 || exhaust == null || upper == null) return false;
        int rate = AudioSettings.outputSampleRate;
        intake = new Attack(profile.throttleOpen, rate);
        redline = new Attack(profile.exhaustCut, rate, true);
        cutDepth = profile.limiterDepth;
        cutBlend = 1f - Mathf.Exp(-1f / (rate * .004f));
        engineGain = profile.engineGain;
        exhaustGain = profile.exhaustGain;
        upperGain = profile.upperGain;
        combustionBlend = 1f - Mathf.Exp(-1f / (rate * .038f));
        samplePeriod = 1f / rate;
        rpmBlend = 1f - Mathf.Exp(-samplePeriod / Mathf.Max(.005f, profile.rpmSmoothTime));
        loadBlend = 1f - Mathf.Exp(-samplePeriod / Mathf.Max(.005f, profile.volumeSmoothTime));
        levelBlend = 1f - Mathf.Exp(-samplePeriod / .009f);
        rpm = targetRPM = idle;
        bands = data;
        // A silent carrier keeps Unity's spatial, pause and mixer routing intact.
        carrier = AudioClip.Create("Crank clock", 4096, 1, rate, false);
        GetComponent<AudioSource>().clip = carrier;
        return true;
    }

    public void SetTargets(float speed, float throttle, float volume, float effort = -1f, bool cut = false,
        float pull = 0f, float lift = 0f, float braking = 0f)
    {
        targetRPM = speed;
        targetLoad = throttle;
        targetLevel = volume;
        targetCombustion = effort < 0f ? throttle : effort;
        // A short recovery can fall entirely between two audio callbacks.
        if (cut && !targetCut) cutSequence++;
        targetCut = cut;
        targetPressure = pull;
        targetRelease = lift;
        targetDrag = braking;
    }

    // Each microphone has its own RPM grid. Blend neighbours at the current crank speed.
    // These are independent takes, so use a constant-power fade.
    float MixTrack(Band[] track, ref int index)
    {
        while (index + 1 < track.Length && rpm >= track[index + 1].rpm) index++;
        while (index > 0 && rpm < track[index].rpm) index--;
        Band a = track[index];
        float low = a.Read(turns, 1, 0);
        if (index + 1 == track.Length || rpm <= a.rpm) return low;
        Band b = track[index + 1];
        float u = (rpm - a.rpm) / (b.rpm - a.rpm);
        u *= u * (3f - 2f * u);
        float v = 1f - u;
        return (low * v + b.Read(turns, 1, 0) * u) / (float)Math.Sqrt(u * u + v * v);
    }

    float MixLegacy(ref int lower)
    {
        while (lower + 1 < bands.Length && rpm >= bands[lower + 1].rpm) lower++;
        while (lower > 0 && rpm < bands[lower].rpm) lower--;
        // A quadratic B-spline keeps the mix and its slope continuous
        // across RPM boundaries. At most three neighbours contribute.
        int last = bands.Length - 1;
        float t = lower == last ? 0f : Math.Max(0f,
            (rpm - bands[lower].rpm) / (bands[lower + 1].rpm - bands[lower].rpm));
        int center = lower;
        if (t > .5f) { center++; t -= 1f; }
        float left = .5f * (.5f - t) * (.5f - t);
        float right = .5f * (.5f + t) * (.5f + t);
        // Ease into the end bands without stretching another loop at idle.
        if (center == 0) { left = 0f; right = 4f * t * t * (1f - t); }
        if (center == last) { right = 0f; left = 4f * t * t * (1f + t); }
        float mid = 1f - left - right;
        // Aligned recordings share energy. A full equal-power boost
        // would exaggerate the middle of every transition.
        float on = load * load * (3f - 2f * load);
        float off = 1f - on;
        float gain = 1f / (float)Math.Sqrt(1f - .8f * on * off);
        on *= gain; off *= gain;
        float value = mid * bands[center].Read(turns, off, on);
        if (left > 0f) value += left * bands[center - 1].Read(turns, off, on);
        if (right > 0f) value += right * bands[center + 1].Read(turns, off, on);
        value /= (float)Math.Sqrt(1f - .9f * (left * mid + mid * right + left * right));
        return value;
    }

    void OnAudioFilterRead(float[] data, int channels)
    {
        // This filter generates its own PCM even when the carrier is paused.
        if (Paused || bands == null)
        {
            Array.Clear(data, 0, data.Length);
            return;
        }
        float speed = targetRPM, throttle = targetLoad, volume = targetLevel;
        float effort = targetCombustion;
        float pull = targetPressure, lift = targetRelease, braking = targetDrag;
        bool cut = targetCut;
        int sequence = cutSequence;
        bool strike = sequence != lastCut;
        lastCut = sequence;
        if (throttle < .13f) throttleArmed = true;
        bool open = throttleArmed && throttle > .38f && throttle - load > .13f;
        if (throttle > .38f) throttleArmed = false;
        int lower = 0, tail = 0, top = 0;
        for (int i = 0; i < data.Length; i += channels)
        {
            rpm += (speed - rpm) * (cut ? Math.Max(rpmBlend, levelBlend) : rpmBlend);
            load += (throttle - load) * loadBlend;
            level += (volume - level) * levelBlend;
            turns += rpm * samplePeriod / 60.0;
            float value;
            if (exhaust.Length == 0) value = MixLegacy(ref lower);
            else
            {
                combustion += (effort - combustion) * combustionBlend;
                pressure += (pull - pressure) * levelBlend;
                release += (lift - release) * levelBlend;
                drag += (braking - drag) * combustionBlend;
                float mechanical = MixTrack(bands, ref lower);
                float pipe = MixTrack(exhaust, ref tail);
                value = engineGain * (.94f - .22f * combustion) * mechanical
                    + exhaustGain * (.42f + .58f * combustion + .25f * pressure
                        + .31f * release + .16f * drag) * pipe;
                if (upper.Length > 0)
                {
                    float rise = Math.Clamp((rpm / upper[0].rpm - .72f) / .42f, 0f, 1f);
                    float high = upperGain * rise * rise * (3f - 2f * rise)
                        * (combustion + .12f * pressure + .28f * release);
                    value = value * (1f - .27f * high) + MixTrack(upper, ref top) * high;
                }
                // Gate combustion on the audio thread, leaving the exhaust
                // transient outside the gate so it survives the fuel cut.
                cutGain += ((cut ? cutDepth : 0f) - cutGain) * cutBlend;
                value = (value + intake.Tick(i == 0 && open) * .52f) * (1f - cutGain)
                    + redline.Tick(i == 0 && strike) * .68f;
                // Transparent below the knee, including normal full-load peaks.
                float magnitude = Math.Abs(value);
                if (magnitude > .8f)
                    value = Math.Sign(value) * (.8f + .2f * (magnitude - .8f) / (magnitude - .6f));
            }
            for (int c = 0; c < channels; c++) data[i + c] = value * level;
        }
    }

    void OnDestroy()
    {
        if (carrier == null) return;
        if (Application.isPlaying) Destroy(carrier);
        else DestroyImmediate(carrier);
    }
}
