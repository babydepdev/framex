@echo off
title Revert Tablet Input Service
echo Reverting Tablet Input Service...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config TabletInputService start= auto >nul
sc start TabletInputService >nul 2>&1
echo Tablet Input Service reverted.
pause