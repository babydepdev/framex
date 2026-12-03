@echo off
title Revert Boot Recovery
echo Reverting Boot Recovery...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set {current} recoveryenabled Yes >nul
bcdedit /set {current} bootstatuspolicy DisplayAllFailures >nul
echo Boot Recovery reverted.
pause