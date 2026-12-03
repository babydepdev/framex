@echo off
title Revert Wifi
echo Disabling Wifi service...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config WlanSvc start= disabled >nul
echo Wifi service disabled.
pause
