@echo off
title Revert Reserved Storage
echo Enabling Reserved Storage...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\ReserveManager" /v "ShippedWithReserves" /t REG_DWORD /d 1 /f >nul
echo Reserved Storage enabled.
pause
