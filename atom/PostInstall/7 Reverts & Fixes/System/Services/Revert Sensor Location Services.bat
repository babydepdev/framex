@echo off
title Revert Sensor Location Services
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting Sensor Location Services...
for %%s in (lfsvc MapsBroker SensrSvc SensorDataService SensorMonitoringService) do ( sc config %%s start= demand >nul 2>&1 )
echo Done.
pause
