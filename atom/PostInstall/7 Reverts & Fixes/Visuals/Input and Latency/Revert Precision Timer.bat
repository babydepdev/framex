@echo off
title Revert Precision Timer
echo Reverting Precision Timer...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set useplatformclock true >nul
bcdedit /set useplatformtick yes >nul
echo Precision Timer reverted. Restart required.
pause