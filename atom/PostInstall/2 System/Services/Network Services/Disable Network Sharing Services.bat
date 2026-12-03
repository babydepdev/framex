@echo off
title Disable Network Sharing Services

net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Disable Network Sharing Services...
for %%s in (RemoteAccess SharedAccess lltdsvc SSDPSRV Browser PNRPsvc P2PImSv P2PSvc PolicyAgent) do (
    sc stop %%s >nul 2>&1 & sc config %%s start= disabled >nul 2>&1
)
echo Done.
pause
