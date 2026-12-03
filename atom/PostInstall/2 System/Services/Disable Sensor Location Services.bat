@echo off
title Disable Sensor Location Services

net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Disable Sensor Location Services...
for %%s in (lfsvc MapsBroker SensrSvc SensorDataService SensorMonitoringService) do (
    sc stop %%s >nul 2>&1 & sc config %%s start= disabled >nul 2>&1
)
echo Done.
pause
