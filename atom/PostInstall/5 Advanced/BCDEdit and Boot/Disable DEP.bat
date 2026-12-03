@echo off
title Disable DEP
echo WARNING: Disabling DEP reduces security!
echo Disabling DEP...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set {current} nx AlwaysOff >nul
echo DEP disabled. Restart required.
pause
