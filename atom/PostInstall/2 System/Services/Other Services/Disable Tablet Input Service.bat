@echo off
title Disable Tablet Input Service
echo Disabling Tablet Input Service...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config TabletInputService start= disabled >nul
sc stop TabletInputService >nul 2>&1
echo Tablet Input Service disabled.
pause
