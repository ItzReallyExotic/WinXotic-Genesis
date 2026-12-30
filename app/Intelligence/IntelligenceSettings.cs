namespace GHelper.Intelligence;

public static class IntelligenceSettings
{
    public static bool Enabled { get => AppConfig.IsNotFalse("intelligence_enabled"); set => AppConfig.Set("intelligence_enabled", value ? 1 : 0); }
    public static bool VoiceCommands { get => AppConfig.IsNotFalse("intelligence_voice_commands"); set => AppConfig.Set("intelligence_voice_commands", value ? 1 : 0); }
    public static bool SpokenResponses { get => AppConfig.IsNotFalse("intelligence_spoken_responses"); set => AppConfig.Set("intelligence_spoken_responses", value ? 1 : 0); }
    public static bool ContinuousConversation { get => AppConfig.IsNotFalse("intelligence_continuous_conversation"); set => AppConfig.Set("intelligence_continuous_conversation", value ? 1 : 0); }
    public static bool ChatFollowups { get => AppConfig.IsNotFalse("intelligence_chat_followups"); set => AppConfig.Set("intelligence_chat_followups", value ? 1 : 0); }
    public static bool HandsFree { get => AppConfig.IsNotFalse("intelligence_continuous_conversation"); set => AppConfig.Set("intelligence_continuous_conversation", value ? 1 : 0); }
    public static bool MicrophoneEnabled { get => AppConfig.IsNotFalse("intelligence_microphone_enabled"); set => AppConfig.Set("intelligence_microphone_enabled", value ? 1 : 0); }
    public static bool BackgroundHost { get => AppConfig.IsNotFalse("intelligence_background_host"); set => AppConfig.Set("intelligence_background_host", value ? 1 : 0); }
    public static bool InterruptWhileSpeaking { get => AppConfig.IsNotFalse("intelligence_interrupt_speech"); set => AppConfig.Set("intelligence_interrupt_speech", value ? 1 : 0); }
    public static bool NoiseSuppression { get => AppConfig.IsNotFalse("intelligence_noise_suppression"); set => AppConfig.Set("intelligence_noise_suppression", value ? 1 : 0); }
    public static bool WakeWord { get => AppConfig.IsNotFalse("intelligence_wake_word"); set => AppConfig.Set("intelligence_wake_word", value ? 1 : 0); }
    public static int ConversationTimeoutSeconds { get => Math.Clamp(AppConfig.Get("intelligence_conversation_timeout", 30), 5, 120); set => AppConfig.Set("intelligence_conversation_timeout", Math.Clamp(value, 5, 120)); }
    public static int EndOfSpeechSilenceMs { get => Math.Clamp(AppConfig.Get("intelligence_end_silence_ms", 900), 400, 3000); set => AppConfig.Set("intelligence_end_silence_ms", Math.Clamp(value, 400, 3000)); }
    public static int MicSensitivity { get => Math.Clamp(AppConfig.Get("intelligence_mic_sensitivity", 50), 0, 100); set => AppConfig.Set("intelligence_mic_sensitivity", Math.Clamp(value, 0, 100)); }
    public static bool FastVoice { get => AppConfig.IsNotFalse("intelligence_fast_voice"); set => AppConfig.Set("intelligence_fast_voice",value ? 1 : 0); }
    public static bool AdaptivePerformance { get => AppConfig.IsNotFalse("intelligence_adaptive_performance"); set => AppConfig.Set("intelligence_adaptive_performance", value ? 1 : 0); }
    public static bool LibraryManagement { get => AppConfig.IsNotFalse("intelligence_library_management"); set => AppConfig.Set("intelligence_library_management", value ? 1 : 0); }
    public static bool AutomaticDiagnostics { get => AppConfig.IsNotFalse("intelligence_automatic_diagnostics"); set => AppConfig.Set("intelligence_automatic_diagnostics", value ? 1 : 0); }
    public static bool SuspendDuringGame { get => AppConfig.IsNotFalse("intelligence_suspend_during_game"); set => AppConfig.Set("intelligence_suspend_during_game", value ? 1 : 0); }
    public static bool ReducedMotion { get => AppConfig.Is("intelligence_reduced_motion"); set => AppConfig.Set("intelligence_reduced_motion", value ? 1 : 0); }
    public static int MaxTokens { get => Math.Clamp(AppConfig.Get("intelligence_max_tokens", 256), 32, 1024); set => AppConfig.Set("intelligence_max_tokens", Math.Clamp(value, 32, 1024)); }
    public static int ContextSize { get => Math.Clamp(AppConfig.Get("intelligence_context_size", 2048), 512, 8192); set => AppConfig.Set("intelligence_context_size", Math.Clamp(value, 512, 8192)); }
    public static int AnimationIntensityPercent { get => Math.Clamp(AppConfig.Get("intelligence_animation_intensity", 100), 20, 150); set => AppConfig.Set("intelligence_animation_intensity", Math.Clamp(value, 20, 150)); }
    public static int SpeechVolume { get => Math.Clamp(AppConfig.Get("intelligence_speech_volume", 100), 0, 100); set => AppConfig.Set("intelligence_speech_volume", Math.Clamp(value, 0, 100)); }
    public static int SpeechRate { get => Math.Clamp(AppConfig.Get("intelligence_speech_rate", 0), -5, 5); set => AppConfig.Set("intelligence_speech_rate", Math.Clamp(value, -5, 5)); }
    public static string VoiceName { get => AppConfig.GetString("intelligence_voice_name", NeuralVoiceCatalog.DefaultId); set => AppConfig.Set("intelligence_voice_name", value ?? NeuralVoiceCatalog.DefaultId); }
    public static bool UseNeuralVoice { get => AppConfig.IsNotFalse("intelligence_use_neural_voice"); set => AppConfig.Set("intelligence_use_neural_voice", value ? 1 : 0); }
    public static bool GamingContext { get => AppConfig.Is("axiom_game_context"); set => AppConfig.Set("axiom_game_context",value ? 1 : 0); }
    public static int Expression { get => Math.Clamp(AppConfig.Get("axiom_expression", 85),0,100); set => AppConfig.Set("axiom_expression", Math.Clamp(value,0,100)); }
    public static int Humor { get => Math.Clamp(AppConfig.Get("axiom_humor", 75),0,100); set => AppConfig.Set("axiom_humor", Math.Clamp(value,0,100)); }
    public static int Sarcasm { get => Math.Clamp(AppConfig.Get("axiom_sarcasm", 35),0,100); set => AppConfig.Set("axiom_sarcasm", Math.Clamp(value,0,100)); }
    public static string Personality { get => AppConfig.GetString("intelligence_personality", AxiomPersonalities.DefaultId); set => AppConfig.Set("intelligence_personality", value ?? AxiomPersonalities.DefaultId); }
    // Legacy waveIn indices cannot be migrated safely after a device reorder.
    public static string MicrophoneEndpoint { get => AppConfig.GetString("intelligence_microphone_endpoint", ""); set => AppConfig.Set("intelligence_microphone_endpoint", value); }
    public static int OutputDevice { get => AppConfig.Get("intelligence_output_device", -1); set => AppConfig.Set("intelligence_output_device", value); }
    public static int AutoUnloadSeconds { get => Math.Clamp(AppConfig.Get("intelligence_auto_unload_seconds", 180), 30, 3600); set => AppConfig.Set("intelligence_auto_unload_seconds", Math.Clamp(value, 30, 3600)); }
    public static string ModelChoice { get => AppConfig.GetString("axiom_local_model", "auto"); set => AppConfig.Set("axiom_local_model", value is "gemma" or "qwen" ? value : "auto"); }
    public static string Backend { get => AppConfig.GetString("intelligence_backend", "auto"); set => AppConfig.Set("intelligence_backend", value ?? "auto"); }
    public static bool AllowModelDownload { get => AppConfig.IsNotFalse("intelligence_allow_model_download"); set => AppConfig.Set("intelligence_allow_model_download", value ? 1 : 0); }
    public static bool Welcome { get => AppConfig.Is("intelligence_welcome"); set => AppConfig.Set("intelligence_welcome", value ? 1 : 0); }
    public static bool Quiet { get => AppConfig.Is("intelligence_quiet"); set => AppConfig.Set("intelligence_quiet", value ? 1 : 0); }
    public static int HistoryDays { get => Math.Clamp(AppConfig.Get("intelligence_history_days",0),0,365); set => AppConfig.Set("intelligence_history_days",Math.Clamp(value,0,365)); }
    public static bool LearnPreferences { get => AppConfig.Is("intelligence_learn_preferences"); set => AppConfig.Set("intelligence_learn_preferences", value ? 1 : 0); }
    public static bool MemoryEnabled { get => AppConfig.IsNotFalse("intelligence_memory_enabled"); set => AppConfig.Set("intelligence_memory_enabled", value ? 1 : 0); }

    public static void ApplyToState()
    {
        IntelligenceState.Shared.Configure(Enabled, AnimationIntensityPercent / 100.0, ReducedMotion);
    }
}
