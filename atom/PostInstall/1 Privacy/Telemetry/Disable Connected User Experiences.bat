@echo off
title Disable Connected User Experiences
echo Disabling Connected User Experiences and Telemetry...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config diagtrack start= disabled >nul
sc stop diagtrack >nul 2>&1
sc config dmwappushservice start= disabled >nul
sc stop dmwappushservice >nul 2>&1
echo Connected User Experiences disabled.
pause
