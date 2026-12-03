@echo off
title Disable Phone Messaging Services

net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Disable Phone Messaging Services...
for %%s in (PhoneSvc MessagingService_34048 EntAppSvc SEMgrSvc) do (
    sc stop %%s >nul 2>&1 & sc config %%s start= disabled >nul 2>&1
)
echo Done.
pause
