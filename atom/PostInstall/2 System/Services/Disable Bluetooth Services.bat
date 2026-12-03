@echo off
title Disable Bluetooth Services

net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Disable Bluetooth Services...
for %%s in (BTAGService bthserv BthAvctpSvc BluetoothUserService) do (
    sc stop %%s >nul 2>&1 & sc config %%s start= disabled >nul 2>&1
)
echo Done.
pause
