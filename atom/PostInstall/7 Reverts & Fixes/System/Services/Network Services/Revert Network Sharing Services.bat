@echo off
title Revert Network Sharing Services
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting Network Sharing Services...
for %%s in (RemoteAccess SharedAccess lltdsvc SSDPSRV Browser PNRPsvc P2PImSv P2PSvc PolicyAgent) do ( sc config %%s start= demand >nul 2>&1 )
echo Done.
pause
