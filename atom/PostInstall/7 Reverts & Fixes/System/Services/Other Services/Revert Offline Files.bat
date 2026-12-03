@echo off
title Revert Offline Files
echo Reverting Offline Files...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config CscService start= auto >nul
sc start CscService >nul 2>&1
echo Offline Files reverted.
pause