@echo off
rem Builds CreapsSetup.exe (installer stub), creaps-pack.exe and CreapsHub.exe. Output: build.log
rem   Build.cmd        developer build into App\
rem   Build.cmd test   test build (honors CREAPS_GITHUB_API) into Tests\bin\, for update tests against a fake GitHub
if /i "%~1"=="test" (powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" -Test) else (powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1")
set ERR=%ERRORLEVEL%
if "%~1"=="" pause
exit /b %ERR%
