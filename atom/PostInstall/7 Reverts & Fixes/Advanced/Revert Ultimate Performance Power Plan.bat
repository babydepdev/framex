@echo off
title Revert Ultimate Performance Power Plan
echo Reverting to Balanced Power Plan...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
powercfg /setactive 381b4222-f694-41f0-9685-ff5bb260df2e >nul 2>&1
echo Reverted to Balanced Power Plan.
pause
