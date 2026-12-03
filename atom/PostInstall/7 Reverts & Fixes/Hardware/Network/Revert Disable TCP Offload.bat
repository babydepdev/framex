@echo off
title Revert TCP Offload
echo Enabling TCP Offload...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
netsh int ip set global taskoffload=enabled >nul
reg delete "HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters" /v "DisableTaskOffload" /f >nul 2>&1
echo TCP Offload enabled.
pause
