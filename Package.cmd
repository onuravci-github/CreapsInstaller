@echo off
rem Release build (no test code) of creaps-pack.exe and CreapsHub.exe (+ .sha256) into Dist\.
rem Drop an app's manifest.json on this file to build its Setup.exe right away.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" -Release
if errorlevel 1 goto end
if not "%~1"=="" "%~dp0Dist\creaps-pack.exe" "%~1"
:end
set ERR=%ERRORLEVEL%
pause
exit /b %ERR%
