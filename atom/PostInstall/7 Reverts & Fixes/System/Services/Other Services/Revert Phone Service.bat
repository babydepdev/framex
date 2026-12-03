@echo off
title Revert Phone Service
echo Reverting Phone Service...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config PhoneSvc start= manual >nul
sc start PhoneSvc >nul 2>&1
echo Phone Service reverted.
pause