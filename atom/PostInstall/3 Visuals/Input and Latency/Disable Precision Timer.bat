@echo off
title Disable Precision Timer
echo Disabling Precision Timer...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set useplatformclock false >nul
bcdedit /set useplatformtick no >nul
echo Precision Timer disabled. Restart required.
pause
