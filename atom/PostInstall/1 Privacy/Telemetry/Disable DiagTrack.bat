@echo off
title Disable DiagTrack
echo Disabling DiagTrack...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config DiagTrack start= disabled >nul
sc stop DiagTrack >nul 2>&1
echo DiagTrack disabled.
pause
