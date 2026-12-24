# Whisper Studio

Native WinUI 3 transcription for Windows x64. Open `artifacts\WhisperStudio\WhisperStudio.exe` after publishing. Keep the executable and its supporting files together.

## Manage speech models

Open **Settings** using the gear at the bottom of the sidebar. Select a section header to expand or collapse **OpenAI Whisper**, **NVIDIA Parakeet** or **Cohere Transcribe** independently. The selected model's family opens at startup. Each header shows the installed count and identifies the selected model even when collapsed.

- Select **Download** to install a model. You can cancel while it downloads. The app verifies the downloaded file before adding it to the cache.
- Select **Use model** to make an installed model the default. Changing the model on the Transcribe screen also updates this preference. The app saves the choice across restarts.
- Select the trash icon and confirm **Delete** to remove a model from this PC. If the selected model is removed, the app selects another installed model when available. With no models installed, the next transcription downloads the selected model.

Switching between Settings and Transcribe keeps your queue and transcripts intact. Model changes are disabled during a batch.

## Transcribe a recording

1. Drag media onto the window or choose **Add files**. Multi-select adds a batch. File paths passed on the command line also populate the queue.
2. Select a model, spoken language and device. The device picker prefers an NVIDIA GPU and also offers other Vulkan devices and CPU. For Whisper or Cohere, open **Spoken language** and type a name or language code to filter the list. Click a result or use the arrow keys and Enter. Escape keeps the current selection. Choose **Auto-detect** to let the model identify the language. Parakeet detects the language automatically.
3. Choose **Transcribe** or **Transcribe all**. Files run sequentially with one model loaded for the batch. Select a queue entry to read its timestamped text. An unreadable file shows its own error and the batch continues.
4. Choose **Copy** or **Export** for the selected transcript. Individual exports support UTF-8 text, SubRip and WebVTT. **Export all as text** writes one TXT per completed, nonempty transcript. Collisions get a numbered suffix.

**History saves locally.** Checkpoints, finished transcripts and edits are saved under `%LOCALAPPDATA%\Whisper Studio\History`. Clearing the queue leaves these saved transcripts intact. Search History by filename or transcript text and select an entry to reopen it. The original source file must still be available for playback. Stopping a batch preserves partial results. A retry in the queue starts unfinished files from the beginning. To repeat a completed file with different settings, remove it and add it again.

## Review, record and export

