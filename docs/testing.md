# Local checks

Build first. Run tests in new directories outside any real meeting library. All example paths here are relative to the repository root. The scripts intentionally preserve outputs for inspection.

## Check export labels

Install Python 3.10+ and PyMuPDF in a test environment. No audio, model, or external AI service is required.

```powershell
$cli = (Resolve-Path '.\dist\meeting-recorder\scripts\meeting.exe').Path
py -3 tests\status021.py $cli .\verify-labels
```

## Browser and agent queue

Supply Node.js, Playwright and a local Chromium executable. Set `PW_MODULE` to the Playwright module path if it is not on Node's search path, and `PW_CHROME` to the local Chromium executable path. Use a synthetic library. Manual mode does not invoke an external model.

```powershell
node tests\webcheck.cjs $cli (Join-Path $PWD 'verify-web') manual
```

The optional codex mode sends fictional meeting text to a configured agent and may consume quota. Use it only after reviewing the test and your provider settings.

## Audio checks

For `tests/accept.py`, supply the Chinese model archive's 0.wav and 1.wav, plus a synthetic 16 kHz mono WAV named synth.wav with a distinct voice, in one directory. Set `MEETING_MODELS` to an installed model directory. The test also starts a temporary loopback service. The replay tests accept a local WAV and do not request microphone input. The bulk test creates 1,000 synthetic meetings, so run it separately.

```powershell
py -3 tests\accept.py $cli .\verify-accept .\fixtures\0.wav
py -3 tests\reconnect.py $cli .\verify-reconnect .\fixtures\long.wav
```
