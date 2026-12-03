@echo off
title Revert Boot Logo
echo Reverting Boot Logo...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set {current} quietboot no >nul
bcdedit /set {current} bootux enabled >nul
echo Boot Logo reverted.
pause