@echo off
title Revert Firewall
echo Reverting Windows Firewall...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
netsh advfirewall set allprofiles state on >nul
sc config mpssvc start= auto >nul
sc start mpssvc >nul 2>&1
sc config mpsdrv start= auto >nul
sc start mpsdrv >nul 2>&1
echo Firewall reverted.
pause