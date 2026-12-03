@echo off
title Disable Remote Registry
echo Disabling Remote Registry...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config RemoteRegistry start= disabled >nul
sc stop RemoteRegistry >nul 2>&1
echo Remote Registry disabled.
pause
