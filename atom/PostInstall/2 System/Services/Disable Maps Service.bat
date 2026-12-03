@echo off
title Disable Maps Service

net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Disable Maps Service...
reg add "HKLM\SYSTEM\CurrentControlSet\Services\MapsBroker" /v "Start" /t REG_DWORD /d "4" /f
sc stop MapsBroker >nul 2>&1 & sc config MapsBroker start= disabled >nul 2>&1
echo Done.
pause
