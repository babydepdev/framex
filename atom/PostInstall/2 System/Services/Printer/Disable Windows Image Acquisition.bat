@echo off
title Disable Windows Image Acquisition
echo Disabling Windows Image Acquisition...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config stisvc start= disabled >nul
sc stop stisvc >nul 2>&1
echo Windows Image Acquisition disabled.
pause
