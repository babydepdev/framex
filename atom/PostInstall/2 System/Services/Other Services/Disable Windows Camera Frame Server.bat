@echo off
title Disable Windows Camera Frame Server
echo Disabling Windows Camera Frame Server...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config FrameServer start= disabled >nul
sc stop FrameServer >nul 2>&1
echo Windows Camera Frame Server disabled.
pause
