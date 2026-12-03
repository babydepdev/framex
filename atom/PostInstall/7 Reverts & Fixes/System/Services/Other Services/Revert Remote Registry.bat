@echo off
title Revert Remote Registry
echo Reverting Remote Registry...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config RemoteRegistry start= manual >nul
sc start RemoteRegistry >nul 2>&1
echo Remote Registry reverted.
pause