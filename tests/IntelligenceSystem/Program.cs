using System.IO;
using GHelper.Intelligence;

string mode = args.Length > 0 ? args[0] : "all";
if (mode is "router" or "all")
{
    var r = RouterTests.Run();
    Console.WriteLine($"ROUTER {r.Passed}/{r.Total} = {100.0 * r.Passed / r.Total:0.0}%");
    foreach (var f in r.Failures) Console.WriteLine("FAIL " + f);
}
if (mode is "analyzer" or "all") AudioTests.RunAnalyzer();
if (mode is "tts" or "all") AudioTests.RunTts();
if (mode is "mic" or "all") AudioTests.RunMicrophone();
if (mode is "llm" or "all") LlmTests.Run();
if (mode is "llm-vulkan") { IntelligenceSettings.Backend = "vulkan"; try { LlmTests.Run(); } finally { IntelligenceSettings.Backend = "cpu"; } }
if (mode is "service" or "all") ServiceTests.Run();
if (mode is "anim" or "all") AnimationTests.Run();
if (mode is "probe") PlaybackProbe.Run();
if (mode is "matcher" or "all") QualityTests.RunMatcher();
if (mode == "library") QualityTests.RunLibraryResolution();
if (mode is "segmenter" or "all") QualityTests.RunSegmenter();
if (mode is "speech") QualityTests.RunSpeech();
if (mode is "speech-base") QualityTests.RunSpeech(args.Length > 1 ? args[1] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "whisper-models", "ggml-base.en.bin"));
if (mode is "speech-small") QualityTests.RunSpeech(args.Length > 1 ? args[1] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "whisper-models", "ggml-small.en-q5_1.bin"));
if (mode is "stt-one") QualityTests.RunSpeechOne(args.Length > 1 ? args[1] : null);
if (mode == "whisper-idle") QualityTests.RunWhisperIdle();
if (mode is "kws") Environment.ExitCode = WakeWordTests.Run(args.Skip(1).ToArray(), args.Length > 1 && int.TryParse(Environment.GetEnvironmentVariable("AXIOM_KWS_SENSITIVITY"), out int sens) ? sens : 50);
if (mode is "guard" or "all") Environment.ExitCode = Math.Max(Environment.ExitCode, SecurityTests.Run());
