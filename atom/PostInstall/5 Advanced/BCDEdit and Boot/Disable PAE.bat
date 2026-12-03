@echo off
title Disable PAE
echo Disabling PAE...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set {current} pae ForceDisable >nul
echo PAE disabled. Restart required.
pause
