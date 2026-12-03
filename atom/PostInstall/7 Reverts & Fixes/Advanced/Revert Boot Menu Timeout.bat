@echo off
title Revert Boot Menu Timeout
echo Reverting Boot Menu Timeout...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /timeout 30 >nul
echo Boot Menu Timeout reverted to 30 seconds.
pause