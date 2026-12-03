@echo off
title Disable Phone Service
echo Disabling Phone Service...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config PhoneSvc start= disabled >nul
sc stop PhoneSvc >nul 2>&1
echo Phone Service disabled.
pause
