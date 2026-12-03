@echo off
title Disable Windows Time Service
echo Disabling Windows Time Service...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config W32Time start= disabled >nul
sc stop W32Time >nul 2>&1
echo Windows Time Service disabled.
pause
