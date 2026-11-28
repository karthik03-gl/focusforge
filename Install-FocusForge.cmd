@echo off
setlocal
cd /d "%~dp0"
title FocusForge Setup

where node.exe >nul 2>nul
if errorlevel 1 (
  echo Node.js 24 or newer is required.
  echo Download it from https://nodejs.org/
  pause
  exit /b 1
)

echo Preparing FocusForge...
call npm.cmd install --no-audit --no-fund
if errorlevel 1 goto :failed
call npm.cmd run build:desktop
if errorlevel 1 goto :failed
call npm.cmd run build:extension
if errorlevel 1 goto :failed

echo Installing startup and shortcuts...
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Install-FocusForge.ps1"
if errorlevel 1 goto :failed

echo.
echo FocusForge is installed. Use the Desktop or Start Menu shortcut from now on.
timeout /t 4 >nul
exit /b 0

:failed
echo.
echo FocusForge setup did not complete. Review the error above.
pause
exit /b 1
