@echo off
setlocal
powershell.exe -NoProfile -File "%~dp0build.ps1"
if errorlevel 1 (pause & exit /b 1)
echo Open dist\meeting-recorder\scripts\MeetingDesk.exe
pause
