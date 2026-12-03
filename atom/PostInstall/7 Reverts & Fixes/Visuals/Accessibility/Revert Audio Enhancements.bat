@echo off
title Revert Audio Enhancements
echo Reverting audio enhancements...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg delete "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Audio" /v "DisableEnhancements" /f >nul 2>&1
reg delete "HKCU\SOFTWARE\Microsoft\Multimedia\Audio" /v "UserDuckingPreference" /f >nul 2>&1
echo Audio enhancements reverted.
pause