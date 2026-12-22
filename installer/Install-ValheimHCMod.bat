@echo off
setlocal
title ValheimHCMod - Transparent Installer

echo Starting ValheimHCMod Installer...
echo.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-ValheimHCMod.ps1" %*
set EXITCODE=%ERRORLEVEL%

echo.
pause
exit /b %EXITCODE%
