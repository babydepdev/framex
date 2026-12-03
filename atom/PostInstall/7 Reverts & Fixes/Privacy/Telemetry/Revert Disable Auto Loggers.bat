@echo off
title Revert Disable Auto Loggers
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Re-enabling Auto Loggers...
reg delete "HKLM\System\CurrentControlSet\Control\WMI\Autologger\AutoLogger-Diagtrack-Listener" /v "Start" /f >nul 2>&1
reg delete "HKLM\System\CurrentControlSet\Control\WMI\Autologger\DiagLog" /v "Start" /f >nul 2>&1
reg delete "HKLM\System\CurrentControlSet\Control\WMI\Autologger\Diagtrack-Listener" /v "Start" /f >nul 2>&1
reg delete "HKLM\System\CurrentControlSet\Control\WMI\Autologger\WiFiSession" /v "Start" /f >nul 2>&1
echo Done.
pause
