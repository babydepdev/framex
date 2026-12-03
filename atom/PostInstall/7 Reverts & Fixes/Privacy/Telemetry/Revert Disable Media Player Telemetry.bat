@echo off
title Revert Disable Media Player Telemetry
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Re-enabling Media Player Telemetry...
reg delete "HKCU\SOFTWARE\Microsoft\MediaPlayer\Preferences" /v "UsageTracking" /f >nul 2>&1
echo Done.
pause
