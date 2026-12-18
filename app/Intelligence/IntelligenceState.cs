namespace GHelper.Intelligence;

public enum IntelligenceVisualState
{
    Disabled,
    Muted,
    Idle,
    Listening,
    Thinking,
    Speaking,
    Executing,
    Success,
    Attention,
    Interrupted
}

// Explicit runtime lifecycle enforced by the Axiom conversation service.
public enum RuntimeState
{
    MUTED,
    STANDBY,
    LISTENING,
    PROCESSING,
    RESPONDING,
    INTERRUPTED
}

public readonly record struct AudioFrame(double Rms, double Peak, double Low, double Mid, double High, double Level, bool VoiceActivity);

// One shared state for every Atomic Core instance and every Intelligence interface.
public sealed class IntelligenceState
{
    public static IntelligenceState Shared { get; } = new();

    private readonly object gate = new();
    private IntelligenceVisualState state = IntelligenceVisualState.Idle;
    private double level, peak, low, mid, high;
    private string status = "Ready";
    private bool enabled = true;
    private double intensity = 1.0;
    private bool reducedMotion;
    private long successUntil;

    public event Action? Changed;

    public IntelligenceVisualState State { get { lock (gate) return state; } }
    public double Level { get { lock (gate) return level; } }
    public double Peak { get { lock (gate) return peak; } }
    public double Low { get { lock (gate) return low; } }
    public double Mid { get { lock (gate) return mid; } }
    public double High { get { lock (gate) return high; } }
    public string Status { get { lock (gate) return status; } }
    public bool Enabled { get { lock (gate) return enabled; } }
    public double Intensity { get { lock (gate) return intensity; } }
    public bool ReducedMotion { get { lock (gate) return reducedMotion; } }
    public bool IsSpeaking => State == IntelligenceVisualState.Speaking;
    public bool IsListening => State == IntelligenceVisualState.Listening;

    public void Configure(bool isEnabled, double animationIntensity, bool reduceMotion)
    {
        lock (gate)
        {
            enabled = isEnabled;
            intensity = Math.Clamp(animationIntensity, 0.2, 1.5);
            reducedMotion = reduceMotion;
            if (!enabled) state = IntelligenceVisualState.Disabled;
            else if (state == IntelligenceVisualState.Disabled) state = IntelligenceVisualState.Idle;
        }
        Changed?.Invoke();
    }

    public void SetState(IntelligenceVisualState value, string? text = null)
    {
        lock (gate)
        {
            if (!enabled && value != IntelligenceVisualState.Disabled) value = IntelligenceVisualState.Disabled;
            state = value;
            if (text != null) status = text;
            if (value != IntelligenceVisualState.Success) successUntil = 0;
        }
        Changed?.Invoke();
    }

    public void SetStatus(string text)
    {
        lock (gate) status = text;
        Changed?.Invoke();
    }

    public void SetAudio(AudioFrame frame)
    {
        lock (gate)
        {
            level = Math.Clamp(frame.Level, 0, 1);
            peak = Math.Clamp(frame.Peak, 0, 1);
            low = Math.Clamp(frame.Low, 0, 1);
            mid = Math.Clamp(frame.Mid, 0, 1);
            high = Math.Clamp(frame.High, 0, 1);
        }
        Changed?.Invoke();
    }

    public void ResetAudio()
    {
        lock (gate) { level = peak = low = mid = high = 0; }
        Changed?.Invoke();
    }

    public void PulseSuccess(string? text = null)
    {
        lock (gate)
        {
            if (!enabled) return;
            state = IntelligenceVisualState.Success;
            successUntil = Environment.TickCount64 + 900;
            if (text != null) status = text;
        }
        Changed?.Invoke();
        _ = Task.Delay(950).ContinueWith(_ =>
        {
            bool changed = false;
            lock (gate)
            {
                if (state == IntelligenceVisualState.Success && Environment.TickCount64 >= successUntil)
                {
                    state = IntelligenceVisualState.Idle;
                    changed = true;
                }
            }
            if (changed) Changed?.Invoke();
        });
    }
}
