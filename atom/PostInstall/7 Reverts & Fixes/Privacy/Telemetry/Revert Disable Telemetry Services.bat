@echo off
title Re-enable Telemetry Services
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Re-enabling telemetry services...
for %%s in (DiagTrack dmwappushservice DPS WdiServiceHost WdiSystemHost WMPNetworkSvc WSearch diagnosticshub.standardcollector.service MessagingService) do (
    sc config %%s start= demand >nul 2>&1
)
echo Done.
pause
