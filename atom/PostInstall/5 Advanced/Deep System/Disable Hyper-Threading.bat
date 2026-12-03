@echo off
title Disable Hyper-Threading
echo WARNING: Disabling Hyper-Threading will reduce multi-threaded performance!
echo Disabling Hyper-Threading...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\kernel" /v "DisableTsx" /t REG_DWORD /d 1 /f >nul
reg add "HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\kernel" /v "DisableSmt" /t REG_DWORD /d 1 /f >nul 2>&1
echo Hyper-Threading disabled. Restart required.
pause
