@echo off
rem Starts ExpenseDashboard and keeps it up to date from GitHub Releases.
rem Keep this file ASCII and tiny: it never updates itself. The logic lives in
rem launch.ps1, which is replaced together with each installed version.
setlocal DisableDelayedExpansion
title ExpenseDashboard

if not defined EXPENSE_DASHBOARD_HOME set "EXPENSE_DASHBOARD_HOME=%LOCALAPPDATA%\ExpenseDashboard"
if not defined EXPENSE_DASHBOARD_RELEASES set "EXPENSE_DASHBOARD_RELEASES=https://github.com/Blex01000001/ExpenseDashboard/releases"
set "LAUNCHER=%EXPENSE_DASHBOARD_HOME%\launch.ps1"

if exist "%LAUNCHER%" goto run

echo Downloading the launcher from GitHub...
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Net.ServicePointManager]::SecurityProtocol='Tls12'; $null = New-Item -ItemType Directory -Force -Path $env:EXPENSE_DASHBOARD_HOME; Invoke-WebRequest -UseBasicParsing -TimeoutSec 30 -Uri ($env:EXPENSE_DASHBOARD_RELEASES + '/latest/download/launch.ps1') -OutFile ($env:LAUNCHER + '.new'); Move-Item -Force -LiteralPath ($env:LAUNCHER + '.new') -Destination $env:LAUNCHER" <nul
if not exist "%LAUNCHER%" goto failed

:run
powershell -NoProfile -ExecutionPolicy Bypass -File "%LAUNCHER%"
if errorlevel 1 goto failed
exit /b 0

:failed
echo.
echo ExpenseDashboard did not start. See the message above.
pause
exit /b 1
