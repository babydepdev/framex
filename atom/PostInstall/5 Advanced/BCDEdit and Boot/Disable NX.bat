@echo off
title Disable NX (No Execute)
echo WARNING: Disabling NX reduces security!
echo Disabling NX...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set {current} nx AlwaysOff >nul
echo NX disabled. Restart required.
pause
