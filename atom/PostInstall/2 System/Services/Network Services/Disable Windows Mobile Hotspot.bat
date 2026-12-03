@echo off
title Disable Windows Mobile Hotspot
echo Disabling Windows Mobile Hotspot...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config icssvc start= disabled >nul
sc stop icssvc >nul 2>&1
echo Windows Mobile Hotspot disabled.
pause
