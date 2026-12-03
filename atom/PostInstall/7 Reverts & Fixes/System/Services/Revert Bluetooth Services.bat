@echo off
title Revert Bluetooth Services
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting Bluetooth Services...
for %%s in (BTAGService bthserv BthAvctpSvc BluetoothUserService) do ( sc config %%s start= demand >nul 2>&1 )
echo Done.
pause
