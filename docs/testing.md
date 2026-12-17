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

## Recording recovery and imports (0.5.0)

Use fresh output directories and sample speech only. Set `MEETING_MODELS` to an existing local model directory with the `bi` model installed. The recovery test terminates only its own replay process. Use a WAV longer than 10 seconds. The import test uses a short speech sample of about six seconds and requires FFmpeg on PATH to generate fixtures. The application itself uses Windows Media Foundation.

~~~powershell
py -3 tests\recovery.py $cli .\verify-recovery .\fixtures\long.wav
py -3 tests\media.py $cli .\verify-media .\fixtures\0.wav
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /platform:x64 /codepage:65001 /optimize+ /out:verify-media\CaptureProbe.exe tests\CaptureProbe.cs src\Audio.cs src\CaptureHealth.cs src\Media.cs
.\verify-media\CaptureProbe.exe
.\verify-media\CaptureProbe.exe --duration .\verify-media\two-hours.wav
~~~

The probe simulates device changes, signal levels, low disk space and delayed echoes. Its optional duration check writes and reads two hours of PCM at accelerated speed (about 230 MB). Test real microphones, loudspeakers, device disconnections and long sessions separately with participants' consent.

## 发言人回归

仅使用独立测试目录与非敏感清晰单人样音。第一项的样音目录需有 0.wav 和装好声纹组件的 offline 子目录。第二项使用本机 Playwright 和 Chromium，可指定 PW_MODULE 和 PW_CHROME，并设置 MEETING_MODELS。

~~~text
py -3 tests/speakers.py meeting.exe 新目录一 样音目录
node tests/speaker-web.cjs meeting.exe 新目录二 样音绝对路径
~~~

检查同名不同角色、录音中登记、前后端并发、暂停中登记、手改保护、旧版本失效、选择性改名、撤销和过期纪要。样音演练不能代替物理麦克风和真实多人的准确率测试。
