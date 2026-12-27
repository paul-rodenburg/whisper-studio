# Whisper Studio

Native WinUI 3 transcription for Windows x64. Open `artifacts\WhisperStudio\WhisperStudio.exe` after publishing. Keep the executable and its supporting files together.

## Working in Whisper Studio

- **Getting started** in Settings walks through choosing a model, approving its download, adding a file and starting transcription. You can close the guide at any step. Drag audio or video onto Transcribe to add it directly.
- Open **Models** from the sidebar. **Settings → Advanced mode** reveals file precision and the full Ollama tag list. Simple mode keeps the current selections and shows common variants. You can always type a complete Ollama tag.
- The hardware card estimates which multilingual speech model fits the selected device. **Use model** selects it. First use downloads missing weights. The estimate reserves a quarter of available memory and approximates model working memory from the weight file size. GPU drivers and other running apps affect available memory.
- **Compare models** shows languages, download sizes and estimated memory. [OpenAI's A100 figures](https://github.com/openai/whisper#available-models-and-languages) are relative to Whisper Large. [Cohere's English results](https://huggingface.co/CohereLabs/cohere-transcribe-2.0) use word error rate and batched throughput on an H200. These figures have different baselines. **Benchmark** tests the first 30 seconds of a recording on this PC. Choose clear speech. Results include decoding, exclude model loading and show how many seconds of audio were processed per second of elapsed time.
- **Storage** lists installed speech models. Unused means outside the active selection, current queue and saved presets. Refresh **Translation and summaries** to include Ollama models. Ollama can share storage between tags. Deletion requires confirmation.
- **Pause** takes effect after the current audio window. **Resume** continues with the same model state. You can stop a paused batch. Batch progress assigns one share to each file and uses the current file's processed fraction. The finish estimate excludes pauses and can vary for mixed durations or models. Retry failed files directly, try CPU once or download the missing model from the error message.
- File and batch notifications are off by default. Enable them separately in Settings. Windows notification settings determine delivery. Individual notifications include the file name.

## Reviewing a transcript

Select a file after transcription. Click its waveform to seek, or drag over a region and select the scissors to open **File options** with that range. The waveform is generated locally when idle. Playback follows timed Whisper words, with segment highlighting when word timings are unavailable. Find and text selection take priority.

Open **Transcript → Tools** to review uncertain words below 60% confidence, compare against another saved transcript, edit speaker names and colors, see each speaker's share of labeled speech, or preview subtitles with a custom font, color, size and position. Styling affects the preview only. Version history retains the last 25 saved snapshots before edits. Restoring a version keeps the current one available. Deleting its History entry also removes its snapshots.

The **Translation** and **Summary** tabs run the selected local Ollama models. Save the results before removing a file or closing the app. **Tools** uses the summary model for grammar and punctuation, chapters and questions. Review corrections before saving. Changed lines lose their original word timings. Save generated chapters as bookmarks. Click an answer's timestamp to review the cited audio. Answers are generated per excerpt and can contain errors.

**Settings → After transcription** optionally adds translations and Markdown summaries to automatic exports. Choose the source and target languages for this workflow. Set an automatic export folder and enable export globally or per file. Translations use the chosen transcript format. Original exports are written first and kept if an AI task fails.

## Appearance and language

In **Settings → Appearance**, choose **System**, **Light**, or **Dark**. System follows the Windows app theme. **App language** supports English, Dutch, Simplified Chinese, Hindi, Spanish, Arabic, French, Bengali, Portuguese, Indonesian and Urdu. Arabic and Urdu use a right-to-left layout. Both settings apply immediately and are remembered in `%LOCALAPPDATA%\Whisper Studio\appearance.json`.

Changing the interface preserves your queue, transcripts and spoken-language selection. Search **Spoken language** by localized name, English name or language code. Built-in control text, such as playback buttons, follows the app language at startup. Restart after switching to update controls that are already open. File pickers, release notes and technical details in errors may use the Windows language or English.

## Updates and earlier versions

Open **Settings → Updates**.

- **Include prereleases** also offers versions marked as a prerelease on GitHub. Turning it off keeps the installed prerelease until a newer stable version is published.
- **Choose version** lists every earlier version on GitHub with its date and release notes. **Restore** downloads and verifies the package, then asks to restart. Automatic updates are turned off so the restored version stays installed. To return to the latest version, use **Check for updates**.
- Releases without a Velopack package, such as v0.1, open on GitHub instead. Restoring requires the Setup or portable version. Transcripts and models are kept. Versions before this feature have no version list.

## Manage speech models

Open **Models** from the sidebar. Select a section header to expand or collapse **OpenAI Whisper**, **NVIDIA Parakeet** or **Cohere Transcribe** independently. The selected model's family opens at startup. Each header shows the installed count and identifies the selected model even when collapsed.

- Select **Open models folder** beside the storage total to view downloaded models in File Explorer.
- Choose a file from the dropdown beside a model. Each option shows its precision and download size. A check mark identifies the current choice and a dot marks other installed files. Lower-bit quantization usually uses less disk space and memory and can reduce accuracy. Keep the default if unsure.
- Select **Download** to install a model. You can cancel while it downloads. The app verifies the downloaded file before adding it to the cache.
- Select **Use model** to make an installed model the default. The Transcribe picker shows each model's default and any installed or selected variants. Changing the model there also updates this preference. The app saves the choice across restarts.
- Select the trash icon and confirm **Delete** to remove a model from this PC. If the selected model is removed, the app selects another installed model when available. With no models installed, the next transcription downloads the selected model.

Switching between Models and Transcribe keeps your queue and transcripts intact. Model changes are disabled during a batch.

### Model labels

Each task has one **Recommended** starting point. **Selected** shows what you actually use. The labels compare the featured choices below. Speed and quality vary with language, recording, hardware and precision.

| Task | Recommended | Fastest | Most accurate |
| --- | --- | --- | --- |
| Transcription | Whisper Large v3 Turbo | Cohere Transcribe 2 Nano | Cohere Transcribe 2 |
| Speaker identification | NVIDIA Nemotron 3 Diarization | — | — |
| Translation | `translategemma:12b` | `translategemma:4b` | `translategemma:27b` |
| Summary | `qwen3:4b` | `qwen3:0.6b` | `qwen3:32b` |

Speech labels appear on the model row and its default precision in the picker. [Whisper Turbo](https://github.com/openai/whisper#available-models-and-languages) balances speed and language coverage. The speed and accuracy choices use [Cohere’s published English transcription results](https://huggingface.co/CohereLabs/cohere-transcribe-2.0). Check the supported language before choosing. Speaker identification has only one model with several precisions.

Under **Models → Translation and summaries**, select a model in the comparison to preview the exact tag. Use **Download** to install it, then choose its task on the installed row. The three [TranslateGemma](https://ollama.com/library/translategemma) sizes and three featured dense [Qwen3](https://ollama.com/library/qwen3) sizes illustrate the trade-off between speed and quality. The summary ranking is a size-based estimate. Other Ollama tags remain available through search.

## Transcribe a recording

1. Drag media onto the window or choose **Add files**. Multi-select adds a batch. File paths passed on the command line also populate the queue.
2. Select a model, spoken language and device. The device picker prefers an NVIDIA GPU and also offers other Vulkan devices and CPU. For Whisper or Cohere, open **Spoken language** and type a name or language code to filter the list. Click a result or use the arrow keys and Enter. Escape keeps the current selection. Choose **Auto-detect** to let the model identify the language. Parakeet v3 detects the language automatically. English- and Japanese-only models lock the language picker and preserve your multilingual preferences.
3. Choose **Transcribe** or **Transcribe all**. Files run in queue order. Consecutive files with matching model settings reuse the loaded engine. Select a queue entry to read its timestamped text. An unreadable file shows its own error and the batch continues.
4. Choose **Copy** or **Export** for the selected transcript. Individual exports support UTF-8 text, SubRip and WebVTT. **Export all as text** writes one TXT per completed, nonempty transcript. Collisions get a numbered suffix.

**History saves locally.** Checkpoints, finished transcripts and edits are saved under `%LOCALAPPDATA%\Whisper Studio\History`. Clearing the queue leaves these saved transcripts intact. Search History by filename or transcript text and select an entry to reopen it. The original source file must still be available for playback. Stopping a batch preserves partial results. Unfinished files can resume when their source and transcription settings still match.

### Change settings for one file

Right-click a file in **File queue** or select its **…** button, then choose **File options**. Leave an option on **Batch default** to follow the batch. A gear marks files with overrides, which stay with the file when you reorder the queue or restart the app.

- Choose a speech model and a supported spoken language. For Whisper, add names or specialist terms to the shared vocabulary.
- Turn speaker identification and audio cleanup on or off for this file.
- Enter optional start and end times in `hh:mm:ss` or `mm:ss`, including fractional seconds. Leave either field blank to use the start or end of the source. Playback and exported subtitles keep the original timestamps.
- Turn automatic export off or choose TXT, SRT or VTT and a destination folder.

Choose **Save** for the next batch or **Transcribe** to run just this file. The menu also lets you move files up or down, show the source in File Explorer, remove the queue entry or **Reset to batch settings**. **Transcribe again** creates a new entry so the original transcript and edits remain available.

## Review, record and export

- **Playback** uses the Windows media controls below the queue. Select a timestamp to play from that segment. Windows playback depends on installed codecs, which can differ from FFmpeg's decoding support.
- **Delete text** during transcription or review. Highlight words within one timestamped segment and press Delete or Backspace. The trash button removes the selected text in that row, or the whole segment if nothing is selected. Undo with the curved arrow or Ctrl+Z. Each queued file keeps its own deletion history until you edit, replace, restart or remove it. The original media and remaining timestamps stay unchanged. History, Copy and subsequent exports use the updated text. Previously exported files stay unchanged.
- **Edit** a finished segment with its pencil button. Correct the text or enter a speaker name. You can rename the same speaker across this transcript. Select the magnifier or press Ctrl+F or Ctrl+H to find and replace case-insensitive text within segments.
- **Identify speakers** is optional. Enable it before transcribing or recording. The app downloads the [NVIDIA Nemotron 3 Diarization GGUF](https://huggingface.co/sakasegawa/Nemotron-3-Diarization-GGUF) model (106 MB by default) on first use. Manage it under Models → Speaker identification. It assigns numbered labels per recording for up to eight speakers. Overlapping speech and quick interjections can be misattributed. Review the labels before sharing.
- **Record** uses the default Windows microphone after the models load. Windows must allow desktop apps to access the microphone. Speech is sent to the local recognizer in roughly two-to-five-second windows. Choose **Stop recording** to finish the last window. WAV files are saved in `%LOCALAPPDATA%\Whisper Studio\Recordings`. Deleting a microphone entry from History also removes its associated recording after confirmation. Deleting a transcript for an imported file keeps the original.
- **Automatic export** is off by default. In Settings, choose a folder to enable it and select TXT, SRT or VTT. Each completed, nonempty transcript is exported immediately. Existing names receive a numbered suffix. Later edits update History. Export again to save those changes to an external file.

The decoder uses the first audio track. MP4, MP3, WAV, FLAC, M4A, MOV, MKV, AAC, Ogg, Opus, WebM and other formats are supported when FFmpeg can decode them. Speech is processed locally. FFmpeg streams mono 16 kHz audio in short windows, looking for a quiet cut between 15 and 20 seconds. The transcript updates as segments arrive. Window boundaries can split a word. Parakeet typically emits one segment per window, so its subtitle times are approximate.

## Requirements

- Windows 10 version 2004 or later, x64, with the Microsoft Visual C++ x64 runtime. Use a current Vulkan driver for GPU inference.
- FFmpeg and FFprobe are bundled with the Windows build. The build downloads and verifies the pinned LGPL distribution in Speech/FFmpeg.targets.
- Internet access for the first use of each uncached model. Downloads use pinned Hugging Face revisions and SHA-256 verification. The cache is in `%LOCALAPPDATA%\Whisper Studio\Models`. No account or API key is required. Audio and transcripts stay on the PC.

### Model coverage

| Family | Available models | Language mode | File variants |
| --- | --- | --- | --- |
| OpenAI Whisper | Tiny, Base, Small, Medium, Large v1/v2/v3 and Large v3 Turbo | Automatic or manual | F16, Q8_0, Q5_1, Q5_0, Q4_1, Q4_0 |
| OpenAI Whisper English | Tiny.en, Base.en, Small.en, Medium.en | English | Same six variants |
| NVIDIA Parakeet TDT 0.6B v3 | Multilingual | Automatic across 25 languages | F32, F16, Q8_0, Q6_K, Q5_K, Q4_K, Q4_0 |
| NVIDIA Parakeet TDT 0.6B v2 | English | English | F16, Q8_0, Q5_0, Q4_0 |
| Parakeet TDT-CTC 0.6B | NVIDIA JA and DeNA JA Dialogue | Japanese | F16, Q8_0, Q6_K, Q5_K, Q4_K |
| Cohere Transcribe | 2 and 2 Nano | Automatic or manual across 14 languages | F16, Q8_0, Q6_K, Q5_K, Q4_K |
| NVIDIA Nemotron 3 Diarization | 99M speaker identification | Independent of the transcription model | F32, F16, Q8_0 |

The 18 transcription models have 103 downloadable files. The three speaker files are separate. The catalog covers the [OpenAI Whisper releases](https://github.com/openai/whisper#available-models-and-languages) and both [Cohere Transcribe 2 sizes](https://huggingface.co/CohereLabs/cohere-transcribe-2.0-nano). The bundled engines cannot run every NVIDIA or Cohere checkpoint. Whisper.net 1.9.6 rejects Parakeet TDT 1.1B's 42 encoder layers (maximum 24). Other Parakeet CTC, RNNT, streaming and hybrid checkpoints outside the table and the earlier Cohere March and Arabic releases are excluded. Whisper Studio requires an engine-compatible conversion for each model.

[Cohere Transcribe 2](https://huggingface.co/CohereLabs/cohere-transcribe-2.0) and Nano are by Cohere Labs under Apache 2.0. They support Arabic, Chinese, Dutch, English, French, German, Greek, Italian, Japanese, Korean, Polish, Portuguese, Spanish and Vietnamese. Whisper Studio runs the model locally using the [speech.cpp v0.20.1](https://github.com/nyosegawa/speech.cpp/releases/tag/v0.20.1) C API with Vulkan or CPU. The first build downloads the Windows runtime and license files into `artifacts` and verifies them against the hashes in `Speech/Cohere.targets`. The app uses the model's segment timestamps where available.

[OpenAI Whisper](https://github.com/openai/whisper) is MIT licensed. [Whisper.net](https://github.com/sandrohanea/whisper.net) runs the [Whisper and Parakeet v3 mirror](https://huggingface.co/sandrohanea/whisper.net/tree/v5) and the [Parakeet v2 GGML conversion](https://huggingface.co/JoaoZaokk/parakeet-tdt-0.6b-v2-ggml). The [speech.cpp Parakeet](https://github.com/nyosegawa/speech.cpp/blob/v0.20.1/docs/models/parakeet.md) and [Cohere](https://github.com/nyosegawa/speech.cpp/blob/v0.20.1/docs/models/cohere-transcribe.md) ports run the GGUF files. Exact revisions, sizes and checksums are in [ModelCatalog.cs](Speech/ModelCatalog.cs).

The Parakeet conversions are quantized or converted from NVIDIA [v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3), [v2](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v2), [Japanese](https://huggingface.co/nvidia/parakeet-tdt_ctc-0.6b-ja) and [DeNA's Japanese dialogue fine-tune](https://huggingface.co/dena-ai/parakeet-tdt_ctc-0.6b-ja-dialogue), under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).

## Review and workflow tools

- Open the menu on a subtitle to review its word timings, edit its time range, split or merge it, or add a bookmark. New Whisper transcripts include word confidence and timed playback. Other engines retain segment timestamps.
- To retranscribe a range, set the model and spoken language in the toolbar, then choose the retranscription action in the subtitle editor. The original segment is replaced after recognition succeeds.
- Enable **Clean audio** to reduce noise and normalize volume for file transcription. The adjacent play button previews a cleaned excerpt starting at the current playback position.
- **Record** lets you select the microphone, system audio, or both. Audio capture requires available Windows input and playback devices.
- **Settings → Transcription workflow** manages Whisper vocabulary, watch folders and presets. A watched folder queues files after two scans with the same size and modification time. Start transcription from the queue.
- Unfinished files return to the queue after restart. Files can resume from their processed audio checkpoint when the source and settings match. Speaker identification restarts the unfinished file to preserve consistent speaker labels.
- Search History for a phrase and select the result to open the matching segment. Bookmarks and notes are stored with transcript history.
- The Export menu includes Markdown and Word documents with configurable timestamps and speaker labels. It also offers translation with optional bilingual TXT, SRT or VTT export, and a summary with decisions and action items.

## Local translation and summaries

Open **Models → Translation and summaries**.

1. If Ollama is already running on this PC at `127.0.0.1:11434`, Studio uses it. Otherwise choose **Download** on the Ollama row. Studio downloads the [standalone Windows x64 runtime](https://docs.ollama.com/windows) (v0.40.26, 1.81 GB), checks SHA-256 and extracts it under `%LOCALAPPDATA%\Whisper Studio\Ollama`. Allow room for the archive, extracted runtime and model files. The app starts its own copy on demand with cloud features disabled and closes it on exit.
2. Select a family in the search box or type its name and press Enter. Choose a size or quantization in **Model variant**, then select **Download**. Progress reflects the layer currently transferring. Cancel stops the request. Ollama can reuse partial downloads.
3. For an exact version, enter a full tag like `qwen3:4b`, `translategemma:4b-it-q4_K_M`, `publisher/model:tag`, or a compatible Hugging Face GGUF reference such as `hf.co/publisher/repository:Q4_K_M`. The app reads families and tags from the [Ollama library](https://ollama.com/library). The six suggested families and exact tag entry are available if the live catalog fails. Downloads require internet access.
4. Choose **Translation** and **Summary** on the installed rows. The two choices are saved independently. A compatible model can do both jobs. Select a highlighted task again to clear it. Existing single-model preferences carry over.
5. Open a transcript and use **Export** to translate timed subtitles or generate a Markdown summary. TranslateGemma needs both the source and target language. It processes one cue at a time to preserve timestamps. General chat models use structured output in groups of up to 12 subtitles. Check names, numbers and decisions before sharing.

### Choosing a model

| Model | Suggested use | Example tags |
| --- | --- | --- |
| [TranslateGemma](https://ollama.com/library/translategemma) | Dedicated translation across 55 languages. Choose this for subtitle translation, including Dutch. | `translategemma:4b`, `12b`, `27b` |
| [Qwen 3](https://ollama.com/library/qwen3) | Multilingual instructions, translation and summaries. The picker defaults to 4B. | `qwen3:4b`, `8b`, `14b` |
| [Gemma 3](https://ollama.com/library/gemma3) | Multilingual summaries and general text tasks. | `gemma3:4b`, `12b`, `27b` |
| [Llama 3.2](https://ollama.com/library/llama3.2) | Compact summaries in supported languages. | `llama3.2:1b`, `3b` |
| [Aya Expanse](https://ollama.com/library/aya-expanse) | Multilingual text generation in 23 languages. | `aya-expanse:8b`, `32b` |
| [Mistral Small 3.2](https://ollama.com/library/mistral-small3.2) | Instruction following for structured meeting notes on machines with more memory. | `mistral-small3.2:24b` |

Very small models can copy text unchanged or give inaccurate translations. Download size is different from memory required for inference. Availability, model licenses, supported languages and hardware requirements vary by tag.

Only local chat-capable models can process transcripts. Embedding models can be managed but cannot translate or summarize. Cloud-only models cannot be downloaded for offline use. The app checks the local model details before sending text. Audio stays in Whisper Studio. Model discovery and downloads contact the public catalog and model hosts.

The refresh button reloads the catalog and installed models. Models are stored in Ollama's cache (normally `%USERPROFILE%\.ollama\models`, configurable through `OLLAMA_MODELS`). Deleting a model after confirmation removes that tag from Ollama for other apps too. The speech model cache is separate.

## Build and test

Use the .NET 10 SDK on Windows. The build script creates a Velopack installer, portable package and update feed in `artifacts/release/<version>`. Rebuilding clears that version’s output folder. See RELEASE_README.md for the GitHub release assets.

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

The default console tests check that all language files are complete and that no interface text is hardcoded. They run prerelease and rollback checks against a local copy of the GitHub API, plus offline checks for model names, cloud filtering and streaming downloads. For live checks use `dotnet run --project Tests -c Release -- --ollama artifacts/ollama-smoke`. This uses a dedicated test profile, port 21439 and temporary Gemma 3 and Qwen 3 models. Add `--translation` to test TranslateGemma 4B instead. The tests download the runtime if missing and require several GB of space. The WinUI smoke build also accepts `--text-models-only` to check local model selection, capability filtering and localization.

Use `dotnet run --project Tests -c Release -- --releases` to list the versions the app finds on GitHub. Use `--deletion-only` to check live selection, segment removal, undo, search, history and export. Use `--appearance-only` to check translations and themes, followed by `--restore-only` to check the saved language and theme at startup. Use `--studio-only` for waveform, version, device and batch checks and `--studio-ai-only` for deterministic Ollama fixtures and review dialogs. `--translations-only` opens every page and dialog in Chinese and fails on untranslated text. `--notify-only` shows one Windows notification, checks delivery and removes it. The UI test executable also accepts `--review-only` for the history, export, playback, editing and live input test. Use a 16 kHz mono PCM 16-bit WAV and an MP4 exceeding 20 seconds with several speech segments. The test feeds the WAV through the microphone framing code without opening a capture device. Test history and exports stay under `artifacts/test-history`.

An optional UI test build reads `artifacts/jfk.wav` and `artifacts/test.mp4` from the working directory. Use an English sample and a longer clip with speech. Leave `artifacts/missing.wav` absent. This build exercises the actual window, saves renders and writes `artifacts/smoke.log` before closing. It tests download and deletion with a temporary copy of Whisper Base and uses a separate selection file under `artifacts`. Internet access is required. Rebuild normally for interactive use.

```powershell
dotnet build Studio/Studio.csproj -c Release -p:Platform=x64 -p:SmokeTest=true
& ".\Studio\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64\WhisperStudio.exe"
```
