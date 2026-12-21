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
- Local neural speech synthesis on CPU. The offline payload can include the verified KokoroSharpBinaries v2.0.0 kokoro-fp16.onnx (SHA-256 027a25b14aef7d3ae57fd09301ebefbec868e79d55213d07e4f3af442f5ba352). Otherwise it downloads on first use and caches under `%LOCALAPPDATA%\WinXotic\Intelligence\Voices`.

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

## sherpa-onnx 2.0.4 and keyword-spotting model
- https://github.com/k2-fsa/sherpa-onnx (Apache License 2.0)
- NuGet package: org.k2fsa.sherpa.onnx 2.0.4 (includes the native ONNX Runtime library)
- Wake-word model: sherpa-onnx-kws-zipformer-gigaspeech-3.3M-2024-01-01, int8 encoder/decoder/joiner, from https://github.com/k2-fsa/sherpa-onnx/releases/tag/kws-models
- Files under `Intelligence/Assets/kws/`: encoder-epoch-12-avg-2-chunk-16-left-64.int8.onnx (SHA-256 1e721676515bcd42a186979733981213c66c80db680e1cc582dfedf3be76e678), decoder-epoch-12-avg-2-chunk-16-left-64.int8.onnx (SHA-256 e40ff43297abe815e8898494c17e71bba2152d9d40fa3eb803f75d0f7533329a), joiner-epoch-12-avg-2-chunk-16-left-64.int8.onnx (SHA-256 eae9da0c7e1e6c6a3f4cc42d167899c388f6c6701b94cb96320e4f55df79624c), tokens.txt (SHA-256 fd2ded4050a55d2b1578870ba8697d02371980217806b7558bd0a5cc60f3ba53)
- License note: the model repository declares Apache License 2.0. The model was trained on the GigaSpeech XL corpus, whose own terms are non-commercial research/education. It is bundled for personal, non-commercial use with no account, key or cloud service. Review the model weights licence before any commercial distribution.
- Local CPU keyword spotting only. It decodes only the configured wake phrase and runs no speech recognition or language model.

## FftSharp 2.2.0
- https://github.com/swharden/FftSharp
- License: MIT
