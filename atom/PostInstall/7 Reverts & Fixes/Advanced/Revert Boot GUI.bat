@echo off
title Revert Boot GUI
echo Reverting Boot GUI...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set {current} quietboot no >nul
bcdedit /set {current} bootux enabled >nul
bcdedit /set {current} bootmenupolicy standard >nul
echo Boot GUI reverted.
pause