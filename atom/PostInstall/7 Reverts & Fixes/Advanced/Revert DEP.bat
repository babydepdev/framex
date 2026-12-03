@echo off
title Revert DEP
echo Reverting DEP...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set {current} nx OptIn >nul
echo DEP reverted. Restart required.
pause