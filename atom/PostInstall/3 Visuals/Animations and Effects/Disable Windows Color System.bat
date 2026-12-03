@echo off
title Disable Windows Color System
echo Disabling Windows Color System...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config WcsPlugInService start= disabled >nul
sc stop WcsPlugInService >nul 2>&1
echo Windows Color System disabled.
pause
