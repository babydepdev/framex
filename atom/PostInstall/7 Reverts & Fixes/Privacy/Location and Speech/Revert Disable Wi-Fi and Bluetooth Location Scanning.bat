@echo off
title Re-enable Wi-Fi and Bluetooth Location Scanning
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
reg delete "HKLM\SOFTWARE\Microsoft\PolicyManager\default\WiFi\AllowWiFiHotSpotReporting" /v value /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Microsoft\WcmSvc\wifinetworkmanager\config" /v AutoConnectAllowedOEM /f >nul 2>&1
echo Done.
pause
