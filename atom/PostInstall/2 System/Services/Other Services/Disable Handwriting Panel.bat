@echo off
title Disable Handwriting Panel
echo Disabling Handwriting Panel...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config TabletInputService start= disabled >nul
sc stop TabletInputService >nul 2>&1
echo Handwriting Panel disabled.
pause
