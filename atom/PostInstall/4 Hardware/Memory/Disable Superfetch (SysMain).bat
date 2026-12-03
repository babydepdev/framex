@echo off
title Disable Superfetch (SysMain)
echo Disabling SysMain...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config SysMain start= disabled >nul
sc stop SysMain >nul 2>&1
reg add "HKLM\SYSTEM\CurrentControlSet\Services\SysMain" /v "Start" /t REG_DWORD /d 4 /f >nul
echo SysMain disabled.
pause
