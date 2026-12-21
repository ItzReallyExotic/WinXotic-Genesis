namespace GHelper.Intelligence;

// Lightweight frame-based voice activity detection for continuous hands-free conversation.
// It consumes 16 kHz mono PCM frames, keeps a pre-roll ring buffer, adapts its gate to the
// room noise floor and emits one complete utterance when silence reaches the configured
// end-of-speech duration. It never runs transcription or inference during silence.
public sealed class SpeechSegmenter
{
    public const int SampleRate = 16000;
    public const int FrameSamples = 400; // 25 ms

    private readonly object gate = new();
    private readonly List<float[]> preRoll = new();
    private readonly List<float[]> captured = new();
    private int preRollFrames, longestPauseMs;
    private double noiseFloor = 0.004;
    private double gateMultiplier;
    private double minSpeechMs, maxSpeechMs, endSilenceMs;
    private bool inSpeech;
    private int speechMs, silenceMs, voiceFrames, warmupMs;
    private double speechPeak;
    private double postPlaybackGuardMs;
    private bool bargeInMode;
    private double playbackReference;
    private double lastRms, lastPeak;
    private double highPassStateIn, highPassStateOut;
    private static readonly double HighPassAlpha = Math.Exp(-2 * Math.PI * 90.0 / SampleRate);

    public bool NoiseSuppression { get; set; } = true;
    public bool InSpeech { get { lock (gate) return inSpeech; } }
    public double NoiseFloor { get { lock (gate) return noiseFloor; } }
    public double LastRms { get { lock (gate) return lastRms; } }
    public double LastPeak { get { lock (gate) return lastPeak; } }
    public int SpeechMs { get { lock (gate) return speechMs; } }

    public event Action? SpeechStarted;
    public event Action<float[]>? SpeechCaptured;

    public SpeechSegmenter(int sensitivityPercent = 50, int endSilenceMs = 900, int preRollMs = 500, int minSpeechMs = 280, int maxSpeechMs = 15000)
    {
        Configure(sensitivityPercent, endSilenceMs, preRollMs, minSpeechMs, maxSpeechMs);

    }

    public void Configure(int sensitivityPercent, int endSilenceMs, int preRollMs = 500, int minSpeechMs = 280, int maxSpeechMs = 15000)
    {
        lock (gate)
        {
            // Higher sensitivity lowers the gate multiplier (more sensitive microphone).
            double s = Math.Clamp(sensitivityPercent, 0, 100) / 100.0;
            gateMultiplier = 3.6 - s * 2.2; // 3.6 (low) .. 1.4 (high)
            preRollFrames = Math.Clamp(preRollMs / 25, 2, 120);
            this.endSilenceMs = Math.Clamp(endSilenceMs, 400, 3000);
            this.minSpeechMs = Math.Clamp(minSpeechMs, 120, 2000);
            this.maxSpeechMs = Math.Clamp(maxSpeechMs, 3000, 30000);
        }
    }

    public void Reset()
    {
        lock (gate)
        {
            preRoll.Clear();
            captured.Clear();
            noiseFloor = 0.004;
            inSpeech = false;
            speechMs = silenceMs = voiceFrames = 0;
            speechPeak = 0;
            lastRms = lastPeak = 0;
            highPassStateIn = highPassStateOut = 0;
            postPlaybackGuardMs = 0;
            playbackReference = 0;
            seedFloor = 0;
            guardFrames = longestPauseMs = 0;
            warmupMs = 450; // learn room noise before the first onset is allowed
        }
    }

    // Seeds recent audio (for example the wake phrase detected by the keyword spotter) so the
    // command spoken immediately after the wake word is kept without clipping. The seeded
    // frames stay in the pre-roll until live speech starts.
    public void SeedPreRoll(IReadOnlyList<float[]> frames)
    {
        lock (gate)
        {
            preRoll.Clear();
            int start = Math.Max(0, frames.Count - 120); // 3 s maximum
            for (int i = start; i < frames.Count; i++)
                if (frames[i].Length > 0) preRoll.Add(frames[i]);
            seedFloor = preRoll.Count;
            captured.Clear();
            inSpeech = false;
            speechMs = silenceMs = voiceFrames = 0;
            speechPeak = 0;
            guardFrames = 0;
            warmupMs = 0;
        }
    }

    public void SetBargeIn(bool active, bool playbackJustStarted = false)
    {
        lock (gate)
        {
            bargeInMode = active;
            if (playbackJustStarted) postPlaybackGuardMs = 500;
        }
    }

    // Playback-reference echo protection: while Axiom speaks, the barge-in gate rises with
    // the current synthesized playback level so its own voice is not treated as user input.
    public void SetPlaybackReference(double level)
    {
        lock (gate) playbackReference = Math.Clamp(level, 0, 1);
    }

