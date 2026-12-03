@echo off
title Disable QoS Packet Scheduler
echo Disabling QoS Packet Scheduler...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\Psched" /v "NonBestEffortLimit" /t REG_DWORD /d 0 /f >nul
echo QoS Packet Scheduler disabled.
pause
