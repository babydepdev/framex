@echo off
title Revert WMP Network Sharing
echo Reverting WMP Network Sharing...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config WMPNetworkSvc start= manual >nul
sc start WMPNetworkSvc >nul 2>&1
echo WMP Network Sharing reverted.
pause