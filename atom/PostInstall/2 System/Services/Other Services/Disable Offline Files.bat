@echo off
title Disable Offline Files
echo Disabling Offline Files...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config CscService start= disabled >nul
sc stop CscService >nul 2>&1
echo Offline Files disabled.
pause
