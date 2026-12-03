@echo off
title Disable Swapfile
echo Disabling Swapfile...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management" /v "SwapfileControl" /t REG_DWORD /d 0 /f >nul
del /f /q C:\swapfile.sys >nul 2>&1
echo Swapfile disabled. Restart required.
pause
