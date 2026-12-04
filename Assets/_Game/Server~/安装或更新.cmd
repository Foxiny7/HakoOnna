@echo off
rem HakoOnna game server: install or update (Docs/HakoOnna_UI_Proposal.md 10.10).
rem Double-click it in the unzipped folder. Windows asks for administrator rights,
rem then Install-HakoServer.ps1 next to this file does the work.
cd /d "%~dp0"
net session >nul 2>&1
if errorlevel 1 (
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-HakoServer.ps1"
echo.
pause
