# WinXotic Intelligence third-party notices

## Qwen3-4B-Instruct-2507 (Q4_K_M GGUF)
- Source: https://huggingface.co/Qwen/Qwen3-4B-Instruct-2507
- Quantized artifact: https://huggingface.co/unsloth/Qwen3-4B-Instruct-2507-GGUF
- File: Qwen3-4B-Instruct-2507-Q4_K_M.gguf
- SHA-256: 3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597
- License: Apache License 2.0

## LLamaSharp 0.30.0 and llama.cpp native libraries
- https://github.com/SciSharp/LLamaSharp
- https://github.com/ggml-org/llama.cpp
- License: MIT

## KokoroSharp 0.8.5, MisakiSharp 2.2.0 and ONNX Runtime 1.22.0
- https://github.com/Lyrcaxis/KokoroSharp (MIT License)
- https://github.com/Lyrcaxis/MisakiSharp (MIT License)
- https://github.com/microsoft/onnxruntime (MIT License)
- Local neural speech synthesis on CPU. The Kokoro model is downloaded on first use from the KokoroSharp binary release and cached under `%LOCALAPPDATA%\WinXotic\Intelligence\Voices`.

## Kokoro-82M model and voices
- https://huggingface.co/hexgrad/Kokoro-82M
- Model: kokoro-fp16.onnx (Apache License 2.0)
- Bundled voice files under `voices/` (Apache License 2.0)
- Voice files are local, offline and require no account or API key.

## NAudio 2.4.0
- https://github.com/naudio/NAudio
- License: MIT

## Whisper.net 1.9.0 and whisper.cpp runtime
- https://github.com/sandrohanea/whisper.net
- https://github.com/ggml-org/whisper.cpp
- License: MIT
- Local CPU speech recognition on Windows x64 (AMD and Intel). No CUDA or NVIDIA runtime is bundled.

## Whisper English models (whisper.cpp GGUF)
- https://huggingface.co/ggerganov/whisper.cpp
- Files: ggml-base.en.bin (primary, SHA-256 a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002) and ggml-small.en-q5_1.bin (selective second pass, SHA-256 bfdff4894dcb76bbf647d56263ea2a96645423f1669176f4844a1bf8e478ad30)
- License: MIT (OpenAI Whisper model weights, converted for whisper.cpp)
- Both models run locally and require no account, key or cloud service.

## System.Speech (Windows SAPI)
- Offline speech synthesis and fallback recognition through the Windows Speech API.
- Distributed as part of the .NET runtime package; Microsoft Windows license terms apply.

## FftSharp 2.2.0
- https://github.com/swharden/FftSharp
- License: MIT
