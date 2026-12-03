@echo off
title Revert Bluetooth
echo Enabling Bluetooth services...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config BTAGService start= demand >nul
sc config bthserv start= demand >nul
sc config BluetoothUserService start= demand >nul
sc config RmSvc start= demand >nul
sc config BthAvctpSvc start= demand >nul
echo Bluetooth services enabled.
pause
