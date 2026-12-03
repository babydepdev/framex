@echo off
title Revert Swapfile
echo Enabling Swapfile...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management" /v "SwapfileControl" /t REG_DWORD /d 1 /f >nul
echo Swapfile enabled. Restart required.
pause
