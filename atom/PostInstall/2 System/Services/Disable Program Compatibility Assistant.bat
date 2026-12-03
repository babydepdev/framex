@echo off
title Disable Program Compatibility Assistant
echo Disabling Program Compatibility Assistant...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\AppCompat" /v "DisablePCA" /t REG_DWORD /d 1 /f >nul
sc config PcaSvc start= disabled >nul
sc stop PcaSvc >nul 2>&1
echo Program Compatibility Assistant disabled.
pause
