@echo off
rem SoundSetup diagnose (EXPERIMENTAL). Read only: changes nothing. Double-click it, or press Enter on it. It saves SoundSetup-diagnose.txt on your Desktop.
rem If the Windows audio events part says it needs administrator, right-click this file and choose Run as administrator, then run it again.
set "HERE=%~dp0"
if not exist "%HERE%diagnose.ps1" (echo diagnose.ps1 is missing next to diagnose.bat. Keep both files in the same folder. & pause & exit /b 1)
powershell -NoProfile -ExecutionPolicy Bypass -File "%HERE%diagnose.ps1"
echo.
echo Press any key to close this window.
pause >nul
