# Whisper Studio 1.3.0

Whisper Studio is a native Windows WinUI 3 application for local audio and video transcription.

## New in 1.3

Use [Studio/ReleaseNotes.md](Studio/ReleaseNotes.md) as the description of the GitHub release. The app shows the same notes when it offers the update.

## Updates and setup

- **Automatic updates** — Velopack checks GitHub Releases and downloads updates automatically on startup. Review release notes and restart when ready. Settings includes manual checks and a switch to disable automatic updates.
- **Release notes and getting started** — View the installed version's Markdown notes in Settings. The getting-started guide opens on first launch and after a version change, and can be reopened in Settings.
- **Transcription progress** — See file progress and an estimated finish time while processing recordings.
- **Bundled FFmpeg** — The Windows package includes FFmpeg and FFprobe for media decoding.
- **GitHub shortcut** — Open the project repository from Settings.

## Transcription and review

- Transcribe individual files or batches in MP4, WAV, MP3, FLAC, M4A, MKV, WebM and other supported formats.
- See text as it is transcribed and record from the default microphone.
- Identify speakers, play media from clickable timestamps, and edit transcripts.
- Delete selected text or entire segments and undo deletions.
- Search and replace text, browse automatically saved history, and export TXT, SRT or VTT.
- Configure automatic batch export to a folder.

## Models and appearance

- Run Whisper, NVIDIA Parakeet v3 and Cohere Transcribe 2 locally using Vulkan GPU or CPU.
- Manage models in expandable groups on the Models page. Download, select, delete or open the model folder in Explorer.
- Choose System, Light or Dark appearance.
- Choose from 11 interface languages, including Dutch, with right-to-left layouts for Arabic and Urdu.

## Installation

Download the Windows x64 Velopack Setup executable from the release assets and run it. The app includes the .NET runtime, Windows App SDK and FFmpeg. Model downloads require an internet connection. GPU inference requires a compatible Vulkan driver.

## Updates

Open Settings to check for updates, view release notes or disable automatic checks. Velopack releases require the generated release feed and packages to be uploaded together to the GitHub release.

## Build a release

On Windows with the .NET 10 SDK, run `.\build.ps1 -Version 1.3.0`. The script replaces the contents of `artifacts/release/1.3.0`.

Attach these assets to the GitHub release tagged `v1.3.0`.

- `WhisperStudio-win-Setup.exe` for installation
- `WhisperStudio-win-Portable.zip` for portable use
- `releases.win.json` and `WhisperStudio-1.3.0-full.nupkg` for in-app updates

Prereleases use a version such as `.\build.ps1 -Version 1.4.0-beta.1`. Select **Set as a pre-release** on GitHub. Only people who enabled **Include prereleases** are offered it. Keep `releases.win.json` and the `.nupkg` attached to old releases, because the version list in Settings restores from them.

Keep `assets.win.json` for Velopack CLI publishing. `RELEASES` is for legacy Squirrel clients.

The first build downloads the pinned FFmpeg distribution and native speech runtime. FFmpeg licensing information is included alongside the binaries.