    // Feeds one 16 kHz mono frame. Returns true when an utterance was captured and emitted.
    public bool Process(ReadOnlySpan<float> samples)
    {
        if (samples.Length == 0) return false;
        var filtered = new float[samples.Length];
        double sum = 0, peak = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float value = samples[i];
            if (NoiseSuppression)
            {
                // Gentle first-order high-pass removes DC, fan rumble and handling noise.
                highPassStateOut = HighPassAlpha * (highPassStateOut + value - highPassStateIn);
                highPassStateIn = value;
                value = (float)highPassStateOut;
            }
            filtered[i] = value;
            sum += value * value;
            double a = Math.Abs(value);
            if (a > peak) peak = a;
        }
        double rms = Math.Sqrt(sum / filtered.Length);
        double dtMs = filtered.Length * 1000.0 / SampleRate;
        float[]? emit = null;
        bool started = false;

        lock (gate)
        {
            lastRms = rms;
            lastPeak = peak;
            // Track the room noise floor slowly upward and faster downward.
            if (rms < noiseFloor) noiseFloor += (rms - noiseFloor) * 0.05;
            else noiseFloor += (rms - noiseFloor) * 0.0012;
            noiseFloor = Math.Clamp(noiseFloor, 0.0004, 0.06);

            double baseGate = Math.Max(noiseFloor * gateMultiplier, 0.0055);
            // Barge-in needs a clearly sustained, louder signal so Axiom does not interrupt itself.
            // The playback reference is Axiom's own synthesized level. A real user speaking over
            // it must be clearly louder, so the gate scales generously with playback level.
            double gate = bargeInMode ? Math.Max(Math.Max(baseGate * 2.3, 0.055), 0.03 + playbackReference * 0.42) : baseGate;
            if (bargeInMode && postPlaybackGuardMs > 0)
            {
                postPlaybackGuardMs -= dtMs;
                gate *= 3.0;
            }
            if (warmupMs > 0)
            {
                warmupMs -= (int)dtMs;
                preRoll.Add(filtered);
                if (preRoll.Count > Math.Max(preRollFrames, seedFloor)) preRoll.RemoveAt(0);
                guardFrames = 0;
                // During warm-up only the noise floor is learned; startup clicks and audio
                // driver noise buffering must not become a false utterance.
                return false;
            }
            bool voiced = rms > gate && peak > gate * 1.35;

            if (!inSpeech)
            {
                preRoll.Add(filtered);
                if (preRoll.Count > Math.Max(preRollFrames, seedFloor)) preRoll.RemoveAt(0);
                guardFrames = voiced ? guardFrames + 1 : 0;
                int need = bargeInMode ? 8 : 2; // 200 ms sustained for barge-in, 50 ms for normal onset
                if (guardFrames >= need)
                {
                    inSpeech = true;
                    started = true;
                    captured.Clear();
                    captured.AddRange(preRoll);
                    preRoll.Clear();
                    seedFloor = 0;
                    // The triggering frame is already in preRoll.
                    longestPauseMs = 0;
                    speechMs = guardFrames * 25;
                    silenceMs = 0;
                    speechPeak = peak;
                    voiceFrames = guardFrames;
                    guardFrames = 0;
                }
            }
            else
            {
                captured.Add(filtered);
                speechMs += (int)dtMs;
                // Require a sustained restart after a pause. A single click must not keep
                // resetting the endpoint until the full utterance limit.
                bool pendingRestart = voiced && silenceMs >= 150 && guardFrames == 0;
                guardFrames = pendingRestart ? 1 : 0;
                if (voiced && !pendingRestart)
                {
                    if (silenceMs >= 250) longestPauseMs = Math.Max(longestPauseMs, silenceMs);
                    silenceMs = 0;
                    voiceFrames++;
                    if (peak > speechPeak) speechPeak = peak;
                }
                else
                {
                    silenceMs += (int)dtMs;
                }
                // Short false starts need room to continue. Once the speaker resumes,
                // learn the pause cadence for this turn only. Keep fluent turns fast.
                double budget = voiceFrames < 24 ? endSilenceMs * 1.75 : endSilenceMs;
                if (longestPauseMs > 0) budget = Math.Max(budget, longestPauseMs + 350);
                bool endBySilence = !pendingRestart && silenceMs >= Math.Min(3000, budget);
                bool endByLength = speechMs >= maxSpeechMs;
                if (endBySilence || endByLength)
                {
                    bool enoughSpeech = voiceFrames >= Math.Max(2, (int)(minSpeechMs / 25));
                    if (enoughSpeech && speechPeak > Math.Max(0.008, noiseFloor * 1.5))
                    {
                        int total = captured.Sum(f => f.Length);
                        var result = new float[total];
                        int offset = 0;
                        foreach (var frame in captured) { Array.Copy(frame, 0, result, offset, frame.Length); offset += frame.Length; }
                        emit = result;
                    }
                    inSpeech = false;
                    speechMs = silenceMs = voiceFrames = 0;
                    speechPeak = 0;
                    captured.Clear();
                    guardFrames = 0;
                }
            }
        }

        if (started) SpeechStarted?.Invoke();
        if (emit != null)
        {
            SpeechCaptured?.Invoke(emit);
            return true;
        }
        return false;
    }

    private int guardFrames;
    private int seedFloor;
}
