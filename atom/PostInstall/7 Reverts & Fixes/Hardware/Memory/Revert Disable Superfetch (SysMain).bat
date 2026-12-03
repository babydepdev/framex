@echo off
title Revert SysMain (Superfetch)
echo Enabling SysMain...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config SysMain start= auto >nul
sc start SysMain >nul 2>&1
reg delete "HKLM\SYSTEM\CurrentControlSet\Services\SysMain" /v "Start" /f >nul 2>&1
echo SysMain enabled.
pause
