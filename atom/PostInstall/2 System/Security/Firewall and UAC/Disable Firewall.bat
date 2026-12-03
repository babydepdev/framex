@echo off
title Disable Firewall
echo WARNING: Disabling Firewall reduces security!
echo Disabling Windows Firewall...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
netsh advfirewall set allprofiles state off >nul
sc config mpssvc start= disabled >nul
sc stop mpssvc >nul 2>&1
sc config mpsdrv start= disabled >nul
sc stop mpsdrv >nul 2>&1
echo Firewall disabled.
pause