- **Playback** uses the Windows media controls below the queue. Select a timestamp to play from that segment. Windows playback depends on installed codecs, which can differ from FFmpeg's decoding support.
- **Edit** a finished segment with its pencil button. Correct the text or enter a speaker name. You can rename the same speaker across this transcript. Select the magnifier or press Ctrl+F or Ctrl+H to find and replace case-insensitive text within segments.
- **Identify speakers** is optional. Enable it before transcribing or recording. The app downloads the [NVIDIA Nemotron 3 Diarization GGUF](https://huggingface.co/sakasegawa/Nemotron-3-Diarization-GGUF) model (106 MB) on first use. Manage it under Settings → Speaker identification. It assigns numbered labels per recording for up to eight speakers. Overlapping speech and quick interjections can be misattributed. Review the labels before sharing.
- **Record** uses the default Windows microphone after the models load. Windows must allow desktop apps to access the microphone. Speech is sent to the local recognizer in roughly two-to-five-second windows. Choose **Stop recording** to finish the last window. WAV files are saved in `%LOCALAPPDATA%\Whisper Studio\Recordings`. Deleting a microphone entry from History also removes its associated recording after confirmation. Deleting a transcript for an imported file keeps the original.
- **Automatic export** is off by default. In Settings, choose a folder to enable it and select TXT, SRT or VTT. Each completed, nonempty transcript is exported immediately. Existing names receive a numbered suffix. Later edits update History. Export again to save those changes to an external file.

The decoder uses the first audio track. MP4, MP3, WAV, FLAC, M4A, MOV, MKV, AAC, Ogg, Opus, WebM and other formats are supported when FFmpeg can decode them. Speech is processed locally. FFmpeg streams mono 16 kHz audio in short windows, looking for a quiet cut between 15 and 20 seconds. The transcript updates as segments arrive. Window boundaries can split a word. Parakeet typically emits one segment per window, so its subtitle times are approximate.

## Requirements

- Windows 10 version 2004 or later, x64, with the Microsoft Visual C++ x64 runtime. Use a current Vulkan driver for GPU inference.
- FFmpeg on PATH or `ffmpeg.exe` beside `WhisperStudio.exe`. To install FFmpeg with Windows Package Manager, run `winget install --id Gyan.FFmpeg -e`, then reopen the app.
- Internet access for the first use of each uncached model. Whisper and Parakeet come from the [Whisper.net v5 mirror](https://huggingface.co/sandrohanea/whisper.net/tree/v5). Cohere uses the [speech.cpp GGUF conversion](https://huggingface.co/sakasegawa/cohere-transcribe-2.0-GGUF). Models are verified with SHA-256 and stored in `%LOCALAPPDATA%\Whisper Studio\Models`. No account or API key is required. Audio and transcripts stay on the PC.

| Model | Download | Language mode |
| --- | ---: | --- |
| Whisper Base | 148 MB | Auto or manual |
| Whisper Small | 488 MB | Auto or manual |
| Whisper Large v3 Turbo Q5_0 | 574 MB | Auto or manual |
| NVIDIA Parakeet TDT 0.6B v3 Q8_0 | 669 MB | Automatic across 25 supported languages |
| Cohere Transcribe 2 (2B, Q8_0) | 2,295 MB | Auto or manual across 14 languages |

[Cohere Transcribe 2](https://huggingface.co/CohereLabs/cohere-transcribe-2.0) is by Cohere Labs under Apache 2.0. It supports Arabic, Chinese, Dutch, English, French, German, Greek, Italian, Japanese, Korean, Polish, Portuguese, Spanish and Vietnamese. Whisper Studio runs the model locally using the [speech.cpp v0.20.1](https://github.com/nyosegawa/speech.cpp/releases/tag/v0.20.1) C API with Vulkan or CPU. The first build downloads the Windows runtime and license files into `artifacts` and verifies them against the hashes in `Speech/Cohere.targets`. The app uses the model's segment timestamps where available.

[OpenAI Whisper](https://github.com/openai/whisper) is MIT licensed. [NVIDIA Parakeet TDT 0.6B v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3) is by NVIDIA under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The app downloads the converted and quantized Q8_0 model from the [ggml conversion mirrored by Whisper.net](https://huggingface.co/sandrohanea/whisper.net/blob/v5/parakeet/README.md). [Whisper.net](https://github.com/sandrohanea/whisper.net) provides the native CPU and Vulkan runtimes.

## Build and test

Use the .NET 10 SDK on Windows. The desktop project is `Studio/Studio.csproj`. The real-time decoding, model cache and inference code is in `Speech/`. From the repository root in PowerShell, publish the unpackaged executable and its .NET and Windows App SDK dependencies with

```powershell
.\build.ps1
```

For export tests and a GPU integration test, run

```powershell
dotnet run --project Tests -c Release
dotnet run --project Tests -c Release -- "C:\Recordings\speech.wav" "C:\Recordings\video.mp4"
```

Supply English speech for the GPU test. It loads Whisper Base, Parakeet v3, Cohere Transcribe 2 and the diarization model, checks the Vulkan runtime and validates speaker labels, segment order and duration.

The UI test executable also accepts `--review-only` for the history, export, playback, editing and live input test. Use a 16 kHz mono PCM 16-bit WAV and an MP4 exceeding 20 seconds with several speech segments. The test feeds the WAV through the microphone framing code without opening a capture device. Test history and exports stay under `artifacts/test-history`.

An optional UI test build reads `artifacts/jfk.wav` and `artifacts/test.mp4` from the working directory. Use an English sample and a longer clip with speech. Leave `artifacts/missing.wav` absent. This build exercises the actual window, saves renders and writes `artifacts/smoke.log` before closing. It tests download and deletion with a temporary copy of Whisper Base and uses a separate selection file under `artifacts`. Internet access is required. Rebuild normally for interactive use.

```powershell
dotnet build Studio/Studio.csproj -c Release -p:Platform=x64 -p:SmokeTest=true
& ".\Studio\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64\WhisperStudio.exe"
```
