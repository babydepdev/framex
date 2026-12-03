@echo off
title Revert Maps Service
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting Maps Service...
reg add "HKLM\SYSTEM\CurrentControlSet\Services\MapsBroker" /v "Start" /t REG_DWORD /d "3" /f >nul 2>&1
sc config MapsBroker start= demand >nul 2>&1
echo Done.
pause
