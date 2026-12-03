@echo off
title Revert AllJoyn Router
echo Reverting AllJoyn Router...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config AJRouter start= manual >nul
sc start AJRouter >nul 2>&1
echo AllJoyn Router reverted.
pause