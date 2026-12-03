@echo off
title Revert PAE
echo Reverting PAE...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set {current} pae Default >nul
echo PAE reverted. Restart required.
pause