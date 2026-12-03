@echo off
title Revert Kernel Debugging
echo Reverting Kernel Debugging...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /debug off >nul
bcdedit /dbgsettings none >nul
echo Kernel Debugging reverted.
pause