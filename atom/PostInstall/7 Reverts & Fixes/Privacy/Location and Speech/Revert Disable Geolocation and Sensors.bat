@echo off
title Re-enable Geolocation and Sensors
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
for %%s in (SensorService SensorDataService lfsvc MapsBroker) do (
    sc config %%s start= demand >nul 2>&1
)
echo Done.
pause
