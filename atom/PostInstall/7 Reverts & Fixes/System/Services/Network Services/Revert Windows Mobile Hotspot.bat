@echo off
title Revert Windows Mobile Hotspot
echo Reverting Windows Mobile Hotspot...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config icssvc start= manual >nul
sc start icssvc >nul 2>&1
echo Windows Mobile Hotspot reverted.
pause