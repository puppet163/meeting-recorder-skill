<img src="assets/M.png" width="76" alt="Meeting Recorder">

# Meeting Recorder Skill

[简体中文](README.md) · [Model sources](THIRD_PARTY.md) · [Tests](docs/testing.md)

A Windows recorder with a compact desktop overlay, a loopback web workspace and a command-line skill for agents. The recorder runs independently of the calling agent. The interface is primarily in Chinese.

![Browser workspace with fictional meeting data](docs/workspace.jpg)

## Build and run

Use Windows x64, .NET Framework 4.8 and Windows PowerShell 5.1. Clone the repository to a local fixed drive. Double-click `build.cmd` or run the following in Windows PowerShell from the source directory.

```powershell
.\build.ps1
.\dist\meeting-recorder\scripts\meeting.exe doctor
.\dist\meeting-recorder\scripts\MeetingDesk.exe
```

Use a fresh output directory when rebuilding, for example `.\build.ps1 -Output dist2`. For agent use, import the generated `dist\meeting-recorder.zip` into a compatible host that can execute local Windows programs. Keep the generated skill directory intact. Install models separately after importing, or share a local directory through `MEETING_MODELS`.

Recording works without downloading models. In automatic mode, the application may fall back to an installed Windows Simplified Chinese speech recognizer or record audio only. For optional on-device Chinese and English transcription and speaker embeddings, read [the component notes](THIRD_PARTY.md) before running the following with Python 3.10+.

```powershell
py -3 tools\get_models.py dist\meeting-recorder\scripts\models --profile sense --download
```

## 0.5.0 recording recovery and media import

- The recorder updates the WAV length and requests a disk flush about every two seconds. After an interruption, listing meetings or checking status can repair a recording created by this version. Review the end of any file marked **已恢复待核对**. Reimport it as a new meeting if the transcript is incomplete. Recovery preserves edits and never starts the microphone. Power loss or storage failure may still cause gaps.
- The recorder follows the default input and output devices and retries disconnected sources. Check `收音提醒.txt` for silence, low levels and disk warnings. Missing audio cannot be reconstructed. Mixed capture reduces highly correlated short echoes in the recognition copy only. Headphones are still recommended.
- Desktop and CLI imports accept WAV, MP3, M4A, AAC (ADTS) and MP4. Windows Media Foundation decodes the first audio track locally. Convert unsupported files to PCM WAV if needed. See [local checks](docs/testing.md).

## Earlier updates

Version 0.4.0 lets you label a complete segment during recording, while paused or after a meeting. Import a UTF-8 TXT or CSV roster with one name and optional role per line. Names with different roles are distinct. Remembering a voice updates the local profile for that name and role. Privacy notices appear alongside actions. Preview matches for a finished meeting with its original recording and segment data, apply selected labels and regenerate the minutes. Manual edits are protected. Undo is available until the transcript changes again.

Version 0.3.0 supports incremental model installation. Run the CLI with models list, models recommend meeting, models check sense, and models use sense. Use models rollback to restore the previous selection. Add --model ID to start or import for a single session. Switches apply to new sessions. The desktop app never downloads models automatically. [Benchmark and limitations](docs/asr-benchmark.md).

## First meeting

Obtain consent before recording or enrolling a voice. Try a fictional WAV first. Open **网页与 Agent** to use the local browser workspace. Desktop controls support playback, editing and voice enrollment. The workspace can queue a task, display live text and export DOCX, PDF or HTML.

- Rule-only extracts and raw transcript exports carry **未处理** (unprocessed). Mixed results show **部分处理** (partial). Check all generated drafts against the source.
- An agent can claim confirmed tasks via the [skill](skill/meeting-recorder/SKILL.md). An inactive chat cannot be woken by a skill alone. The optional Codex CLI adapter starts its own session. Custom EXE handlers must implement the [job protocol](docs/agent-jobs.md).
- Translation and local model analysis use an optional Chat Completions service on loopback. The service or an agent may forward text to a cloud provider and incur charges. Review the data scope before authorizing it.
- Audio, transcripts, speaker embeddings, jobs and caches are stored in plaintext under the current user's local application data in `LocalMeeting`, configurable with `MEETING_HOME`. Use a non-synced folder. Keep the browser launch URL private and run only trusted handlers.
- Speaker labels are tentative. Overlapping speech, background noise, device failure and disk exhaustion can affect results. A recording cannot be guaranteed to survive a crash or power loss.

Original project files are licensed under [Apache-2.0](LICENSE). External models and runtimes have their own terms. Never attach real meeting data or credentials to an issue.
