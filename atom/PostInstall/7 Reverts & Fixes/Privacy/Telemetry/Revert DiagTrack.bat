@echo off
title Revert DiagTrack
echo Reverting DiagTrack...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config DiagTrack start= auto >nul
sc start DiagTrack >nul 2>&1
echo DiagTrack reverted.
pause
