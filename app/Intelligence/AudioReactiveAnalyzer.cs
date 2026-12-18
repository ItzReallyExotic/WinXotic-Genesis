namespace GHelper.Intelligence;

// Real audio analysis: RMS, peak, voice activity, noise floor, three-band energy and
// attack/release smoothing. Input is always actual PCM samples, never a timer.
public sealed class AudioReactiveAnalyzer
{
    private readonly double attackSeconds;
    private readonly double releaseSeconds;
    private double noiseFloor = 0.004;
    private double smoothedLevel;
    private double smoothedLow, smoothedMid, smoothedHigh;
    private double lastRms, lastPeak;
    private bool voice;

    public AudioReactiveAnalyzer(double attackMs = 45, double releaseMs = 160)
    {
        attackSeconds = Math.Max(0.005, attackMs / 1000.0);
        releaseSeconds = Math.Max(0.02, releaseMs / 1000.0);
    }

    public double NoiseFloor => noiseFloor;
    public double SmoothedLevel => smoothedLevel;
    public bool VoiceActivity => voice;

    public AudioFrame Process(ReadOnlySpan<float> samples, int sampleRate, double deltaSeconds)
    {
        if (samples.Length == 0 || sampleRate <= 0) return new AudioFrame(0, 0, 0, 0, 0, 0, false);
        double sum = 0, peak = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            double s = samples[i];
            sum += s * s;
            double a = Math.Abs(s);
            if (a > peak) peak = a;
        }
        double rms = Math.Sqrt(sum / samples.Length);
        lastRms = rms;
        lastPeak = peak;

        // Slow noise-floor tracker: follows quiet background, ignores speech peaks.
        if (rms < noiseFloor) noiseFloor += (rms - noiseFloor) * 0.08;
        else noiseFloor += (rms - noiseFloor) * 0.0015;
        noiseFloor = Math.Clamp(noiseFloor, 0.0005, 0.08);

        double gate = Math.Max(noiseFloor * 2.4, 0.006);
        voice = rms > gate && peak > gate * 1.5;

        double normalized = Math.Clamp((rms - noiseFloor) / Math.Max(0.12, 0.30 - noiseFloor), 0, 1);
        double target = voice ? Math.Clamp(normalized * 0.85 + peak * 0.25, 0, 1) : 0;
        double dt = Math.Clamp(deltaSeconds, 0.001, 0.25);
        double tau = target > smoothedLevel ? attackSeconds : releaseSeconds;
        double alpha = 1 - Math.Exp(-dt / tau);
        smoothedLevel += (target - smoothedLevel) * alpha;

        // Three-band Goertzel energy: low (150 Hz), mid (900 Hz), high (3200 Hz).
        // Skip the band transforms during true silence: output is zero and the state wakeups
        // are unnecessary; this keeps idle listening cheap.
        if (rms < 0.0012 && smoothedLevel < 0.0015)
        {
            smoothedLow *= 0.9; smoothedMid *= 0.9; smoothedHigh *= 0.9;
            if (smoothedLevel < 0.0005) smoothedLevel = 0;
            return new AudioFrame(rms, Math.Clamp(peak, 0, 1), smoothedLow, smoothedMid, smoothedHigh, 0, false);
        }
        double low = Band(samples, sampleRate, 150);
        double mid = Band(samples, sampleRate, 900);
        double high = Band(samples, sampleRate, 3200);
        double norm = Math.Max(1e-9, low + mid + high);
        double lowN = Math.Clamp(low / norm * (0.35 + smoothedLevel), 0, 1);
        double midN = Math.Clamp(mid / norm * (0.35 + smoothedLevel), 0, 1);
        double highN = Math.Clamp(high / norm * (0.35 + smoothedLevel), 0, 1);
        double bandAlpha = 1 - Math.Exp(-dt / 0.09);
        smoothedLow += (lowN - smoothedLow) * bandAlpha;
        smoothedMid += (midN - smoothedMid) * bandAlpha;
        smoothedHigh += (highN - smoothedHigh) * bandAlpha;

        return new AudioFrame(rms, Math.Clamp(peak, 0, 1), smoothedLow, smoothedMid, smoothedHigh,
            Math.Clamp(smoothedLevel, 0, 1), voice);
    }

    public void Reset()
    {
        noiseFloor = 0.004;
        smoothedLevel = smoothedLow = smoothedMid = smoothedHigh = 0;
        voice = false;
        lastRms = lastPeak = 0;
    }

    private static double Band(ReadOnlySpan<float> samples, int sampleRate, double frequency)
    {
        int n = samples.Length;
        if (n < 8) return 0;
        double omega = 2 * Math.PI * frequency / sampleRate;
        double coeff = 2 * Math.Cos(omega);
        double s0 = 0, s1 = 0, s2 = 0;
        for (int i = 0; i < n; i++)
        {
            double window = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1));
            s0 = samples[i] * window + coeff * s1 - s2;
            s2 = s1;
            s1 = s0;
        }
        double power = s1 * s1 + s2 * s2 - coeff * s1 * s2;
        return Math.Sqrt(Math.Max(0, power)) / n;
    }
}
