@echo off
setlocal
cd /d "%~dp0"
title FocusForge Portable Builder

echo Building FocusForge portable release...
call npm.cmd install --no-audit --no-fund
if errorlevel 1 goto :failed
call npm.cmd test
if errorlevel 1 goto :failed
call npm.cmd run build:desktop
if errorlevel 1 goto :failed
call npm.cmd run build:extension
if errorlevel 1 goto :failed
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Stage-Portable.ps1"
if errorlevel 1 goto :failed

echo.
echo Finished: artifacts\release\FocusForge-Portable-win-x64.zip
pause
exit /b 0

:failed
echo.
echo Portable build failed. Review the error above.
pause
exit /b 1
