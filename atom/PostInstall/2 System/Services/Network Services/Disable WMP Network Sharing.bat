@echo off
title Disable WMP Network Sharing
echo Disabling Windows Media Player Network Sharing...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config WMPNetworkSvc start= disabled >nul
sc stop WMPNetworkSvc >nul 2>&1
echo WMP Network Sharing disabled.
pause
