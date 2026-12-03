@echo off
title Revert QoS Packet Scheduler
echo Reverting QoS Packet Scheduler...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\Psched" /v "NonBestEffortLimit" /f >nul 2>&1
echo QoS Packet Scheduler reverted.
pause
