@echo off
title Revert Windows Image Acquisition
echo Reverting Windows Image Acquisition...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config stisvc start= auto >nul
sc start stisvc >nul 2>&1
echo Windows Image Acquisition reverted.
pause