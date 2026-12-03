@echo off
title Disable AllJoyn Router
echo Disabling AllJoyn Router...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config AJRouter start= disabled >nul
sc stop AJRouter >nul 2>&1
echo AllJoyn Router disabled.
pause
