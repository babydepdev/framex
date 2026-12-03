@echo off
title Disable Dynamic Tick
echo Disabling Dynamic Tick...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set disabledynamictick yes >nul
echo Dynamic Tick disabled. Restart required.
pause
