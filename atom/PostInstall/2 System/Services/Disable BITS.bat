@echo off
title Disable BITS
echo Disabling Background Intelligent Transfer Service...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config BITS start= disabled >nul
sc stop BITS >nul 2>&1
echo BITS disabled.
pause
