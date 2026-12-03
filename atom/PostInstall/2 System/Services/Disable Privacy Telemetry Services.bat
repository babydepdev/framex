@echo off
title Disable Privacy Telemetry Services

net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Disable Privacy Telemetry Services...
for %%s in (DiagTrack dmwappushservice DPS WdiServiceHost WdiSystemHost diagnosticshub.standardcollector.service WMPNetworkSvc WSearch RetailDemo) do (
    sc stop %%s >nul 2>&1 & sc config %%s start= disabled >nul 2>&1
)
echo Done.
pause
